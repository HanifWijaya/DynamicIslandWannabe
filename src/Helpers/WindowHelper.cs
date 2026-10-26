using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DynamicIsland.Helpers
{
    public static class WindowHelper
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        private const byte VK_VOLUME_UP = 0xAF;
        private const byte VK_VOLUME_DOWN = 0xAE;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        /// <summary>
        /// Retrieves the monitor bounds and working area bounds for a given window handle.
        /// </summary>
        public static bool GetWindowMonitorRects(IntPtr hWnd, out RECT rcMonitor, out RECT rcWork)
        {
            rcMonitor = default;
            rcWork = default;
            IntPtr hMonitor = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero) return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMonitor, ref mi))
            {
                rcMonitor = mi.rcMonitor;
                rcWork = mi.rcWork;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Hides the window from Alt+Tab and taskbar by setting WS_EX_TOOLWINDOW.
        /// </summary>
        public static void SetToolWindow(Window window)
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.EnsureHandle();

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        /// <summary>
        /// Ensures window stays TopMost without stealing focus.
        /// </summary>
        public static void MakeTopmost(Window window)
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.EnsureHandle();
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>
        /// Centers the window horizontally at the top of the monitor currently containing the window,
        /// fully supporting multi-monitor and per-monitor DPI scaling with physical pixel precision.
        /// </summary>
        public static void CenterTop(Window window, double targetWidth, double topMargin = 10)
        {
            try
            {
                var helper = new WindowInteropHelper(window);
                IntPtr hwnd = helper.EnsureHandle();
                IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMonitor, ref mi))
                {
                    DpiScale dpi = VisualTreeHelper.GetDpi(window);

                    int winWidth = 0;
                    if (GetWindowRect(hwnd, out RECT winRect))
                    {
                        winWidth = winRect.Right - winRect.Left;
                    }

                    if (winWidth <= 0)
                    {
                        winWidth = (int)Math.Round(targetWidth * dpi.DpiScaleX);
                    }

                    int monitorWidth = mi.rcMonitor.Right - mi.rcMonitor.Left;
                    int physicalLeft = mi.rcMonitor.Left + (monitorWidth - winWidth) / 2;
                    int physicalTop = mi.rcMonitor.Top + (int)Math.Round(topMargin * dpi.DpiScaleY);

                    window.Left = physicalLeft / dpi.DpiScaleX;
                    window.Top = physicalTop / dpi.DpiScaleY;

                    SetWindowPos(hwnd, HWND_TOPMOST, physicalLeft, physicalTop, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WindowHelper] CenterTop MultiMonitor Error: {ex.Message}");
            }

            // Fallback for primary screen
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            window.Left = Math.Max(0, (screenWidth - targetWidth) / 2);
            window.Top = topMargin;
        }

        /// <summary>
        /// Triggers a system Volume Up step.
        /// </summary>
        public static void VolumeUp()
        {
            keybd_event(VK_VOLUME_UP, 0, 0, 0);
            keybd_event(VK_VOLUME_UP, 0, KEYEVENTF_KEYUP, 0);
        }

        /// <summary>
        /// Triggers a system Volume Down step.
        /// </summary>
        public static void VolumeDown()
        {
            keybd_event(VK_VOLUME_DOWN, 0, 0, 0);
            keybd_event(VK_VOLUME_DOWN, 0, KEYEVENTF_KEYUP, 0);
        }
    }
}
