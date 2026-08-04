using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SessionRestore
{
    /// <summary>
    /// Reads Chromium session files (SNSS). Chromium stores the live session as an
    /// append-only command log; replaying it rebuilds the windows and their tabs.
    /// The file of a running browser is locked, so callers fall back to the newest
    /// readable one - right after a reboot that file is the full pre-reboot state.
    /// </summary>
    internal static class SnssReader
    {
        // chrome/browser/sessions/session_service_commands.cc
        private const byte CmdSetTabWindow = 0;
        private const byte CmdSetTabIndexInWindow = 2;
        private const byte CmdUpdateTabNavigation = 6;
        private const byte CmdSetSelectedNavigationIndex = 7;
        private const byte CmdSetSelectedTabInIndex = 8;
        private const byte CmdSetWindowType = 9;
        private const byte CmdSetPinnedState = 12;
        private const byte CmdTabClosed = 16;
        private const byte CmdWindowClosed = 17;
        private const byte CmdSetActiveWindow = 20;

        private const uint GenericRead = 0x80000000;
        private const uint FileShareAll = 0x7;
        private const uint OpenExisting = 3;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string path, uint access, uint share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr handle, byte[] buffer, int toRead,
            out int read, IntPtr overlapped);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>Reads a file tolerating other readers/writers. Null when exclusively locked.</summary>
        public static byte[] ReadShared(string path)
        {
            IntPtr handle = CreateFileW(path, GenericRead, FileShareAll, IntPtr.Zero,
                                        OpenExisting, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) return null;
            try
            {
                using (MemoryStream output = new MemoryStream())
                {
                    byte[] buffer = new byte[1 << 20];
                    while (true)
                    {
                        int read;
                        if (!ReadFile(handle, buffer, buffer.Length, out read, IntPtr.Zero)) return null;
                        if (read == 0) break;
                        output.Write(buffer, 0, read);
                    }
                    return output.ToArray();
                }
            }
            finally { CloseHandle(handle); }
        }

        /// <summary>Reader for base::Pickle payloads (fields padded to 4 bytes).</summary>
        private class Pickle
        {
            private readonly byte[] _buf;
            private readonly int _end;
            private int _pos;

            public Pickle(byte[] payload)
            {
                int length = BitConverter.ToInt32(payload, 0);
                _buf = payload;
                _pos = 4;
                _end = Math.Min(payload.Length, 4 + Math.Max(0, length));
            }

            private void Advance(int size) { _pos += (size + 3) & ~3; }

            public int Int32()
            {
                if (_pos + 4 > _end) throw new InvalidDataException("pickle overrun");
                int value = BitConverter.ToInt32(_buf, _pos);
                _pos += 4;
                return value;
            }

            public string Utf8()
            {
                int length = Int32();
                if (length < 0 || _pos + length > _end) throw new InvalidDataException("bad string");
                string value = Encoding.UTF8.GetString(_buf, _pos, length);
                Advance(length);
                return value;
            }

            public string Utf16()
            {
                int length = Int32();
                if (length < 0 || _pos + 2 * length > _end) throw new InvalidDataException("bad string16");
                string value = Encoding.Unicode.GetString(_buf, _pos, 2 * length);
                Advance(2 * length);
                return value;
            }
        }

        private static string ShowStateName(int value)
        {
            switch (value)
            {
                case 2: return "minimized";
                case 3: return "maximized";
                case 5: return "fullscreen";
                default: return "normal";
            }
        }

        public static List<BrowserWindowEntry> Parse(byte[] blob)
        {
            List<BrowserWindowEntry> result = new List<BrowserWindowEntry>();
            if (blob == null || blob.Length < 8) return result;
            if (blob[0] != 'S' || blob[1] != 'N' || blob[2] != 'S' || blob[3] != 'S') return result;

            Dictionary<int, int> tabWindow = new Dictionary<int, int>();
            Dictionary<int, int> tabIndex = new Dictionary<int, int>();
            Dictionary<int, bool> tabPinned = new Dictionary<int, bool>();
            Dictionary<int, Dictionary<int, string[]>> navs = new Dictionary<int, Dictionary<int, string[]>>();
            Dictionary<int, int> selectedNav = new Dictionary<int, int>();
            Dictionary<int, int> selectedTab = new Dictionary<int, int>();
            Dictionary<int, string> windowState = new Dictionary<int, string>();
            HashSet<int> closedTabs = new HashSet<int>();
            HashSet<int> closedWindows = new HashSet<int>();
            int activeWindow = 0;

            int pos = 8;
            while (pos + 2 <= blob.Length)
            {
                int size = BitConverter.ToUInt16(blob, pos);
                pos += 2;
                if (size == 0 || pos + size > blob.Length) break;   // trailing partial write
                byte id = blob[pos];
                int payloadStart = pos + 1;
                int payloadLength = size - 1;
                pos += size;

                try
                {
                    switch (id)
                    {
                        case CmdUpdateTabNavigation:
                        {
                            byte[] payload = new byte[payloadLength];
                            Array.Copy(blob, payloadStart, payload, 0, payloadLength);
                            Pickle pickle = new Pickle(payload);
                            int tabId = pickle.Int32();
                            int index = pickle.Int32();
                            string url = pickle.Utf8();
                            string title = pickle.Utf16();
                            if (!navs.ContainsKey(tabId)) navs[tabId] = new Dictionary<int, string[]>();
                            navs[tabId][index] = new string[] { url, title };
                            break;
                        }
                        case CmdSetTabWindow:
                            if (payloadLength >= 8)
                                tabWindow[BitConverter.ToInt32(blob, payloadStart + 4)] =
                                    BitConverter.ToInt32(blob, payloadStart);
                            break;
                        case CmdSetTabIndexInWindow:
                            if (payloadLength >= 8)
                                tabIndex[BitConverter.ToInt32(blob, payloadStart)] =
                                    BitConverter.ToInt32(blob, payloadStart + 4);
                            break;
                        case CmdSetSelectedNavigationIndex:
                            if (payloadLength >= 8)
                                selectedNav[BitConverter.ToInt32(blob, payloadStart)] =
                                    BitConverter.ToInt32(blob, payloadStart + 4);
                            break;
                        case CmdSetSelectedTabInIndex:
                            if (payloadLength >= 8)
                                selectedTab[BitConverter.ToInt32(blob, payloadStart)] =
                                    BitConverter.ToInt32(blob, payloadStart + 4);
                            break;
                        case CmdSetWindowType:
                            if (payloadLength >= 8)
                                windowState[BitConverter.ToInt32(blob, payloadStart)] = "normal";
                            break;
                        case CmdSetPinnedState:
                            if (payloadLength >= 5)
                                tabPinned[BitConverter.ToInt32(blob, payloadStart)] =
                                    blob[payloadStart + 4] != 0;
                            break;
                        case CmdTabClosed:
                            if (payloadLength >= 4) closedTabs.Add(BitConverter.ToInt32(blob, payloadStart));
                            break;
                        case CmdWindowClosed:
                            if (payloadLength >= 4) closedWindows.Add(BitConverter.ToInt32(blob, payloadStart));
                            break;
                        case CmdSetActiveWindow:
                            if (payloadLength >= 4) activeWindow = BitConverter.ToInt32(blob, payloadStart);
                            break;
                    }
                }
                catch { /* one damaged record must not lose the rest */ }
            }

            // Assemble tabs, dropping the ones closed during the session.
            Dictionary<int, List<TabEntry>> byWindow = new Dictionary<int, List<TabEntry>>();
            foreach (KeyValuePair<int, int> pair in tabWindow)
            {
                int tabId = pair.Key, windowId = pair.Value;
                if (closedTabs.Contains(tabId) || closedWindows.Contains(windowId)) continue;
                Dictionary<int, string[]> entries;
                if (!navs.TryGetValue(tabId, out entries) || entries.Count == 0) continue;

                int wanted;
                if (!selectedNav.TryGetValue(tabId, out wanted) || !entries.ContainsKey(wanted))
                {
                    wanted = int.MinValue;
                    foreach (int key in entries.Keys) if (key > wanted) wanted = key;
                }
                string[] nav = entries[wanted];
                if (string.IsNullOrEmpty(nav[0])) continue;

                TabEntry tab = new TabEntry();
                tab.Index = tabIndex.ContainsKey(tabId) ? tabIndex[tabId] : int.MaxValue;
                tab.Url = nav[0];
                tab.Title = nav[1];
                tab.Pinned = tabPinned.ContainsKey(tabId) && tabPinned[tabId];

                if (!byWindow.ContainsKey(windowId)) byWindow[windowId] = new List<TabEntry>();
                byWindow[windowId].Add(tab);
            }

            foreach (KeyValuePair<int, List<TabEntry>> pair in byWindow)
            {
                List<TabEntry> tabs = pair.Value;
                tabs.Sort(delegate(TabEntry a, TabEntry b) { return a.Index.CompareTo(b.Index); });
                int selected = selectedTab.ContainsKey(pair.Key) ? selectedTab[pair.Key] : 0;
                for (int i = 0; i < tabs.Count; i++)
                {
                    tabs[i].Active = tabs[i].Index == selected;
                    tabs[i].Index = i;
                }
                BrowserWindowEntry window = new BrowserWindowEntry();
                window.WindowId = pair.Key;
                window.IsActive = pair.Key == activeWindow;
                window.ShowState = windowState.ContainsKey(pair.Key) ? windowState[pair.Key] : "normal";
                window.TabCount = tabs.Count;
                window.Tabs = tabs;
                result.Add(window);
            }

            // Active window first, then the biggest: that is the user's main window.
            result.Sort(delegate(BrowserWindowEntry a, BrowserWindowEntry b)
            {
                if (a.IsActive != b.IsActive) return a.IsActive ? -1 : 1;
                return b.TabCount.CompareTo(a.TabCount);
            });
            return result;
        }
    }
}
