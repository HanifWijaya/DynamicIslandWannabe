using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace DynamicIsland.Helpers
{
    public static class FullscreenDetector
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private const int GWL_STYLE = -16;
        private const uint WS_CAPTION = 0x00C00000;
        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        /// <summary>
        /// Checks if the current foreground application is running in exclusive/borderless full screen mode (e.g. Games, F11).
        /// Standard maximized windows with titlebars/captions are NOT considered fullscreen.
        /// </summary>
        public static bool IsForegroundWindowFullscreen(Window appWindow)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;

            IntPtr ourHwnd = new WindowInteropHelper(appWindow).Handle;
            if (foreground == ourHwnd) return false;

            // Any window from Dynamic Island itself (e.g. SettingsWindow) is never considered foreign fullscreen
            GetWindowThreadProcessId(foreground, out uint pid);
            if (pid != 0 && pid == (uint)Environment.ProcessId) return false;

            IntPtr shell = GetShellWindow();
            IntPtr desktop = GetDesktopWindow();
            if (foreground == shell || foreground == desktop) return false;

            var className = new StringBuilder(256);
            GetClassName(foreground, className, className.Capacity);
            string cls = className.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return false;

            // 1. Check window style: standard windows with a caption/titlebar are NOT fullscreen (they are just maximized)
            int style = GetWindowLong(foreground, GWL_STYLE);
            if ((style & WS_CAPTION) == WS_CAPTION)
            {
                return false;
            }

            // 2. Check dimensions against the actual monitor where the window resides
            if (!GetWindowRect(foreground, out RECT windowRect)) return false;

            IntPtr hMonitor = MonitorFromWindow(foreground, MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero) return false;

            // Multi-monitor support: Only consider it fullscreen if the foreground window
            // is on the SAME monitor as Dynamic Island itself!
            IntPtr ourMonitor = MonitorFromWindow(ourHwnd, MONITOR_DEFAULTTONEAREST);
            if (ourMonitor != IntPtr.Zero && hMonitor != ourMonitor)
            {
                return false;
            }

            var monitorInfo = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(hMonitor, ref monitorInfo)) return false;

            // A true fullscreen window covers or exceeds the entire monitor (including taskbar region)
            return windowRect.Left <= monitorInfo.rcMonitor.Left &&
                   windowRect.Top <= monitorInfo.rcMonitor.Top &&
                   windowRect.Right >= monitorInfo.rcMonitor.Right &&
                   windowRect.Bottom >= monitorInfo.rcMonitor.Bottom;
        }
    }
}
