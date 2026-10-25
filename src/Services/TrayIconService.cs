using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DynamicIsland.Services
{
    public class TrayIconService : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private bool _disposed;

        public event EventHandler? OpenSettingsRequested;
        public event EventHandler? ShowIslandRequested;
        public event EventHandler? ResetPositionRequested;
        public event EventHandler? ExitRequested;

        public TrayIconService()
        {
            _notifyIcon = new NotifyIcon
            {
                Text = "Dynamic Island for Windows",
                Visible = true,
                Icon = CreatePillIcon()
            };

            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add("⚙️ Settings / Control Panel", null, (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty));
            contextMenu.Items.Add("👁️ Show Dynamic Island", null, (_, _) => ShowIslandRequested?.Invoke(this, EventArgs.Empty));
            contextMenu.Items.Add("🎯 Reset to Top-Center", null, (_, _) => ResetPositionRequested?.Invoke(this, EventArgs.Empty));
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("❌ Exit Dynamic Island", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

            _notifyIcon.ContextMenuStrip = contextMenu;
            _notifyIcon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
        }

        private static Icon CreatePillIcon()
        {
            try
            {
                // Generate a crisp, modern pill icon programmatically
                using var bmp = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(System.Drawing.Color.Transparent);

                    // Dark background capsule
                    using var darkBrush = new SolidBrush(System.Drawing.Color.FromArgb(240, 15, 15, 20));
                    using var greenBrush = new SolidBrush(System.Drawing.Color.FromArgb(255, 29, 185, 84));
                    using var borderPen = new Pen(System.Drawing.Color.FromArgb(120, 255, 255, 255), 1.5f);

                    var pillRect = new System.Drawing.Rectangle(2, 8, 28, 16);
                    using var path = CreateRoundedRectanglePath(pillRect, 8);
                    g.FillPath(darkBrush, path);
                    g.DrawPath(borderPen, path);

                    // Green accent dot
                    g.FillEllipse(greenBrush, 7, 13, 6, 6);

                    // Little sound indicator bar
                    using var barBrush = new SolidBrush(System.Drawing.Color.FromArgb(200, 255, 255, 255));
                    g.FillRectangle(barBrush, 17, 13, 2, 6);
                    g.FillRectangle(barBrush, 21, 11, 2, 10);
                    g.FillRectangle(barBrush, 25, 14, 2, 4);
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        private static GraphicsPath CreateRoundedRectanglePath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int diameter = radius * 2;
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
        {
            _notifyIcon.ShowBalloonTip(2500, title, message, icon);
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
        }
    }
}
