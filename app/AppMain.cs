using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace SessionRestore
{
    internal static class AppMain
    {
        private const string AgentMutexName = @"Local\SessionRestore.Agent";

        [STAThread]
        public static int Main(string[] args)
        {
            bool tray = false, snapshotOnly = false, restore = false;
            bool showWindow = false, dryRun = false;
            string reason = "manual";
            string mode = "all";
            string snapshotPath = null;

            foreach (string arg in args)
            {
                string lower = arg.ToLowerInvariant();
                if (lower == "--tray") tray = true;
                else if (lower == "--snapshot") snapshotOnly = true;
                else if (lower == "--restore") restore = true;
                else if (lower == "--show") showWindow = true;
                else if (lower == "--dry-run") dryRun = true;
                else if (lower.StartsWith("--reason=")) reason = arg.Substring("--reason=".Length);
                else if (lower.StartsWith("--mode=")) mode = lower.Substring("--mode=".Length);
                else if (lower.StartsWith("--snapshot=")) snapshotPath = arg.Substring("--snapshot=".Length).Trim('"');
                else if (lower == "--help" || lower == "-h" || lower == "/?") return ShowHelp();
            }

            Paths.EnsureDataDirs();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                Log.Error("unhandled UI exception", e.Exception);
                MessageBox.Show(e.Exception.Message, Paths.DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log.Error("unhandled exception", e.ExceptionObject as Exception);
            };

            if (snapshotOnly) return RunSnapshot(reason);
            if (restore) return RunRestore(mode, snapshotPath, dryRun);

            Ui.Init();

            if (tray)
            {
                bool created;
                using (Mutex mutex = new Mutex(true, AgentMutexName, out created))
                {
                    if (!created)
                    {
                        Log.Write("agent already running - second instance exits");
                        return 0;
                    }
                    Application.Run(new TrayAgent(showWindow || Settings.Current.ShowWindowOnLogon));
                    GC.KeepAlive(mutex);
                }
                return 0;
            }

            // Opened by hand. If the agent is already running, let it show its window
            // so there is only ever one of everything.
            if (TrayAgent.RequestShowWindow()) return 0;

            Application.Run(new MainForm());
            return 0;
        }

        // ------------------------------------------------------------- console mode
        /// <summary>
        /// A windows-subsystem program has no console of its own. Borrow the caller's,
        /// unless output is already going somewhere (a pipe or a file), in which case
        /// attaching would steal the redirection.
        /// </summary>
        private static void UseCallerConsole()
        {
            try
            {
                if (!Console.IsOutputRedirected)
                    Native.AttachConsole(Native.ATTACH_PARENT_PROCESS);
                Console.OutputEncoding = System.Text.Encoding.UTF8;
            }
            catch { }
        }

        private static void Say(string text)
        {
            try { Console.WriteLine(text); } catch { }
        }

        private static int ShowHelp()
        {
            UseCallerConsole();
            Say("");
            Say("SessionRestore — восстановление окон и вкладок после перезагрузки");
            Say("");
            Say("  SessionRestore.exe                     открыть окно программы");
            Say("  SessionRestore.exe --tray              работать в фоне (автозапуск)");
            Say("  SessionRestore.exe --snapshot          записать снимок и выйти");
            Say("      --reason=<текст>                   пометка для снимка");
            Say("  SessionRestore.exe --restore           восстановить последний снимок");
            Say("      --mode=all|windows|tabs            что именно восстановить");
            Say("      --snapshot=<путь>                  взять конкретный снимок");
            Say("      --dry-run                          показать план, ничего не запуская");
            Say("");
            return 0;
        }

        private static int RunSnapshot(string reason)
        {
            UseCallerConsole();
            string path = SnapshotStore.Capture(reason, true, false, true);
            if (path == null)
            {
                Say("Нечего сохранять — открытых окон и вкладок не найдено.");
                return 1;
            }
            SnapshotData data = SnapshotStore.Load(path);
            Say("Снимок сохранён: " + System.IO.Path.GetFileName(path));
            if (data != null)
                Say(string.Format("  окон программ: {0}, вкладок браузера: {1}",
                    data.WindowCount, data.TabCount));
            return 0;
        }

        private static int RunRestore(string mode, string snapshotPath, bool dryRun)
        {
            UseCallerConsole();

            if (snapshotPath == null)
            {
                SnapshotSummary preferred = SnapshotStore.Preferred();
                if (preferred == null) { Say("Снимков ещё нет."); return 1; }
                snapshotPath = preferred.Path;
            }
            SnapshotData snapshot = SnapshotStore.Load(snapshotPath);
            if (snapshot == null) { Say("Не удалось прочитать снимок: " + snapshotPath); return 1; }

            RestoreOptions options = new RestoreOptions();
            options.RestoreWindows = mode == "all" || mode == "windows";
            options.RestoreTabs = mode == "all" || mode == "tabs";
            options.AllTabsChosen = true;
            options.DryRun = dryRun;

            Say(string.Format("{0} из {1} (режим: {2})",
                dryRun ? "Пробный прогон" : "Восстанавливаю",
                System.IO.Path.GetFileName(snapshotPath), mode));

            RestoreResult result = Restorer.Run(snapshot, options, delegate(string text, int percent)
            {
                if (dryRun) return;
                Say("  " + text);
            });

            foreach (string note in result.Notes) Say("  " + note);
            Say(string.Format("  программы: {0}, уже открыто: {1}, ошибок: {2}",
                result.AppsLaunched, result.AppsAlreadyOpen, result.AppsFailed));
            Say(string.Format("  браузер: окон {0}, вкладок {1}",
                result.BrowserWindows, result.BrowserTabs));
            if (dryRun) Say("Это был пробный прогон — ничего не запускалось.");
            return 0;
        }
    }
}
