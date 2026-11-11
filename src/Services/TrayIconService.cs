using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DynamicIsland.Services
{
    public class TrayIconService : IDisposable
    {
        private const int WM_USER = 0x0400;
        private const int WM_TRAYICON = WM_USER + 102;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONUP = 0x0205;

        private const uint NIM_ADD = 0x00000000;
        private const uint NIM_MODIFY = 0x00000001;
        private const uint NIM_DELETE = 0x00000002;
        private const uint NIF_MESSAGE = 0x00000001;
        private const uint NIF_ICON = 0x00000002;
        private const uint NIF_TIP = 0x00000004;
        private const uint NIF_INFO = 0x00000010;
        private const uint NIIF_INFO = 0x00000001;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreateIconIndirect(ref ICONINFO iconInfo);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint cPlanes, uint cBitsPerPel, IntPtr lpvBits);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private readonly HwndSource _hwndSource;
        private readonly IntPtr _hIcon;
        private bool _isIconAdded;
        private bool _disposed;
        private ContextMenu? _contextMenu;
        private MenuItem? _lockPositionMenuItem;
        private MenuItem? _lockExpandMenuItem;

        public event EventHandler? OpenSettingsRequested;
        public event EventHandler? ShowIslandRequested;
        public event EventHandler? ResetPositionRequested;
        public event EventHandler? ToggleLockPositionRequested;
        public event EventHandler? ToggleLockExpandRequested;
        public event EventHandler? ExitRequested;

        public TrayIconService()
        {
            var parameters = new HwndSourceParameters("DynamicIslandTrayListener")
            {
                WindowStyle = 0,
                Width = 0,
                Height = 0,
                ParentWindow = new IntPtr(-3) // HWND_MESSAGE: message-only window
            };

            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(HwndMessageHook);

            _hIcon = CreatePillHIcon();
            AddTrayIcon();
            BuildContextMenu();
        }

        private void AddTrayIcon()
        {
            var nid = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwndSource.Handle,
                uID = 1001,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
                uCallbackMessage = WM_TRAYICON,
                hIcon = _hIcon,
                szTip = "Dynamic Island for Windows"
            };

            _isIconAdded = Shell_NotifyIcon(NIM_ADD, ref nid);
        }

        private void BuildContextMenu()
        {
            var darkBg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(28, 28, 34));
            var borderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255));
            var textBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(240, 240, 245));

            _contextMenu = new ContextMenu
            {
                Background = darkBg,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                HasDropShadow = true
            };

            if (Application.Current?.TryFindResource(typeof(ContextMenu)) is Style menuStyle)
            {
                _contextMenu.Style = menuStyle;
            }

            var menuItemStyle = Application.Current?.TryFindResource(typeof(MenuItem)) as Style;
            var separatorStyle = Application.Current?.TryFindResource(typeof(Separator)) as Style;

            MenuItem CreateItem(string title, Action action)
            {
                var item = new MenuItem
                {
                    Header = title,
                    Foreground = textBrush,
                    Background = Brushes.Transparent,
                    FontSize = 12.5,
                    Padding = new Thickness(10, 6, 14, 6),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                if (menuItemStyle != null)
                {
                    item.Style = menuItemStyle;
                }
                item.Click += (_, _) => action();
                return item;
            }

            _contextMenu.Items.Add(CreateItem("⚙️  Settings / Control Panel", () => OpenSettingsRequested?.Invoke(this, EventArgs.Empty)));
            _contextMenu.Items.Add(CreateItem("👁️  Show Dynamic Island", () => ShowIslandRequested?.Invoke(this, EventArgs.Empty)));
            _contextMenu.Items.Add(CreateItem("🎯  Reset to Top-Center", () => ResetPositionRequested?.Invoke(this, EventArgs.Empty)));
            _lockPositionMenuItem = CreateItem("🔓  Lock Position", () => ToggleLockPositionRequested?.Invoke(this, EventArgs.Empty));
            _contextMenu.Items.Add(_lockPositionMenuItem);
            _lockExpandMenuItem = CreateItem("📌  Lock Expanded View", () => ToggleLockExpandRequested?.Invoke(this, EventArgs.Empty));
            _contextMenu.Items.Add(_lockExpandMenuItem);

            var separator = new Separator { Margin = new Thickness(4, 3, 4, 3) };
            if (separatorStyle != null)
            {
                separator.Style = separatorStyle;
            }
            _contextMenu.Items.Add(separator);

            _contextMenu.Items.Add(CreateItem("❌  Exit Dynamic Island", () => ExitRequested?.Invoke(this, EventArgs.Empty)));
        }

        public void UpdateLockPositionState(bool isLocked)
        {
            if (_lockPositionMenuItem != null)
            {
                _lockPositionMenuItem.Header = isLocked ? "🔒  Unlock Position" : "🔓  Lock Position";
            }
        }

        public void UpdateLockExpandState(bool isLocked)
        {
            if (_lockExpandMenuItem != null)
            {
                _lockExpandMenuItem.Header = isLocked ? "📍  Unlock Expanded View" : "📌  Lock Expanded View";
            }
        }

        private IntPtr HwndMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_TRAYICON)
            {
                int eventType = (int)lParam & 0xFFFF;
                if (eventType == WM_RBUTTONUP)
                {
                    ShowContextMenu();
                    handled = true;
                }
                else if (eventType == WM_LBUTTONDBLCLK)
                {
                    OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
                    handled = true;
                }
            }

            return IntPtr.Zero;
        }

        private void ShowContextMenu()
        {
            if (_contextMenu == null) return;

            SetForegroundWindow(_hwndSource.Handle);
            _contextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _contextMenu.IsOpen = true;
        }

        public void ShowNotification(string title, string message)
        {
            if (!_isIconAdded || _disposed) return;

            var nid = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _hwndSource.Handle,
                uID = 1001,
                uFlags = NIF_INFO,
                szInfoTitle = title ?? string.Empty,
                szInfo = message ?? string.Empty,
                dwInfoFlags = NIIF_INFO
            };

            Shell_NotifyIcon(NIM_MODIFY, ref nid);
        }

        private static IntPtr CreatePillHIcon()
        {
            const int width = 32;
            const int height = 32;
            uint[] colorBits = new uint[width * height];
            byte[] maskBits = new byte[width * height / 8];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (y >= 8 && y <= 23 && x >= 2 && x <= 29)
                    {
                        bool isCorner = (x <= 5 && y <= 11) || (x >= 26 && y <= 11) || (x <= 5 && y >= 20) || (x >= 26 && y >= 20);
                        if (!isCorner)
                        {
                            if (x >= 6 && x <= 9 && y >= 14 && y <= 17)
                            {
                                colorBits[y * width + x] = 0xFF1DB954; // Spotify green dot
                            }
                            else if ((x >= 17 && x <= 18 && y >= 13 && y <= 18) ||
                                     (x >= 21 && x <= 22 && y >= 11 && y <= 20) ||
                                     (x >= 25 && x <= 26 && y >= 14 && y <= 17))
                            {
                                colorBits[y * width + x] = 0xFFFFFFFF; // White sound bars
                            }
                            else
                            {
                                colorBits[y * width + x] = 0xFF0F0F14; // Pill capsule
                            }
                            continue;
                        }
                    }

                    int bitIndex = y * width + x;
                    maskBits[bitIndex / 8] |= (byte)(1 << (7 - (bitIndex % 8)));
                }
            }

            GCHandle colorHandle = GCHandle.Alloc(colorBits, GCHandleType.Pinned);
            GCHandle maskHandle = GCHandle.Alloc(maskBits, GCHandleType.Pinned);
            try
            {
                IntPtr hbmColor = CreateBitmap(width, height, 1, 32, colorHandle.AddrOfPinnedObject());
                IntPtr hbmMask = CreateBitmap(width, height, 1, 1, maskHandle.AddrOfPinnedObject());

                var iconInfo = new ICONINFO
                {
                    fIcon = true,
                    hbmColor = hbmColor,
                    hbmMask = hbmMask
                };

                IntPtr hIcon = CreateIconIndirect(ref iconInfo);

                DeleteObject(hbmColor);
                DeleteObject(hbmMask);

                return hIcon;
            }
            finally
            {
                colorHandle.Free();
                maskHandle.Free();
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;

                if (_isIconAdded)
                {
                    var nid = new NOTIFYICONDATA
                    {
                        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                        hWnd = _hwndSource.Handle,
                        uID = 1001
                    };
                    Shell_NotifyIcon(NIM_DELETE, ref nid);
                    _isIconAdded = false;
                }

                if (_hIcon != IntPtr.Zero)
                {
                    DestroyIcon(_hIcon);
                }

                _hwndSource.Dispose();
            }
        }
    }
}
