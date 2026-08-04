using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SessionRestore
{
    /// <summary>Finds installed Chromium browsers and reads their sessions.</summary>
    internal static class BrowserScanner
    {
        private class Definition
        {
            public string Id, Name, Exe, UserData;
            public Definition(string id, string name, string exe, string userData)
            {
                Id = id; Name = name; Exe = exe; UserData = userData;
            }
        }

        private static readonly Regex SessionFilePattern = new Regex(@"^Session_(\d+)$", RegexOptions.Compiled);

        private static string Local(string tail)
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), tail);
        }

        private static List<Definition> Definitions()
        {
            List<Definition> list = new List<Definition>();
            list.Add(new Definition("chrome", "Google Chrome", "chrome.exe", Local(@"Google\Chrome\User Data")));
            list.Add(new Definition("msedge", "Microsoft Edge", "msedge.exe", Local(@"Microsoft\Edge\User Data")));
            list.Add(new Definition("brave", "Brave", "brave.exe", Local(@"BraveSoftware\Brave-Browser\User Data")));
            list.Add(new Definition("yandex", "Yandex Browser", "browser.exe", Local(@"Yandex\YandexBrowser\User Data")));
            list.Add(new Definition("vivaldi", "Vivaldi", "vivaldi.exe", Local(@"Vivaldi\User Data")));
            list.Add(new Definition("opera", "Opera", "opera.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                             @"Opera Software\Opera Stable")));
            return list;
        }

        private static string ResolveExe(string exeName)
        {
            string[] keys = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + exeName
            };
            foreach (RegistryKey root in new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (string key in keys)
                {
                    try
                    {
                        using (RegistryKey sub = root.OpenSubKey(key))
                        {
                            if (sub == null) continue;
                            string value = sub.GetValue(null) as string;
                            if (!string.IsNullOrEmpty(value))
                            {
                                value = value.Trim('"');
                                if (File.Exists(value)) return value;
                            }
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        public static bool IsRunning(string exePath)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(exePath);
                return Process.GetProcessesByName(name).Length > 0;
            }
            catch { return false; }
        }

        /// <summary>Installed browsers with a readable profile folder.</summary>
        public static List<BrowserEntry> Installed()
        {
            List<BrowserEntry> found = new List<BrowserEntry>();
            foreach (Definition def in Definitions())
            {
                if (!Directory.Exists(def.UserData)) continue;
                string exe = ResolveExe(def.Exe);
                if (exe == null) continue;
                BrowserEntry entry = new BrowserEntry();
                entry.Id = def.Id;
                entry.Name = def.Name;
                entry.ExePath = exe;
                entry.UserDataDir = def.UserData;
                found.Add(entry);
            }
            return found;
        }

        private static Dictionary<string, string> ProfileDisplayNames(string userDataDir)
        {
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(userDataDir, "Local State");
                if (!File.Exists(path)) return names;
                byte[] raw = SnssReader.ReadShared(path);
                if (raw == null) return names;
                object parsed = Json.ReadLoose(Encoding.UTF8.GetString(raw));
                Dictionary<string, object> root = parsed as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("profile")) return names;
                Dictionary<string, object> profile = root["profile"] as Dictionary<string, object>;
                if (profile == null || !profile.ContainsKey("info_cache")) return names;
                Dictionary<string, object> cache = profile["info_cache"] as Dictionary<string, object>;
                if (cache == null) return names;
                foreach (KeyValuePair<string, object> pair in cache)
                {
                    Dictionary<string, object> info = pair.Value as Dictionary<string, object>;
                    if (info != null && info.ContainsKey("name") && info["name"] != null)
                        names[pair.Key] = Convert.ToString(info["name"]);
                }
            }
            catch (Exception ex) { Log.Warn("could not read profile names: " + ex.Message); }
            return names;
        }

        private static List<string> SessionFiles(string profileDir)
        {
            List<string> result = new List<string>();
            string sessions = Path.Combine(profileDir, "Sessions");
            if (!Directory.Exists(sessions)) return result;

            List<KeyValuePair<long, string>> found = new List<KeyValuePair<long, string>>();
            try
            {
                foreach (string file in Directory.GetFiles(sessions))
                {
                    Match m = SessionFilePattern.Match(Path.GetFileName(file));
                    if (!m.Success) continue;
                    long stamp;
                    if (long.TryParse(m.Groups[1].Value, out stamp))
                        found.Add(new KeyValuePair<long, string>(stamp, file));
                }
            }
            catch { return result; }

            found.Sort(delegate(KeyValuePair<long, string> a, KeyValuePair<long, string> b)
            {
                return b.Key.CompareTo(a.Key);
            });
            foreach (KeyValuePair<long, string> pair in found) result.Add(pair.Value);
            return result;
        }

        /// <summary>Reads every installed browser's most recent readable session.</summary>
        public static List<BrowserEntry> Capture()
        {
            List<BrowserEntry> results = new List<BrowserEntry>();
            foreach (BrowserEntry browser in Installed())
            {
                browser.IsRunning = IsRunning(browser.ExePath);
                Dictionary<string, string> displayNames = ProfileDisplayNames(browser.UserDataDir);

                string[] profileDirs;
                try { profileDirs = Directory.GetDirectories(browser.UserDataDir); }
                catch { continue; }
                Array.Sort(profileDirs, StringComparer.OrdinalIgnoreCase);

                foreach (string profileDir in profileDirs)
                {
                    string dirName = Path.GetFileName(profileDir);
                    bool looksLikeProfile = dirName.Equals("Default", StringComparison.OrdinalIgnoreCase)
                        || dirName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
                    if (!looksLikeProfile) continue;

                    byte[] blob = null;
                    string chosen = null;
                    foreach (string candidate in SessionFiles(profileDir))
                    {
                        blob = SnssReader.ReadShared(candidate);
                        if (blob != null) { chosen = candidate; break; }
                    }
                    if (blob == null) continue;

                    List<BrowserWindowEntry> windows = SnssReader.Parse(blob);
                    if (windows.Count == 0) continue;

                    int tabTotal = 0;
                    foreach (BrowserWindowEntry w in windows) tabTotal += w.TabCount;

                    BrowserProfileEntry profile = new BrowserProfileEntry();
                    profile.Directory = dirName;
                    profile.Name = displayNames.ContainsKey(dirName) ? displayNames[dirName] : dirName;
                    profile.SessionFile = chosen;
                    try
                    {
                        profile.SessionFileUtc = File.GetLastWriteTimeUtc(chosen)
                            .ToString("o", CultureInfo.InvariantCulture);
                    }
                    catch { }
                    profile.WindowCount = windows.Count;
                    profile.TabCount = tabTotal;
                    profile.Windows = windows;
                    browser.Profiles.Add(profile);
                }

                if (browser.Profiles.Count > 0) results.Add(browser);
            }
            return results;
        }
    }
}
