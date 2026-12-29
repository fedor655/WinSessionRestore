using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SessionRestore
{
    internal static class SnapshotStore
    {
        /// <summary>
        /// Records what is open. Right after a reboot nothing is running yet, but the
        /// browser session files on disk still hold the pre-reboot tabs - inheritWindows
        /// combines those fresh tabs with the window list saved before shutdown.
        /// </summary>
        public static SnapshotData Create(string reason, bool includeBrowsers, bool inheritWindows)
        {
            AppConfig config = Settings.Current;
            SnapshotData snapshot = new SnapshotData();
            snapshot.CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            snapshot.Reason = reason;
            snapshot.Computer = Environment.MachineName;

            if (inheritWindows)
            {
                // Newest snapshot that actually recorded windows; one taken just after
                // boot would otherwise contribute an empty list.
                foreach (SnapshotSummary summary in List())
                {
                    if (summary.WindowCount <= 0) continue;
                    SnapshotData previous = Load(summary.Path);
                    if (previous == null) continue;
                    snapshot.Windows = previous.Windows;
                    snapshot.InheritedFrom = summary.FileName;
                    break;
                }
                if (snapshot.InheritedFrom == null)
                    Log.Write("no earlier snapshot with windows to inherit from");
            }

            if (snapshot.InheritedFrom == null)
            {
                try { snapshot.Windows = WindowScanner.Scan(config); }
                catch (Exception ex) { Log.Error("window scan failed", ex); }
            }

            if (includeBrowsers)
            {
                try { snapshot.Browsers = BrowserScanner.Capture(); }
                catch (Exception ex) { Log.Error("browser scan failed", ex); }
            }

            int appWindows = 0;
            foreach (WindowEntry w in snapshot.Windows) if (!w.IsBrowser) appWindows++;
            int tabs = 0;
            foreach (BrowserEntry b in snapshot.Browsers)
                foreach (BrowserProfileEntry p in b.Profiles) tabs += p.TabCount;

            snapshot.WindowCount = appWindows;
            snapshot.TabCount = tabs;
            return snapshot;
        }

        public static string Save(SnapshotData snapshot)
        {
            Paths.EnsureDataDirs();
            string name = string.Format("{0}_{1}.json",
                snapshot.CreatedLocal.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture),
                snapshot.Reason);
            string path = Path.Combine(Paths.SnapshotsDir, name);
            File.WriteAllText(path, Json.Write(snapshot), new UTF8Encoding(false));
            Log.Write(string.Format("snapshot {0}: {1} windows, {2} tabs",
                name, snapshot.WindowCount, snapshot.TabCount));
            Prune(Settings.Current.KeepSnapshots);
            return path;
        }

        /// <summary>Takes and stores a snapshot. Returns null when there was nothing to record.</summary>
        public static string Capture(string reason, bool includeBrowsers, bool inheritWindows, bool skipIfEmpty)
        {
            SnapshotData snapshot = Create(reason, includeBrowsers, inheritWindows);
            if (skipIfEmpty && snapshot.WindowCount == 0 && snapshot.TabCount == 0)
            {
                Log.Write("nothing open - snapshot skipped");
                return null;
            }
            return Save(snapshot);
        }

        public static void Prune(int keep)
        {
            try
            {
                if (keep < 1) keep = 1;
                List<FileInfo> files = new List<FileInfo>();
                foreach (string path in Directory.GetFiles(Paths.SnapshotsDir, "*.json"))
                    files.Add(new FileInfo(path));
                if (files.Count <= keep) return;
                files.Sort(delegate(FileInfo a, FileInfo b)
                {
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });
                for (int i = keep; i < files.Count; i++)
                {
                    try { files[i].Delete(); } catch { }
                }
            }
            catch (Exception ex) { Log.Warn("prune failed: " + ex.Message); }
        }

        /// <summary>Snapshot metadata, newest first.</summary>
        public static List<SnapshotSummary> List()
        {
            List<SnapshotSummary> result = new List<SnapshotSummary>();
            try
            {
                Paths.EnsureDataDirs();
                List<FileInfo> files = new List<FileInfo>();
                foreach (string path in Directory.GetFiles(Paths.SnapshotsDir, "*.json"))
                    files.Add(new FileInfo(path));
                files.Sort(delegate(FileInfo a, FileInfo b)
                {
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });

                foreach (FileInfo file in files)
                {
                    SnapshotData data = Load(file.FullName);
                    if (data == null) continue;
                    SnapshotSummary summary = new SnapshotSummary();
                    summary.Path = file.FullName;
                    summary.FileName = file.Name;
                    summary.CreatedLocal = data.CreatedLocal == DateTime.MinValue
                        ? file.LastWriteTime : data.CreatedLocal;
                    summary.Reason = data.Reason;
                    foreach (WindowEntry window in data.Windows)
                        if (!window.IsBrowser && window.Restorable) summary.WindowCount++;
                    foreach (BrowserEntry browser in data.Browsers)
                        foreach (BrowserProfileEntry profile in browser.Profiles)
                            foreach (BrowserWindowEntry window in profile.Windows)
                                foreach (TabEntry tab in window.Tabs)
                                    if (tab.IsRestorable) summary.TabCount++;
                    result.Add(summary);
                }
            }
            catch (Exception ex) { Log.Warn("could not list snapshots: " + ex.Message); }
            return result;
        }

        public static SnapshotData Load(string path)
        {
            try
            {
                return Json.Read<SnapshotData>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                Log.Warn("unreadable snapshot " + Path.GetFileName(path) + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The snapshot the main window should open on: the one saved before the last
        /// shutdown or at logon, otherwise the newest with anything in it.
        /// </summary>
        public static SnapshotSummary Preferred()
        {
            return Preferred(List());
        }

        public static SnapshotSummary Preferred(List<SnapshotSummary> all)
        {
            if (all.Count == 0) return null;

            DateTime booted = SystemInfo.BootTime();

            foreach (SnapshotSummary s in all)
                if (s.Reason == "logon" && s.CreatedLocal >= booted) return s;
            foreach (SnapshotSummary s in all)
                if (s.Reason == "shutdown") return s;
            foreach (SnapshotSummary s in all)
                if (s.WindowCount + s.TabCount > 0) return s;
            return all[0];
        }
    }
}
