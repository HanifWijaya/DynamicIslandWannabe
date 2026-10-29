using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DynamicIsland.Models;

namespace DynamicIsland.Helpers
{
    public static class ForegroundAppHelper
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern uint ExtractIconEx(string szFileName, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        /// <summary>
        /// Gets the normalized process name of the active foreground window.
        /// </summary>
        public static string GetActiveForegroundProcessName(out IntPtr foregroundHwnd)
        {
            foregroundHwnd = GetForegroundWindow();
            if (foregroundHwnd == IntPtr.Zero) return string.Empty;

            GetWindowThreadProcessId(foregroundHwnd, out uint pid);
            if (pid == 0) return string.Empty;

            try
            {
                using var proc = Process.GetProcessById((int)pid);
                return proc.ProcessName.ToLowerInvariant();
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Checks if the window belongs to Windows shell or desktop or DynamicIsland itself.
        /// </summary>
        public static bool IsSpecialSystemWindow(IntPtr hwnd, IntPtr ourHwnd)
        {
            if (hwnd == IntPtr.Zero) return true;
            if (hwnd == ourHwnd) return true;

            // Any window belonging to Dynamic Island itself should never cause island to hide
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != 0 && pid == (uint)Environment.ProcessId)
            {
                return true;
            }

            var className = new StringBuilder(256);
            GetClassName(hwnd, className, className.Capacity);
            string cls = className.ToString();

            return cls == "Progman" ||
                   cls == "WorkerW" ||
                   cls == "Shell_TrayWnd" ||
                   cls == "Shell_SecondaryTrayWnd" ||
                   cls == "Windows.UI.Core.CoreWindow";
        }

        /// <summary>
        /// Determines whether Dynamic Island should be visible given current foreground window and AppSettings.
        /// </summary>
        public static bool ShouldShowIsland(AppSettings settings, Window islandWindow, bool currentlyVisible)
        {
            if (settings.Mode == OverlayMode.AllApps)
            {
                return true;
            }

            IntPtr ourHwnd = new WindowInteropHelper(islandWindow).Handle;
            string procName = GetActiveForegroundProcessName(out IntPtr fgHwnd);

            // Don't hide if user clicked Desktop, Taskbar, or Dynamic Island
            if (IsSpecialSystemWindow(fgHwnd, ourHwnd))
            {
                return currentlyVisible;
            }

            if (string.IsNullOrEmpty(procName))
            {
                return currentlyVisible;
            }

            // If the foreground process is Dynamic Island itself (e.g. SettingsWindow), always keep island visible
            if (string.Equals(procName, "dynamicisland", StringComparison.OrdinalIgnoreCase))
            {
                return currentlyVisible;
            }

            var targets = new HashSet<string>(settings.TargetProcesses.Select(p => p.ToLowerInvariant().Trim()));

            if (settings.Mode == OverlayMode.Whitelist)
            {
                return targets.Contains(procName);
            }
            else if (settings.Mode == OverlayMode.Blacklist)
            {
                return !targets.Contains(procName);
            }

            return true;
        }

        /// <summary>
        /// Enumerates currently active, interactive desktop applications.
        /// </summary>
        public static List<RunningAppInfo> GetRunningDesktopApplications(IEnumerable<string>? selectedProcesses = null)
        {
            var selectedSet = new HashSet<string>(
                (selectedProcesses ?? Enumerable.Empty<string>()).Select(s => s.ToLowerInvariant().Trim()));

            var result = new Dictionary<string, RunningAppInfo>(StringComparer.OrdinalIgnoreCase);

            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;

                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

                var titleBuilder = new StringBuilder(512);
                GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
                string title = titleBuilder.ToString().Trim();

                if (string.IsNullOrEmpty(title)) return true;

                GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid == 0) return true;

                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    string procName = proc.ProcessName.ToLowerInvariant();

                    if (procName == "explorer" && (title == "Program Manager" || title == "Task Switching"))
                        return true;

                    if (!result.ContainsKey(procName))
                    {
                        BitmapSource? iconSource = null;
                        try
                        {
                            string? mainModulePath = proc.MainModule?.FileName;
                            if (!string.IsNullOrEmpty(mainModulePath) && File.Exists(mainModulePath))
                            {
                                ExtractIconEx(mainModulePath, 0, out IntPtr hLarge, out IntPtr hSmall, 1);
                                IntPtr hIcon = hSmall != IntPtr.Zero ? hSmall : hLarge;
                                if (hIcon != IntPtr.Zero)
                                {
                                    try
                                    {
                                        var src = Imaging.CreateBitmapSourceFromHIcon(
                                            hIcon,
                                            Int32Rect.Empty,
                                            BitmapSizeOptions.FromEmptyOptions());
                                        src.Freeze();
                                        iconSource = src;
                                    }
                                    finally
                                    {
                                        if (hLarge != IntPtr.Zero) DestroyIcon(hLarge);
                                        if (hSmall != IntPtr.Zero && hSmall != hLarge) DestroyIcon(hSmall);
                                    }
                                }
                            }
                        }
                        catch
                        {
                            // Ignore access errors on system processes
                        }

                        result[procName] = new RunningAppInfo
                        {
                            ProcessName = procName,
                            WindowTitle = title,
                            IsSelected = selectedSet.Contains(procName),
                            Icon = iconSource
                        };
                    }
                }
                catch
                {
                    // Ignore processes that exited or cannot be inspected
                }

                return true;
            }, IntPtr.Zero);

            foreach (var savedProc in selectedSet)
            {
                if (!result.ContainsKey(savedProc))
                {
                    result[savedProc] = new RunningAppInfo
                    {
                        ProcessName = savedProc,
                        WindowTitle = "Offline / Not Running",
                        IsSelected = true
                    };
                }
            }

            return result.Values
                .OrderByDescending(x => x.IsSelected)
                .ThenBy(x => x.ProcessName)
                .ToList();
        }
    }
}
