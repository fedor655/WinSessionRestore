using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SessionRestore
{
    internal static class Paths
    {
        public const string AppName = "SessionRestore";
        public const string DisplayName = "SessionRestore";

        /// <summary>Where snapshots, logs and settings live. Survives reinstalls.</summary>
        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
            }
        }

        /// <summary>Where the program itself is installed (per user, no admin needed).</summary>
        public static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Path.Combine("Programs", AppName));
            }
        }

        public static string SnapshotsDir { get { return Path.Combine(DataDir, "snapshots"); } }
        public static string LogsDir { get { return Path.Combine(DataDir, "logs"); } }
        public static string ConfigPath { get { return Path.Combine(DataDir, "settings.json"); } }

        public static void EnsureDataDirs()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(SnapshotsDir);
            Directory.CreateDirectory(LogsDir);
        }

        public static string ExecutablePath
        {
            get { return System.Reflection.Assembly.GetEntryAssembly().Location; }
        }
    }

    internal static class SystemInfo
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        /// <summary>When Windows last started, used to tell "this boot" from earlier ones.</summary>
        public static DateTime BootTime()
        {
            try { return DateTime.Now - TimeSpan.FromMilliseconds(GetTickCount64()); }
            catch { return DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount); }
        }
    }

    internal static class Log
    {
        private static readonly object Gate = new object();

        public static void Write(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message, Exception ex)
        {
            Write("ERROR", ex == null ? message : message + ": " + ex.Message);
        }

        public static void Write(string level, string message)
        {
            try
            {
                Paths.EnsureDataDirs();
                string file = Path.Combine(Paths.LogsDir,
                    DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".log");
                string line = string.Format("{0} [{1}] {2}{3}",
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    level, message, Environment.NewLine);
                lock (Gate) { File.AppendAllText(file, line, new UTF8Encoding(false)); }
            }
            catch { /* logging must never break the app */ }
        }
    }

    internal static class Json
    {
        private static JavaScriptSerializer Serializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            s.RecursionLimit = 200;
            return s;
        }

        public static string Write(object value)
        {
            return Pretty(Serializer().Serialize(value));
        }

        public static T Read<T>(string json)
        {
            return Serializer().Deserialize<T>(json);
        }

        public static object ReadLoose(string json)
        {
            return Serializer().DeserializeObject(json);
        }

        /// <summary>Snapshots are plain files a curious user may open, so indent them.</summary>
        private static string Pretty(string json)
        {
            StringBuilder sb = new StringBuilder(json.Length + json.Length / 4);
            int depth = 0;
            bool inString = false, escaped = false;
            foreach (char c in json)
            {
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                switch (c)
                {
                    case '"': inString = true; sb.Append(c); break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        depth++;
                        sb.Append(Environment.NewLine).Append(' ', depth);
                        break;
                    case '}':
                    case ']':
                        depth--;
                        sb.Append(Environment.NewLine).Append(' ', Math.Max(0, depth)).Append(c);
                        break;
                    case ',':
                        sb.Append(c).Append(Environment.NewLine).Append(' ', depth);
                        break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }
    }

    internal static class Settings
    {
        private static AppConfig _cached;

        public static AppConfig Current
        {
            get
            {
                if (_cached == null) _cached = Load();
                return _cached;
            }
        }

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(Paths.ConfigPath))
                {
                    string text = File.ReadAllText(Paths.ConfigPath, Encoding.UTF8);
                    AppConfig loaded = Json.Read<AppConfig>(text);
                    if (loaded != null)
                    {
                        AppConfig defaults = AppConfig.Defaults();
                        if (loaded.SnapshotIntervalMinutes < 1) loaded.SnapshotIntervalMinutes = defaults.SnapshotIntervalMinutes;
                        if (loaded.KeepSnapshots < 1) loaded.KeepSnapshots = defaults.KeepSnapshots;
                        if (loaded.ExcludeProcesses == null) loaded.ExcludeProcesses = defaults.ExcludeProcesses;
                        if (loaded.ExcludeTitlePatterns == null) loaded.ExcludeTitlePatterns = defaults.ExcludeTitlePatterns;
                        return loaded;
                    }
                }
            }
            catch (Exception ex) { Log.Warn("settings unreadable, using defaults: " + ex.Message); }
            return AppConfig.Defaults();
        }

        public static void Save(AppConfig config)
        {
            try
            {
                Paths.EnsureDataDirs();
                File.WriteAllText(Paths.ConfigPath, Json.Write(config), new UTF8Encoding(false));
                _cached = config;
            }
            catch (Exception ex) { Log.Error("could not save settings", ex); }
        }
    }
}
