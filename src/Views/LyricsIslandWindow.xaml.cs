using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland.Views
{
    public partial class LyricsIslandWindow : Window
    {
        private readonly MainWindow _mainWindow;
        private readonly IslandViewModel _viewModel;
        private readonly ISettingsService _settingsService;
        private readonly DispatcherTimer _backdropTimer;

        private bool _isCustomPositioned;
        private bool _isCapturingBackdrop;
        private bool _isClosing;
        private WriteableBitmap? _backdropWriteableBitmap;
        private Border? _previousActiveBorder;

        private Geometry? _cachedOuterClipGeom;
        private Geometry? _cachedInnerClipGeom;
        private double _lastClipWidth = -1;
        private double _lastClipHeight = -1;
        private double _lastClipRadius = -1;

        public bool IsCustomPositioned => _isCustomPositioned;

        public LyricsIslandWindow(MainWindow mainWindow, IslandViewModel viewModel, ISettingsService settingsService)
        {
            InitializeComponent();
            _mainWindow = mainWindow;
            _viewModel = viewModel;
            _settingsService = settingsService;

            DataContext = _viewModel;

            _backdropTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(1000)
            };
            _backdropTimer.Tick += (_, _) => UpdateBackdrop();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            ThemeService.ThemeChanged += ThemeService_ThemeChanged;

            UpdateIslandClip();
            ApplyThemeEffects();
            if (!_isCustomPositioned)
            {
                UpdateDockedPosition();
            }
            ScrollToActiveLyric();
        }

        private void LyricsBorder_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateIslandClip();
        }

        public void UpdateIslandClip()
        {
            double width = LyricsBorder.ActualWidth > 0 ? LyricsBorder.ActualWidth : LyricsBorder.Width;
            double height = LyricsBorder.ActualHeight > 0 ? LyricsBorder.ActualHeight : LyricsBorder.Height;
            double radius = LyricsBorder.CornerRadius.TopLeft > 0 ? LyricsBorder.CornerRadius.TopLeft : 28.0;

            if (width > 0 && height > 0 && radius > 0)
            {
                if (Math.Abs(_lastClipWidth - width) < 0.001 &&
                    Math.Abs(_lastClipHeight - height) < 0.001 &&
                    Math.Abs(_lastClipRadius - radius) < 0.001 &&
                    _cachedOuterClipGeom != null &&
                    _cachedInnerClipGeom != null)
                {
                    LyricsBorder.Clip = _cachedOuterClipGeom;
                    if (BackdropMaskBorder != null)
                    {
                        BackdropMaskBorder.Clip = _cachedInnerClipGeom;
                    }
                    return;
                }

                _lastClipWidth = width;
                _lastClipHeight = height;
                _lastClipRadius = radius;

                var outerGeom = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
                outerGeom.Freeze();
                _cachedOuterClipGeom = outerGeom;
                LyricsBorder.Clip = outerGeom;

                if (BackdropMaskBorder != null)
                {
                    double innerW = Math.Max(0, width - 2);
                    double innerH = Math.Max(0, height - 2);
                    double innerR = Math.Max(0, radius - 1);
                    var innerGeom = new RectangleGeometry(new Rect(0, 0, innerW, innerH), innerR, innerR);
                    innerGeom.Freeze();
                    _cachedInnerClipGeom = innerGeom;
                    BackdropMaskBorder.Clip = innerGeom;
                }
            }
        }

        private void Window_Closed(object? sender, EventArgs e)
        {
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ThemeService.ThemeChanged -= ThemeService_ThemeChanged;
            _backdropTimer.Stop();
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IslandViewModel.ActiveLyricIndex))
            {
                Dispatcher.InvokeAsync(ScrollToActiveLyric);
            }
            else if (e.PropertyName == nameof(IslandViewModel.CurrentLyrics) ||
                     e.PropertyName == nameof(IslandViewModel.CurrentTrack))
            {
                Dispatcher.InvokeAsync(ResetLyricsScroll);
            }
            else if (e.PropertyName == nameof(IslandViewModel.IsLyricsModeActive))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (!_viewModel.IsLyricsModeActive)
                    {
                        HideLyricsWindow();
                    }
                });
            }
        }

        private void ThemeService_ThemeChanged(object? sender, ThemePreset e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                UpdateIslandClip();
                ApplyThemeEffects();
            });
        }

        public void ApplyThemeEffects()
        {
            var frostVis = TryFindResource("IslandGlassFrostVisibility");
            bool isFrost = frostVis is Visibility vis && vis == Visibility.Visible;

            if (isFrost && !(_settingsService.Settings.IsLowMemoryMode))
            {
                DesktopBackdropImage.Effect ??= new System.Windows.Media.Effects.BlurEffect
                {
                    Radius = 15,
                    KernelType = System.Windows.Media.Effects.KernelType.Gaussian
                };
                UpdateIslandClip();
                if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                UpdateBackdrop();
            }
            else
            {
                _backdropTimer.Stop();
                _backdropWriteableBitmap = null;
                DesktopBackdropImage.Source = null;
                DesktopBackdropImage.Effect = null;
            }
        }

        public void ShowLyricsWindow()
        {
            _isClosing = false;

            WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ContentRoot.BeginAnimation(UIElement.OpacityProperty, null);

            if (!IsVisible)
            {
                if (!_isCustomPositioned)
                {
                    UpdateDockedPosition();
                }

                ContentRoot.Opacity = 0.0;
                WindowScale.ScaleX = 0.88;
                WindowScale.ScaleY = 0.88;

                Show();
                UpdateIslandClip();
                ApplyThemeEffects();
                Dispatcher.InvokeAsync(() =>
                {
                    UpdateIslandClip();
                    UpdateBackdrop();
                }, DispatcherPriority.Loaded);
                ScrollToActiveLyric();

                bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
                if (isLowMem)
                {
                    ContentRoot.Opacity = 1.0;
                    WindowScale.ScaleX = 1.0;
                    WindowScale.ScaleY = 1.0;
                }
                else
                {
                    var springEase = new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut };
                    var scaleAnim = new DoubleAnimation(0.88, 1.0, TimeSpan.FromMilliseconds(380))
                    {
                        EasingFunction = springEase
                    };
                    var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(260))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };

                    WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                    WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
                    ContentRoot.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
                }
            }
            else
            {
                UpdateIslandClip();
                ContentRoot.Opacity = 1.0;
                WindowScale.ScaleX = 1.0;
                WindowScale.ScaleY = 1.0;
            }
        }

        public void HideLyricsWindow()
        {
            if (!IsVisible || _isClosing) return;

            bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            if (isLowMem)
            {
                _backdropTimer.Stop();
                Hide();
                return;
            }

            _isClosing = true;
            _backdropTimer.Stop();

            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var scaleAnim = new DoubleAnimation(WindowScale.ScaleX, 0.90, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = easeIn
            };
            var fadeAnim = new DoubleAnimation(ContentRoot.Opacity, 0.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = easeIn
            };

            fadeAnim.Completed += (_, _) =>
            {
                if (_isClosing)
                {
                    Hide();
                    _isClosing = false;
                    ContentRoot.Opacity = 0.0;
                    WindowScale.ScaleX = 0.88;
                    WindowScale.ScaleY = 0.88;
                }
            };

            WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            ContentRoot.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        public void DockToIsland()
        {
            _isCustomPositioned = false;
            UpdateDockedPosition();
        }

        public void UpdateDockedPosition()
        {
            if (_isCustomPositioned || _mainWindow == null || !_mainWindow.IsVisible) return;

            try
            {
                Point screenPos = _mainWindow.IslandBorder.PointToScreen(new Point(0, 0));
                DpiScale dpi = VisualTreeHelper.GetDpi(this);

                // Dock 12px to the right of IslandBorder (adjusting for 10px outer window margin)
                double targetLeft = ((screenPos.X + _mainWindow.IslandBorder.ActualWidth + 12) / dpi.DpiScaleX) - 10;
                double targetTop = (screenPos.Y / dpi.DpiScaleY) - 10;

                Left = targetLeft;
                Top = targetTop;

                UpdateIslandClip();
                UpdateBackdrop();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LyricsWindow] UpdateDockedPosition error: {ex.Message}");
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                _isCustomPositioned = true;
                DragMove();
                UpdateBackdrop();
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                DockToIsland();
                e.Handled = true;
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                _isCustomPositioned = true;
                DragMove();
                UpdateBackdrop();
            }
        }

        private void DockButton_Click(object sender, RoutedEventArgs e)
        {
            DockToIsland();
        }

        private async void LyricLine_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement elem && elem.DataContext is LyricLine line)
            {
                await _viewModel.SeekToTimestampAsync(line.Timestamp);
            }
        }

        private void ResetLyricsScroll()
        {
            if (LyricsScrollViewer == null) return;

            LyricsScrollViewer.BeginAnimation(MainWindow.AnimatedVerticalOffsetProperty, null);
            MainWindow.SetAnimatedVerticalOffset(LyricsScrollViewer, 0);
            LyricsScrollViewer.ScrollToVerticalOffset(0);

            if (_previousActiveBorder != null)
            {
                ResetLineAnimation(_previousActiveBorder);
                _previousActiveBorder = null;
            }
        }

        private static void ResetLineAnimation(Border border)
        {
            if (border.RenderTransform is ScaleTransform scale)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = 1.0;
                scale.ScaleY = 1.0;
            }
            if (border.Child is TextBlock text)
            {
                text.BeginAnimation(UIElement.OpacityProperty, null);
                text.Opacity = 0.38;
            }
        }

        private void ScrollToActiveLyric()
        {
            if (LyricsItemsControl == null || LyricsScrollViewer == null) return;

            int activeIdx = _viewModel.ActiveLyricIndex;
            if (activeIdx < 0)
            {
                if (_previousActiveBorder != null)
                {
                    ResetLineAnimation(_previousActiveBorder);
                    _previousActiveBorder = null;
                }
                return;
            }

            if (activeIdx >= LyricsItemsControl.Items.Count) return;

            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    double itemTop = 0;
                    double itemHeight = 32;

                    var container = LyricsItemsControl.ItemContainerGenerator.ContainerFromIndex(activeIdx) as FrameworkElement;
                    if (container != null && container.IsLoaded)
                    {
                        var transform = container.TransformToAncestor(LyricsItemsControl);
                        var point = transform.Transform(new Point(0, 0));
                        itemTop = point.Y;
                        itemHeight = container.ActualHeight > 0 ? container.ActualHeight : 32;

                        AnimateActiveLyricTransition(container);
                    }
                    else
                    {
                        itemTop = activeIdx * 34.0;
                    }

                    double viewportHeight = LyricsScrollViewer.ViewportHeight > 0 ? LyricsScrollViewer.ViewportHeight : LyricsScrollViewer.ActualHeight;
                    double targetOffset = Math.Max(0, itemTop - (viewportHeight / 2.0) + (itemHeight / 2.0));

                    double currentOffset = LyricsScrollViewer.VerticalOffset;
                    if (Math.Abs(currentOffset - targetOffset) > 1.0)
                    {
                        LyricsScrollViewer.BeginAnimation(MainWindow.AnimatedVerticalOffsetProperty, null);
                        MainWindow.SetAnimatedVerticalOffset(LyricsScrollViewer, targetOffset);

                        bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
                        if (isLowMem)
                        {
                            LyricsScrollViewer.ScrollToVerticalOffset(targetOffset);
                        }
                        else
                        {
                            var scrollAnim = new DoubleAnimation
                            {
                                From = currentOffset,
                                To = targetOffset,
                                Duration = TimeSpan.FromMilliseconds(420),
                                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                            };
                            LyricsScrollViewer.BeginAnimation(MainWindow.AnimatedVerticalOffsetProperty, scrollAnim);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[LyricsWindow] Scroll error: {ex.Message}");
                }
            }, DispatcherPriority.Background);
        }

        private void AnimateActiveLyricTransition(FrameworkElement container)
        {
            Border? currentBorder = container as Border;
            if (currentBorder == null && VisualTreeHelper.GetChildrenCount(container) > 0)
            {
                currentBorder = VisualTreeHelper.GetChild(container, 0) as Border;
            }

            if (currentBorder == null) return;

            bool isLowMemory = _settingsService?.Settings?.IsLowMemoryMode ?? false;

            if (isLowMemory)
            {
                if (_previousActiveBorder != null && _previousActiveBorder != currentBorder)
                {
                    ResetLineAnimation(_previousActiveBorder);
                }
                _previousActiveBorder = currentBorder;
                return;
            }

            if (_previousActiveBorder != null && _previousActiveBorder != currentBorder)
            {
                var prevBorder = _previousActiveBorder;
                if (prevBorder.RenderTransform is ScaleTransform prevScale)
                {
                    var scaleDownAnim = new DoubleAnimation(prevScale.ScaleX, 1.0, TimeSpan.FromMilliseconds(240))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    prevScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleDownAnim);
                    prevScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleDownAnim);
                }
                if (prevBorder.Child is TextBlock prevText)
                {
                    var fadeOutAnim = new DoubleAnimation(prevText.Opacity, 0.38, TimeSpan.FromMilliseconds(240))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    prevText.BeginAnimation(UIElement.OpacityProperty, fadeOutAnim);
                }
            }

            if (currentBorder.RenderTransform is ScaleTransform currScale)
            {
                var springEase = new BackEase { Amplitude = 0.15, EasingMode = EasingMode.EaseOut };
                var scaleUpAnim = new DoubleAnimation(currScale.ScaleX, 1.05, TimeSpan.FromMilliseconds(320))
                {
                    EasingFunction = springEase
                };
                currScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleUpAnim);
                currScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleUpAnim);
            }
            if (currentBorder.Child is TextBlock currText)
            {
                var fadeInAnim = new DoubleAnimation(currText.Opacity, 1.0, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                currText.BeginAnimation(UIElement.OpacityProperty, fadeInAnim);
            }

            _previousActiveBorder = currentBorder;
        }

        private static bool IsInteractiveElement(DependencyObject? element)
        {
            while (element != null)
            {
                if (element is Button || element is System.Windows.Controls.Primitives.ScrollBar || element is Slider || element is TextBox)
                {
                    return true;
                }
                if (element is Border border && border.Name == "LineBorder")
                {
                    return true;
                }
                element = VisualTreeHelper.GetParent(element);
            }
            return false;
        }

        #region Frosted Glass Desktop Backdrop Capture
        public void UpdateBackdrop()
        {
            if (_isCapturingBackdrop) return;

            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                if (_backdropWriteableBitmap != null || DesktopBackdropImage.Source != null)
                {
                    _backdropWriteableBitmap = null;
                    DesktopBackdropImage.Source = null;
                }
                return;
            }

            var frostVis = TryFindResource("IslandGlassFrostVisibility");
            if (frostVis is not Visibility vis || vis != Visibility.Visible)
            {
                if (_backdropWriteableBitmap != null || DesktopBackdropImage.Source != null)
                {
                    _backdropWriteableBitmap = null;
                    DesktopBackdropImage.Source = null;
                }
                return;
            }

            if (!IsLoaded)
                return;

            double borderW = LyricsBorder.ActualWidth > 0 ? LyricsBorder.ActualWidth : (LyricsBorder.Width > 0 ? LyricsBorder.Width : 380);
            double borderH = LyricsBorder.ActualHeight > 0 ? LyricsBorder.ActualHeight : (LyricsBorder.Height > 0 ? LyricsBorder.Height : 215);

            if (borderW <= 0 || borderH <= 0)
                return;

            _isCapturingBackdrop = true;

            try
            {
                Point screenPos = LyricsBorder.PointToScreen(new Point(0, 0));
                int x = Math.Max(0, (int)screenPos.X);
                int y = Math.Max(0, (int)screenPos.Y);
                int srcW = Math.Max(1, (int)borderW);
                int srcH = Math.Max(1, (int)borderH);

                const int scale = 2;
                int targetW = Math.Max(1, srcW / scale);
                int targetH = Math.Max(1, srcH / scale);

                IntPtr hdcSrc = GetDC(IntPtr.Zero);
                if (hdcSrc == IntPtr.Zero) return;

                IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, targetW, targetH);
                IntPtr hOld = SelectObject(hdcDest, hBitmap);

                SetStretchBltMode(hdcDest, 3);
                StretchBlt(hdcDest, 0, 0, targetW, targetH, hdcSrc, x, y, srcW, srcH, 0x00CC0020);

                if (_backdropWriteableBitmap == null ||
                    _backdropWriteableBitmap.PixelWidth != targetW ||
                    _backdropWriteableBitmap.PixelHeight != targetH)
                {
                    _backdropWriteableBitmap = new WriteableBitmap(targetW, targetH, 96, 96, PixelFormats.Bgr32, null);
                    DesktopBackdropImage.Source = _backdropWriteableBitmap;
                }

                BITMAPINFO bmi = default;
                bmi.bmiHeader.biSize = Marshal.SizeOf<BITMAPINFOHEADER>();
                bmi.bmiHeader.biWidth = targetW;
                bmi.bmiHeader.biHeight = -targetH;
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0;

                _backdropWriteableBitmap.Lock();
                try
                {
                    GetDIBits(hdcDest, hBitmap, 0, (uint)targetH, _backdropWriteableBitmap.BackBuffer, ref bmi, 0);
                    _backdropWriteableBitmap.AddDirtyRect(new Int32Rect(0, 0, targetW, targetH));
                }
                finally
                {
                    _backdropWriteableBitmap.Unlock();
                }

                SelectObject(hdcDest, hOld);
                DeleteObject(hBitmap);
                DeleteDC(hdcDest);
                ReleaseDC(IntPtr.Zero, hdcSrc);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LyricsWindow] Backdrop capture error: {ex.Message}");
            }
            finally
            {
                _isCapturingBackdrop = false;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(
            IntPtr hdcDest, int nXDest, int nYDest, int nWidthDest, int nHeightDest,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int nWidthSrc, int nHeightSrc,
            int dwRop);

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr hdc, int iStretchMode);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, IntPtr lpvBits, ref BITMAPINFO lpbi, uint uUsage);

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public int bmiColors;
        }
        #endregion
    }
}
