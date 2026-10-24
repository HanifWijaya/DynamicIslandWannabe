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

        /// <summary>
        /// Checks if the current foreground application is running in exclusive full screen mode.
        /// </summary>
        public static bool IsForegroundWindowFullscreen(Window appWindow)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;

            IntPtr ourHwnd = new WindowInteropHelper(appWindow).Handle;
            if (foreground == ourHwnd) return false;

            IntPtr shell = GetShellWindow();
            IntPtr desktop = GetDesktopWindow();
            if (foreground == shell || foreground == desktop) return false;

            var className = new StringBuilder(256);
            GetClassName(foreground, className, className.Capacity);
            string cls = className.ToString();
            if (cls == "Progman" || cls == "WorkerW") return false;

            if (GetWindowRect(foreground, out RECT rect))
            {
                int screenWidth = (int)SystemParameters.PrimaryScreenWidth;
                int screenHeight = (int)SystemParameters.PrimaryScreenHeight;

                return rect.Left <= 0 &&
                       rect.Top <= 0 &&
                       rect.Right >= screenWidth &&
                       rect.Bottom >= screenHeight;
            }

            return false;
        }
    }
}
