using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

namespace SessionRestore
{
    public class InstallOptions
    {
        public string TargetDir { get; set; }
        public bool StartWithWindows { get; set; }
        public bool SaveOnShutdown { get; set; }
        public bool CreateDesktopShortcut { get; set; }
        public bool StartNow { get; set; }
        public int SnapshotIntervalMinutes { get; set; }
    }

    /// <summary>
    /// Copies the program into place, wires up autostart and shortcuts. Everything is
    /// per user: no administrator rights are involved at any point.
    /// </summary>
    internal static class Installer
    {
        public const string AppExeName = "SessionRestore.exe";
        private const string EmbeddedApp = "SessionRestore.App.exe";

        public static string InstalledExePath(string targetDir)
        {
            return Path.Combine(targetDir, AppExeName);
        }

        public static bool IsInstalled(string targetDir)
        {
            return File.Exists(InstalledExePath(targetDir));
        }

        /// <summary>Asks a running agent to quit so its exe can be replaced.</summary>
        public static void StopRunningApp()
        {
            try
            {
                Process[] running = Process.GetProcessesByName(
                    Path.GetFileNameWithoutExtension(AppExeName));
                foreach (Process process in running)
                {
                    try
                    {
                        process.CloseMainWindow();
                        if (!process.WaitForExit(2000)) process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch { }
                    finally { process.Dispose(); }
                }
                if (running.Length > 0) Thread.Sleep(500);
            }
            catch (Exception ex) { Log.Warn("could not stop running app: " + ex.Message); }
        }

        public static void Install(InstallOptions options, Action<string> report)
        {
            if (report == null) report = delegate { };

            report("Останавливаю запущенную копию…");
            StopRunningApp();

            report("Копирую файлы…");
            Directory.CreateDirectory(options.TargetDir);
            string exePath = InstalledExePath(options.TargetDir);
            ExtractApp(exePath);

            report("Сохраняю настройки…");
            Paths.EnsureDataDirs();
            AppConfig config = Settings.Load();
            config.SaveOnShutdown = options.SaveOnShutdown;
            config.StartWithWindows = options.StartWithWindows;
            if (options.SnapshotIntervalMinutes > 0)
                config.SnapshotIntervalMinutes = options.SnapshotIntervalMinutes;
            Settings.Save(config);

            report("Настраиваю автозапуск…");
            if (options.StartWithWindows) Autostart.Enable(exePath);
            else Autostart.Disable();

            report("Создаю ярлыки…");
            CreateShortcut(StartMenuShortcutPath(), exePath, "Восстановление окон и вкладок после перезагрузки");
            if (options.CreateDesktopShortcut)
                CreateShortcut(DesktopShortcutPath(), exePath, "Восстановление окон и вкладок после перезагрузки");
            else
                DeleteQuietly(DesktopShortcutPath());

            report("Делаю первый снимок…");
            try { SnapshotStore.Capture("install", true, false, true); }
            catch (Exception ex) { Log.Error("first snapshot failed", ex); }

            if (options.StartNow)
            {
                report("Запускаю программу…");
                try { Process.Start(exePath, "--tray"); }
                catch (Exception ex) { Log.Error("could not start the app", ex); }
            }

            Log.Write("installed to " + options.TargetDir);
            report("Готово");
        }

        /// <summary>The setup carries the application inside it as a resource.</summary>
        private static void ExtractApp(string exePath)
        {
            Assembly self = Assembly.GetExecutingAssembly();
            using (Stream source = self.GetManifestResourceStream(EmbeddedApp))
            {
                if (source == null)
                {
                    // Not an embedded build: fall back to a copy sitting next to the setup.
                    string sibling = Path.Combine(
                        Path.GetDirectoryName(self.Location) ?? ".", AppExeName);
                    if (!File.Exists(sibling))
                        throw new FileNotFoundException("Не найден файл программы " + AppExeName);
                    File.Copy(sibling, exePath, true);
                    return;
                }
                using (FileStream target = new FileStream(exePath, FileMode.Create, FileAccess.Write))
                {
                    source.CopyTo(target);
                }
            }
        }

        public static string StartMenuShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Paths.DisplayName + ".lnk");
        }

        public static string DesktopShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Paths.DisplayName + ".lnk");
        }

        private static void CreateShortcut(string linkPath, string targetPath, string description)
        {
            object shell = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
                    null, shell, new object[] { linkPath });
                Type linkType = link.GetType();
                linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { targetPath });
                linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link,
                    new object[] { Path.GetDirectoryName(targetPath) });
                linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link,
                    new object[] { targetPath + ",0" });
                linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description });
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            }
            catch (Exception ex) { Log.Warn("could not create shortcut: " + ex.Message); }
            finally
            {
                if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }

        private static void DeleteQuietly(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        public static void Uninstall(string targetDir, bool keepSnapshots, Action<string> report)
        {
            if (report == null) report = delegate { };

            report("Останавливаю программу…");
            StopRunningApp();

            report("Убираю автозапуск и ярлыки…");
            Autostart.Disable();
            DeleteQuietly(StartMenuShortcutPath());
            DeleteQuietly(DesktopShortcutPath());

            if (!keepSnapshots)
            {
                report("Удаляю снимки и журналы…");
                try { if (Directory.Exists(Paths.DataDir)) Directory.Delete(Paths.DataDir, true); }
                catch (Exception ex) { Log.Warn("could not remove data: " + ex.Message); }
            }

            report("Удаляю файлы программы…");
            // The folder may hold the exe we are about to orphan, so let a detached
            // shell command remove it a moment after this process exits.
            try
            {
                if (Directory.Exists(targetDir))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + targetDir + "\"";
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                }
            }
            catch (Exception ex) { Log.Warn("could not schedule folder removal: " + ex.Message); }

            report("Готово");
        }
    }
}
