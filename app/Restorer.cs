using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace SessionRestore
{
    public class RestoreOptions
    {
        public bool RestoreWindows { get; set; }
        public bool RestoreTabs { get; set; }
        /// <summary>Null means "everything in the snapshot".</summary>
        public HashSet<string> WindowKeys { get; set; }
        public HashSet<string> TabKeys { get; set; }
        public bool AllTabsChosen { get; set; }
        public bool DryRun { get; set; }
    }

    public class RestoreResult
    {
        public int AppsLaunched, AppsAlreadyOpen, AppsFailed;
        public int BrowserWindows, BrowserTabs;
        public List<string> Notes = new List<string>();
    }

    internal static class Restorer
    {
        /// <summary>
        /// Identifies one tab. The position is part of the key because a window may
        /// legitimately hold the same URL twice.
        /// </summary>
        public static string TabKey(BrowserEntry browser, BrowserProfileEntry profile,
                                    BrowserWindowEntry window, TabEntry tab)
        {
            return browser.Id + "|" + profile.Directory + "|" + window.WindowId
                   + "|" + tab.Index + "|" + tab.Url;
        }

        public static RestoreResult Run(SnapshotData snapshot, RestoreOptions options,
                                        Action<string, int> progress)
        {
            AppConfig config = Settings.Current;
            RestoreResult result = new RestoreResult();
            if (progress == null) progress = delegate(string s, int p) { };

            if (options.RestoreWindows) RestoreApps(snapshot, options, config, result, progress);
            if (options.RestoreTabs) RestoreBrowsers(snapshot, options, config, result, progress);

            if (options.RestoreWindows && config.RestoreWindowPositions && !options.DryRun)
            {
                progress("Расставляю окна по местам…", 90);
                PlaceWindows(snapshot, options, config);
            }

            progress("Готово", 100);
            return result;
        }

        private static List<WindowEntry> SelectedApps(SnapshotData snapshot, RestoreOptions options)
        {
            List<WindowEntry> targets = new List<WindowEntry>();
            foreach (WindowEntry entry in snapshot.Windows)
            {
                if (entry.IsBrowser || !entry.Restorable) continue;
                if (options.WindowKeys != null && !options.WindowKeys.Contains(entry.RowKey)) continue;
                targets.Add(entry);
            }
            return targets;
        }

        private static void RestoreApps(SnapshotData snapshot, RestoreOptions options,
                                        AppConfig config, RestoreResult result,
                                        Action<string, int> progress)
        {
            progress("Смотрю, что уже открыто…", 2);
            HashSet<string> live = new HashSet<string>();
            try
            {
                foreach (WindowEntry open in WindowScanner.Scan(config)) live.Add(open.LaunchKey);
            }
            catch (Exception ex) { Log.Error("could not read open windows", ex); }

            List<WindowEntry> targets = SelectedApps(snapshot, options);
            HashSet<string> started = new HashSet<string>();
            int done = 0;

            foreach (WindowEntry entry in targets)
            {
                done++;
                int percent = 5 + (int)(35.0 * done / Math.Max(1, targets.Count));

                // One launch per distinct app+argument pair: several Explorer windows
                // differ only by folder, while an app's extra windows come back by itself.
                string key = entry.LaunchKey;
                if (started.Contains(key)) continue;
                started.Add(key);

                if (live.Contains(key)) { result.AppsAlreadyOpen++; continue; }

                progress("Запускаю: " + entry.Title, percent);
                try
                {
                    if (options.DryRun)
                    {
                        result.Notes.Add(entry.Title + "  →  " + DescribeLaunch(entry));
                        result.AppsLaunched++;
                        continue;
                    }

                    if (entry.IsUwp && !string.IsNullOrEmpty(entry.Aumid))
                    {
                        Process.Start("explorer.exe", "shell:AppsFolder\\" + entry.Aumid);
                    }
                    else if (!string.IsNullOrEmpty(entry.Folder))
                    {
                        if (!Directory.Exists(entry.Folder))
                        {
                            Log.Warn("folder is gone, skipping: " + entry.Folder);
                            result.AppsFailed++;
                            continue;
                        }
                        Process.Start("explorer.exe", "\"" + entry.Folder + "\"");
                    }
                    else if (!string.IsNullOrEmpty(entry.ExePath) && File.Exists(entry.ExePath))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = entry.ExePath;
                        psi.Arguments = entry.Arguments ?? "";
                        psi.WorkingDirectory = Path.GetDirectoryName(entry.ExePath);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                    }
                    else
                    {
                        result.AppsFailed++;
                        continue;
                    }

                    result.AppsLaunched++;
                    Log.Write("launched: " + entry.ProcessName + " - " + entry.Title);
                    Thread.Sleep(config.LaunchDelayMs);
                }
                catch (Exception ex)
                {
                    result.AppsFailed++;
                    Log.Error("launch failed for " + entry.ProcessName, ex);
                }
            }
        }

        private static string DescribeLaunch(WindowEntry entry)
        {
            if (entry.IsUwp && !string.IsNullOrEmpty(entry.Aumid))
                return "explorer.exe shell:AppsFolder\\" + entry.Aumid;
            if (!string.IsNullOrEmpty(entry.Folder))
                return "explorer.exe \"" + entry.Folder + "\"";
            if (!string.IsNullOrEmpty(entry.ExePath))
                return ("\"" + entry.ExePath + "\" " + (entry.Arguments ?? "")).Trim();
            return "(нечего запускать)";
        }

        /// <summary>
        /// Two strategies. Native: launch with --restore-last-session so the browser
        /// rebuilds every window, tab order, pinned tab and history, loading tabs lazily.
        /// Explicit: open the recorded URLs, one browser window per saved window.
        /// </summary>
        private static void RestoreBrowsers(SnapshotData snapshot, RestoreOptions options,
                                            AppConfig config, RestoreResult result,
                                            Action<string, int> progress)
        {
            foreach (BrowserEntry browser in snapshot.Browsers)
            {
                if (string.IsNullOrEmpty(browser.ExePath) || !File.Exists(browser.ExePath))
                {
                    Log.Warn("browser executable missing: " + browser.Name);
                    continue;
                }
                bool running = BrowserScanner.IsRunning(browser.ExePath);

                foreach (BrowserProfileEntry profile in browser.Profiles)
                {
                    List<List<TabEntry>> windows = new List<List<TabEntry>>();
                    int chosenTabs = 0;
                    foreach (BrowserWindowEntry window in profile.Windows)
                    {
                        List<TabEntry> tabs = new List<TabEntry>();
                        foreach (TabEntry tab in window.Tabs)
                        {
                            if (options.TabKeys != null &&
                                !options.TabKeys.Contains(TabKey(browser, profile, window, tab))) continue;
                            if (!tab.IsRestorable) continue;
                            tabs.Add(tab);
                        }
                        if (tabs.Count > 0) { windows.Add(tabs); chosenTabs += tabs.Count; }
                    }
                    if (windows.Count == 0) continue;

                    bool useNative = config.PreferNativeBrowserRestore
                                     && options.AllTabsChosen
                                     && !running;

                    string profileArg = "--profile-directory=\"" + profile.Directory + "\"";

                    if (useNative)
                    {
                        progress(browser.Name + ": восстанавливаю сеанс…", 55);
                        if (options.DryRun)
                        {
                            result.Notes.Add(string.Format("{0} / {1}: штатное восстановление, {2} окон, {3} вкладок",
                                browser.Name, profile.Name, profile.WindowCount, profile.TabCount));
                        }
                        else
                        {
                            Process.Start(browser.ExePath, profileArg + " --restore-last-session");
                            Thread.Sleep(config.BrowserWindowDelayMs * 2);
                            running = true;
                        }
                        result.BrowserWindows += profile.WindowCount;
                        result.BrowserTabs += profile.TabCount;
                        Log.Write(string.Format("{0}/{1}: native restore of {2} tabs",
                            browser.Name, profile.Name, profile.TabCount));
                        continue;
                    }

                    int index = 0;
                    foreach (List<TabEntry> tabs in windows)
                    {
                        index++;
                        int percent = 45 + (int)(40.0 * index / windows.Count);
                        progress(string.Format("{0}: окно {1} из {2} ({3} вкл.)",
                            browser.Name, index, windows.Count, tabs.Count), percent);

                        if (options.DryRun)
                        {
                            result.Notes.Add(string.Format("{0} / {1}: окно из {2} вкладок, первая — {3}",
                                browser.Name, profile.Name, tabs.Count, tabs[0].Url));
                        }
                        else
                        {
                            System.Text.StringBuilder args = new System.Text.StringBuilder();
                            args.Append(profileArg).Append(" --new-window");
                            foreach (TabEntry tab in tabs) args.Append(" \"").Append(tab.Url).Append("\"");
                            Process.Start(browser.ExePath, args.ToString());
                            Thread.Sleep(config.BrowserWindowDelayMs);
                            running = true;
                        }
                        result.BrowserWindows++;
                        result.BrowserTabs += tabs.Count;
                    }
                    Log.Write(string.Format("{0}/{1}: opened {2} windows explicitly",
                        browser.Name, profile.Name, windows.Count));
                }
            }
        }

        /// <summary>Best effort: match the windows that appeared to the snapshot and move them.</summary>
        private static void PlaceWindows(SnapshotData snapshot, RestoreOptions options, AppConfig config)
        {
            List<WindowEntry> remaining = SelectedApps(snapshot, options);
            DateTime deadline = DateTime.UtcNow.AddSeconds(config.WindowSettleSeconds);
            Thread.Sleep(1500);

            while (remaining.Count > 0 && DateTime.UtcNow < deadline)
            {
                List<WindowEntry> live;
                try { live = WindowScanner.Scan(config); }
                catch { break; }

                HashSet<string> used = new HashSet<string>();
                List<WindowEntry> placed = new List<WindowEntry>();

                foreach (WindowEntry wanted in remaining)
                {
                    WindowEntry match = null;
                    foreach (WindowEntry candidate in live)
                    {
                        if (candidate.ProcessName != wanted.ProcessName) continue;
                        string id = candidate.ZOrder + "|" + candidate.Title;
                        if (used.Contains(id)) continue;
                        if (candidate.Title == wanted.Title) { match = candidate; break; }
                        if (match == null) match = candidate;
                    }
                    if (match == null) continue;

                    IntPtr handle = FindHandle(match);
                    if (handle != IntPtr.Zero)
                    {
                        Native.ApplyPlacement(handle, wanted.X, wanted.Y,
                                              wanted.Width, wanted.Height, wanted.ShowCmd);
                        used.Add(match.ZOrder + "|" + match.Title);
                        placed.Add(wanted);
                    }
                }

                foreach (WindowEntry entry in placed) remaining.Remove(entry);
                if (remaining.Count > 0) Thread.Sleep(900);
            }
        }

        private static IntPtr FindHandle(WindowEntry entry)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.TextOf(h) != entry.Title) return true;
                if (Native.ClassOf(h) != entry.ClassName) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }
    }
}
