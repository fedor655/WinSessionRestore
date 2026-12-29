using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace SessionRestore
{
    /// <summary>Builds the list of windows a person would say they have open.</summary>
    internal static class WindowScanner
    {
        /// <summary>Shell furniture that is always present and must never be "restored".</summary>
        private static readonly HashSet<string> JunkClasses =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
                "MultitaskingViewFrame", "ForegroundStaging", "XamlExplorerHostIslandWindow",
                "Windows.UI.Core.CoreWindow", "EdgeUiInputTopWndClass", "NarratorHelperWindow",
                "TaskListThumbnailWnd", "TaskListOverlayWnd", "Xaml_WindowedPopupClass"
            };

        private class RawWindow
        {
            public IntPtr Handle;
            public uint ProcessId;
            public string Title;
            public string ClassName;
            public int X, Y, Width, Height, ShowCmd, ZOrder;
            public bool Cloaked;
        }

        private static List<RawWindow> TopLevelWindows()
        {
            List<RawWindow> found = new List<RawWindow>();
            int order = 0;
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;
                if ((Native.GetWindowLong(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) return true;
                if ((Native.GetWindowLong(h, Native.GWL_STYLE) & Native.WS_CHILD) != 0) return true;

                string title = Native.TextOf(h);
                if (title.Length == 0) return true;
                string cls = Native.ClassOf(h);
                if (JunkClasses.Contains(cls)) return true;

                Native.WINDOWPLACEMENT wp = new Native.WINDOWPLACEMENT();
                wp.length = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT));
                if (!Native.GetWindowPlacement(h, ref wp)) return true;

                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);

                RawWindow raw = new RawWindow();
                raw.Handle = h;
                raw.ProcessId = pid;
                raw.Title = title;
                raw.ClassName = cls;
                raw.X = wp.rcNormalPosition.Left;
                raw.Y = wp.rcNormalPosition.Top;
                raw.Width = wp.rcNormalPosition.Right - wp.rcNormalPosition.Left;
                raw.Height = wp.rcNormalPosition.Bottom - wp.rcNormalPosition.Top;
                raw.ShowCmd = wp.showCmd;
                // Cloaked windows are kept: a suspended Store app or a window on
                // another virtual desktop is still one the user has open.
                raw.Cloaked = Native.IsCloaked(h);
                raw.ZOrder = order++;
                found.Add(raw);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private class ProcessFacts
        {
            public string Name;
            public string ExePath;
            public string CommandLine;
        }

        private static Dictionary<uint, ProcessFacts> ProcessTable()
        {
            Dictionary<uint, ProcessFacts> table = new Dictionary<uint, ProcessFacts>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT ProcessId, Name, ExecutablePath, CommandLine FROM Win32_Process"))
                using (ManagementObjectCollection rows = searcher.Get())
                {
                    foreach (ManagementObject row in rows)
                    {
                        try
                        {
                            ProcessFacts facts = new ProcessFacts();
                            facts.Name = row["Name"] as string;
                            facts.ExePath = row["ExecutablePath"] as string;
                            facts.CommandLine = row["CommandLine"] as string;
                            table[Convert.ToUInt32(row["ProcessId"])] = facts;
                        }
                        catch { }
                        finally { row.Dispose(); }
                    }
                }
            }
            catch (Exception ex) { Log.Warn("WMI process query failed: " + ex.Message); }
            return table;
        }

        /// <summary>
        /// Explorer windows all belong to one explorer.exe, so the folder each shows is
        /// in no command line. The shell exposes it through Shell.Application.
        /// </summary>
        private static Dictionary<long, string> ExplorerFolders()
        {
            Dictionary<long, string> map = new Dictionary<long, string>();
            object shell = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return map;
                shell = Activator.CreateInstance(shellType);
                object windows = shellType.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                if (windows == null) return map;
                Type windowsType = windows.GetType();
                int count = Convert.ToInt32(windowsType.InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));

                for (int i = 0; i < count; i++)
                {
                    object window = null;
                    try
                    {
                        window = windowsType.InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (window == null) continue;
                        Type wt = window.GetType();
                        string url = wt.InvokeMember("LocationURL", BindingFlags.GetProperty, null, window, null) as string;
                        if (string.IsNullOrEmpty(url)) continue;
                        if (!url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) continue;
                        string path = new Uri(url).LocalPath;
                        long hwnd = Convert.ToInt64(wt.InvokeMember("HWND", BindingFlags.GetProperty, null, window, null));
                        map[hwnd] = path;
                    }
                    catch { }
                    finally
                    {
                        if (window != null && System.Runtime.InteropServices.Marshal.IsComObject(window))
                            System.Runtime.InteropServices.Marshal.ReleaseComObject(window);
                    }
                }
            }
            catch (Exception ex) { Log.Warn("could not query Explorer windows: " + ex.Message); }
            finally
            {
                if (shell != null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
            return map;
        }

        /// <summary>
        /// Some apps are launched with a throwaway session token rather than the file
        /// they show. Windows 11 Notepad is the common case: it passes /SESSION:&lt;base64&gt;
        /// with the document path buried inside as UTF-16. Recover that path when the
        /// file still exists, otherwise drop the token - replaying it does nothing good.
        /// </summary>
        private static string CleanArguments(string arguments)
        {
            if (string.IsNullOrEmpty(arguments)) return "";
            if (!arguments.StartsWith("/SESSION:", StringComparison.OrdinalIgnoreCase)) return arguments;

            try
            {
                string payload = arguments.Substring("/SESSION:".Length).Trim();
                int space = payload.IndexOf(' ');
                if (space > 0) payload = payload.Substring(0, space);
                byte[] blob = Convert.FromBase64String(payload);

                // The header length is not a multiple of two, so the UTF-16 text can
                // start on an odd byte. Try both alignments.
                for (int offset = 0; offset <= 1; offset++)
                {
                    if (blob.Length <= offset) break;
                    string text = Encoding.Unicode.GetString(blob, offset, (blob.Length - offset) & ~1);
                    foreach (Match match in Regex.Matches(text, @"[A-Za-z]:\\[^\0]{1,400}"))
                    {
                        string path = match.Value.Trim();
                        if (File.Exists(path)) return "\"" + path + "\"";
                    }
                }
            }
            catch { }
            return "";
        }

        /// <summary>Strips the executable from a command line, leaving the arguments.</summary>
        private static string SplitArguments(string commandLine, string exePath)
        {
            if (string.IsNullOrEmpty(commandLine)) return "";
            string line = commandLine.Trim();
            if (line.StartsWith("\""))
            {
                int close = line.IndexOf('"', 1);
                return close >= 0 ? line.Substring(close + 1).Trim() : "";
            }
            if (!string.IsNullOrEmpty(exePath) &&
                line.StartsWith(exePath, StringComparison.OrdinalIgnoreCase))
                return line.Substring(exePath.Length).Trim();
            int space = line.IndexOf(' ');
            return space >= 0 ? line.Substring(space + 1).Trim() : "";
        }

        private static bool MatchesPattern(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return false;
            string regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            return Regex.IsMatch(text ?? "", regex, RegexOptions.IgnoreCase);
        }

        public static List<WindowEntry> Scan(AppConfig config)
        {
            if (config == null) config = Settings.Current;
            Dictionary<uint, ProcessFacts> processes = ProcessTable();
            Dictionary<long, string> folders = ExplorerFolders();

            HashSet<string> browserExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BrowserEntry b in BrowserScanner.Installed()) browserExes.Add(b.ExePath);

            HashSet<string> excludedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (config.ExcludeProcesses != null)
                foreach (string name in config.ExcludeProcesses) excludedProcesses.Add(name);

            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            List<WindowEntry> result = new List<WindowEntry>();
            foreach (RawWindow raw in TopLevelWindows())
            {
                // The setup window is open while the first snapshot is taken.
                if (raw.ProcessId == self) continue;
                bool isUwp = raw.ClassName == "ApplicationFrameWindow";
                uint targetPid = raw.ProcessId;
                string aumid = null;

                if (isUwp)
                {
                    // The frame keeps its AppUserModelID even while the app is suspended
                    // and its CoreWindow has been torn down.
                    aumid = AppUserModelId.Get(raw.Handle);
                    uint inner = Native.CoreWindowProcessId(raw.Handle);
                    if (inner != 0) targetPid = inner;
                }

                ProcessFacts facts;
                processes.TryGetValue(targetPid, out facts);
                string exePath = facts != null ? facts.ExePath : null;
                string procName = facts != null && facts.Name != null
                    ? Path.GetFileNameWithoutExtension(facts.Name) : null;

                if (string.IsNullOrEmpty(exePath)) exePath = Native.ProcessPath(targetPid);
                if (string.IsNullOrEmpty(procName) && !string.IsNullOrEmpty(exePath))
                    procName = Path.GetFileNameWithoutExtension(exePath);

                if (isUwp)
                {
                    exePath = null;                       // relaunched through the shell
                    if (string.IsNullOrEmpty(procName) || procName == "ApplicationFrameHost")
                    {
                        procName = "UWP";
                        if (!string.IsNullOrEmpty(aumid))
                        {
                            string[] parts = aumid.Split('!');
                            procName = parts[parts.Length - 1];
                        }
                    }
                }

                if (string.IsNullOrEmpty(procName)) procName = "pid " + targetPid;
                if (excludedProcesses.Contains(procName)) continue;

                bool excluded = false;
                if (config.ExcludeTitlePatterns != null)
                    foreach (string pattern in config.ExcludeTitlePatterns)
                        if (MatchesPattern(raw.Title, pattern)) { excluded = true; break; }
                if (excluded) continue;

                string folder = null;
                folders.TryGetValue(raw.Handle.ToInt64(), out folder);

                WindowEntry entry = new WindowEntry();
                entry.Title = raw.Title;
                entry.ClassName = raw.ClassName;
                entry.ProcessName = procName;
                entry.ExePath = exePath;
                entry.Aumid = aumid;
                entry.Folder = folder;
                entry.IsUwp = isUwp;
                entry.IsBrowser = !string.IsNullOrEmpty(exePath) && browserExes.Contains(exePath);
                entry.Cloaked = raw.Cloaked;
                entry.X = raw.X;
                entry.Y = raw.Y;
                entry.Width = raw.Width;
                entry.Height = raw.Height;
                entry.ShowCmd = raw.ShowCmd;
                entry.Minimized = raw.ShowCmd == 2 || raw.ShowCmd == 6 || raw.ShowCmd == 7;
                entry.Maximized = raw.ShowCmd == 3;
                entry.ZOrder = raw.ZOrder;
                entry.Arguments = folder != null
                    ? "\"" + folder + "\""
                    : (facts != null && exePath != null
                        ? CleanArguments(SplitArguments(facts.CommandLine, exePath)) : "");
                entry.Restorable = !string.IsNullOrEmpty(exePath)
                                   || !string.IsNullOrEmpty(aumid)
                                   || !string.IsNullOrEmpty(folder);
                result.Add(entry);
            }
            return result;
        }
    }
}
