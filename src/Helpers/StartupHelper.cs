using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace DynamicIsland.Helpers
{
    public static class StartupHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "DynamicIsland";

        /// <summary>
        /// Checks if the application is registered to run on Windows startup.
        /// </summary>
        public static bool IsRunOnStartupEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                return key?.GetValue(AppName) != null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartupHelper] Read Error: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Enables or disables the application running on Windows startup.
        /// </summary>
        public static bool SetRunOnStartup(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                if (key == null) return false;

                if (enable)
                {
                    string? exePath = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue(AppName, $"\"{exePath}\"");
                        return true;
                    }
                }
                else
                {
                    key.DeleteValue(AppName, false);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[StartupHelper] Write Error: {ex.Message}");
            }
            return false;
        }
    }
}
