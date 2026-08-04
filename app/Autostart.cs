using System;
using Microsoft.Win32;

namespace SessionRestore
{
    /// <summary>Runs the background agent at sign-in. Per user, so no admin rights needed.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SessionRestore";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (key == null) return false;
                    return key.GetValue(ValueName) as string != null;
                }
            }
            catch { return false; }
        }

        public static void Enable(string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key != null) key.SetValue(ValueName, "\"" + exePath + "\" --tray");
                }
                Log.Write("autostart enabled for " + exePath);
            }
            catch (Exception ex) { Log.Error("could not enable autostart", ex); }
        }

        public static void Disable()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null && key.GetValue(ValueName) != null) key.DeleteValue(ValueName);
                }
                Log.Write("autostart disabled");
            }
            catch (Exception ex) { Log.Error("could not disable autostart", ex); }
        }
    }
}
