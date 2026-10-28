using System;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Helpers;

namespace DynamicIsland.Views
{
    /// <summary>
    /// Aesthetic Desktop Canvas Frame Window.
    /// Provides the Hyprland "Outer Gaps" (matte space around edges) and "Canvas Border" (rounded white stroke).
    /// Click-through via WS_EX_TRANSPARENT so it never interferes with desktop interactions.
    /// </summary>
    public partial class DesktopFrameWindow : Window
    {
        public DesktopFrameWindow()
        {
            InitializeComponent();
            SizeChanged += (_, _) => UpdateGeometry(ActualWidth, ActualHeight);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            WindowHelper.SetToolWindow(this);
            WindowHelper.SetClickThrough(this);
            WindowHelper.CoverFullMonitor(this);
            WindowHelper.MakeTopmost(this);

            UpdateGeometry(ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
        }

        private void DesktopFrameWindow_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.CoverFullMonitor(this);
            WindowHelper.MakeTopmost(this);
            UpdateGeometry(ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
        }

        private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                WindowHelper.CoverFullMonitor(this);
                WindowHelper.MakeTopmost(this);
                UpdateGeometry(ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
            });
        }

        private void UpdateGeometry(double w, double h)
        {
            if (w <= 0 || h <= 0)
            {
                w = SystemParameters.PrimaryScreenWidth;
                h = SystemParameters.PrimaryScreenHeight;
            }

            const double gap = 20.0;    // 20px true Hyprland outer gap (Gambar 2)
            const double radius = 28.0; // 28px rounded canvas corners

            double canvasWidth = Math.Max(50, w - (gap * 2));
            double canvasHeight = Math.Max(50, h - (gap * 2));

            // Construct fresh CombinedGeometry on every update to guarantee immediate GPU rasterization
            var screenBounds = new RectangleGeometry(new Rect(0, 0, w, h));
            var innerCanvas = new RectangleGeometry(new Rect(gap, gap, canvasWidth, canvasHeight), radius, radius);

            var combined = new CombinedGeometry(GeometryCombineMode.Exclude, screenBounds, innerCanvas);
            combined.Freeze(); // Freezing optimizes rendering and prevents WPF re-evaluation overhead

            OuterGapsPath.Data = combined;

            CanvasStrokeBorder.Margin = new Thickness(gap);
            CanvasStrokeBorder.CornerRadius = new CornerRadius(radius);
        }

        protected override void OnClosed(EventArgs e)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
            base.OnClosed(e);
        }
    }
}
