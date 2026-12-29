using System;
using System.Collections.Generic;

namespace SessionRestore
{
    public class TabEntry
    {
        public int Index { get; set; }
        public string Url { get; set; }
        public string Title { get; set; }
        public bool Pinned { get; set; }
        public bool Active { get; set; }

        public bool IsRestorable
        {
            get
            {
                if (string.IsNullOrEmpty(Url)) return false;
                string u = Url.ToLowerInvariant();
                return u.StartsWith("http://") || u.StartsWith("https://")
                    || u.StartsWith("file://") || u.StartsWith("ftp://");
            }
        }
    }

    public class BrowserWindowEntry
    {
        public int WindowId { get; set; }
        public string ShowState { get; set; }
        public bool IsActive { get; set; }
        public int TabCount { get; set; }
        public List<TabEntry> Tabs { get; set; }

        public BrowserWindowEntry() { Tabs = new List<TabEntry>(); }
    }

    public class BrowserProfileEntry
    {
        public string Directory { get; set; }
        public string Name { get; set; }
        public string SessionFile { get; set; }
        public string SessionFileUtc { get; set; }
        public int WindowCount { get; set; }
        public int TabCount { get; set; }
        public List<BrowserWindowEntry> Windows { get; set; }

        public BrowserProfileEntry() { Windows = new List<BrowserWindowEntry>(); }
    }

    public class BrowserEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ExePath { get; set; }
        public string UserDataDir { get; set; }
        public bool IsRunning { get; set; }
        public List<BrowserProfileEntry> Profiles { get; set; }

        public BrowserEntry() { Profiles = new List<BrowserProfileEntry>(); }
    }

    public class WindowEntry
    {
        public string Title { get; set; }
        public string ClassName { get; set; }
        public string ProcessName { get; set; }
        public string ExePath { get; set; }
        public string Arguments { get; set; }
        public string Aumid { get; set; }
        public string Folder { get; set; }
        public bool IsUwp { get; set; }
        public bool IsBrowser { get; set; }
        public bool Cloaked { get; set; }
        public bool Minimized { get; set; }
        public bool Maximized { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int ShowCmd { get; set; }
        public int ZOrder { get; set; }
        public bool Restorable { get; set; }

        /// <summary>Identifies one row in the picker.</summary>
        public string RowKey
        {
            get { return (ProcessName ?? "?") + "|" + (Title ?? ""); }
        }

        /// <summary>Identifies one thing to start: the app plus what it was opened on.</summary>
        public string LaunchKey
        {
            get
            {
                if (!string.IsNullOrEmpty(Folder)) return "folder|" + Folder.ToLowerInvariant();
                if (IsUwp && !string.IsNullOrEmpty(Aumid)) return "uwp|" + Aumid.ToLowerInvariant();
                string exe = string.IsNullOrEmpty(ExePath) ? (ProcessName ?? "?") : ExePath.ToLowerInvariant();
                return "exe|" + exe + "|" + (Arguments ?? "");
            }
        }
    }

    public class SnapshotData
    {
        public int Schema { get; set; }
        public string CreatedUtc { get; set; }
        public string Reason { get; set; }
        public string Computer { get; set; }
        public string InheritedFrom { get; set; }
        public int WindowCount { get; set; }
        public int TabCount { get; set; }
        public List<WindowEntry> Windows { get; set; }
        public List<BrowserEntry> Browsers { get; set; }

        public SnapshotData()
        {
            Schema = 2;
            Windows = new List<WindowEntry>();
            Browsers = new List<BrowserEntry>();
        }

        public DateTime CreatedLocal
        {
            get
            {
                DateTime parsed;
                if (DateTime.TryParse(CreatedUtc, null,
                        System.Globalization.DateTimeStyles.RoundtripKind, out parsed))
                    return parsed.ToLocalTime();
                return DateTime.MinValue;
            }
        }
    }

    /// <summary>A snapshot file without its payload, for the picker list.</summary>
    public class SnapshotSummary
    {
        public string Path { get; set; }
        public string FileName { get; set; }
        public DateTime CreatedLocal { get; set; }
        public string Reason { get; set; }
        /// <summary>Only what can actually be opened again, the same numbers the window shows.</summary>
        public int WindowCount { get; set; }
        public int TabCount { get; set; }

        /// <summary>"6 apps, 10 tabs", leaving out whichever there is none of.</summary>
        public string CountsText
        {
            get
            {
                if (TabCount == 0) return L.N("count.apps", WindowCount);
                if (WindowCount == 0) return L.N("count.tabs", TabCount);
                return L.N("count.apps", WindowCount) + ", " + L.N("count.tabs", TabCount);
            }
        }

        /// <summary>Empty for the ordinary timed saves, which need no explanation.</summary>
        public string ReasonText
        {
            get
            {
                switch (Reason)
                {
                    case "shutdown":
                    case "logon":
                    case "periodic":
                    case "manual":
                    case "install":
                        return L.T("reason." + Reason);
                    default:
                        return Reason ?? "";
                }
            }
        }
    }

    public class AppConfig
    {
        /// <summary>"ru", "en", "zh", or null to follow Windows.</summary>
        public string Language { get; set; }
        public int SnapshotIntervalMinutes { get; set; }
        public int KeepSnapshots { get; set; }
        public bool SaveOnShutdown { get; set; }
        public bool StartWithWindows { get; set; }
        public bool RestoreWindowPositions { get; set; }
        public bool PreferNativeBrowserRestore { get; set; }
        public bool ShowWindowOnLogon { get; set; }
        public int WindowSettleSeconds { get; set; }
        public int LaunchDelayMs { get; set; }
        public int BrowserWindowDelayMs { get; set; }
        public List<string> ExcludeProcesses { get; set; }
        public List<string> ExcludeTitlePatterns { get; set; }

        public static AppConfig Defaults()
        {
            AppConfig c = new AppConfig();
            c.SnapshotIntervalMinutes = 5;
            c.KeepSnapshots = 60;
            c.SaveOnShutdown = true;
            c.StartWithWindows = true;
            c.RestoreWindowPositions = true;
            c.PreferNativeBrowserRestore = true;
            c.ShowWindowOnLogon = false;
            c.WindowSettleSeconds = 15;
            c.LaunchDelayMs = 700;
            c.BrowserWindowDelayMs = 1500;
            c.ExcludeProcesses = new List<string>(new string[] {
                "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost",
                "TextInputHost", "LockApp", "PickerHost", "Widgets", "WidgetBoard",
                "dwm", "sihost", "ApplicationFrameHost", "SessionRestore"
            });
            c.ExcludeTitlePatterns = new List<string>();
            return c;
        }
    }
}
