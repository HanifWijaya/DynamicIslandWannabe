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
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_LAYERED = 0x00080000;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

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
        /// Makes the window click-through so mouse events pass straight through to windows beneath.
        /// Perfect for desktop aesthetic overlays and outer gap borders.
        /// </summary>
        public static void SetClickThrough(Window window)
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.EnsureHandle();

            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED);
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
        /// Docks the window vertically along the left edge of the monitor working area,
        /// supporting per-monitor DPI scaling with physical pixel precision and outer gaps.
        /// </summary>
        public static void DockToLeft(Window window, double targetWidth, double leftMargin = 12, double verticalMargin = 12)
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
                    double dpiX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    double dpiY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                    int physicalLeft = mi.rcWork.Left + (int)Math.Round(leftMargin * dpiX);
                    int physicalTop = mi.rcWork.Top + (int)Math.Round(verticalMargin * dpiY);
                    int physicalWidth = (int)Math.Round(targetWidth * dpiX);
                    int physicalHeight = (mi.rcWork.Bottom - mi.rcWork.Top) - (int)Math.Round(verticalMargin * 2 * dpiY);

                    window.Left = physicalLeft / dpiX;
                    window.Top = physicalTop / dpiY;
                    window.Width = targetWidth;
                    window.Height = Math.Max(200, physicalHeight / dpiY);

                    SetWindowPos(hwnd, HWND_TOPMOST, physicalLeft, physicalTop, physicalWidth, physicalHeight, SWP_NOACTIVATE);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WindowHelper] DockToLeft Error: {ex.Message}");
            }

            // Fallback
            window.Left = leftMargin;
            window.Top = verticalMargin;
            window.Width = targetWidth;
            window.Height = Math.Max(200, SystemParameters.WorkArea.Height - (verticalMargin * 2));
        }

        /// <summary>
        /// Positions and sizes a window to cover the full monitor with HWND_TOPMOST and SWP_NOACTIVATE.
        /// Ideal for click-through desktop outer gap frames.
        /// </summary>
        public static void CoverFullMonitor(Window window)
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
                    double dpiX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                    double dpiY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                    int pLeft = mi.rcMonitor.Left;
                    int pTop = mi.rcMonitor.Top;
                    int pWidth = mi.rcMonitor.Right - mi.rcMonitor.Left;
                    int pHeight = mi.rcMonitor.Bottom - mi.rcMonitor.Top;

                    window.Left = pLeft / dpiX;
                    window.Top = pTop / dpiY;
                    window.Width = pWidth / dpiX;
                    window.Height = pHeight / dpiY;

                    SetWindowPos(hwnd, HWND_TOPMOST, pLeft, pTop, pWidth, pHeight, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[WindowHelper] CoverFullMonitor Error: {ex.Message}");
            }

            window.Left = 0;
            window.Top = 0;
            window.Width = SystemParameters.PrimaryScreenWidth;
            window.Height = SystemParameters.PrimaryScreenHeight;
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
