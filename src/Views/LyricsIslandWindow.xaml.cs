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

        private bool _isCustomPositioned;
        private bool _isCapturingBackdrop;
        private bool _isClosing;
        private WriteableBitmap? _backdropWriteableBitmap;
        private Border? _previousActiveBorder;

        private bool _isResizing;
        private Point _resizeStartPoint;
        private double _resizeStartWidth;
        private double _resizeStartHeight;

        private Geometry? _cachedInnerClipGeom;
        private double _lastClipWidth = -1;
        private double _lastClipHeight = -1;
        private double _lastClipRadius = -1;

        public bool IsCustomPositioned => _isCustomPositioned;

        public LyricsIslandWindow(MainWindow mainWindow, IslandViewModel viewModel, ISettingsService settingsService)
        {
            Resources["LyricNormalFontSize"] = 13.5;
            Resources["LyricActiveFontSize"] = 15.5;
            Resources["LyricStatusFontSize"] = 12.0;
            Resources["LyricLinePadding"] = new Thickness(8, 5, 8, 5);

            InitializeComponent();
            _mainWindow = mainWindow;
            _viewModel = viewModel;
            _settingsService = settingsService;

            DataContext = _viewModel;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            ThemeService.ThemeChanged += ThemeService_ThemeChanged;

            LoadSavedDimensions();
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
                    _cachedInnerClipGeom != null)
                {
                    if (BackdropMaskBorder != null)
                    {
                        BackdropMaskBorder.Clip = _cachedInnerClipGeom;
                    }
                    return;
                }

                _lastClipWidth = width;
                _lastClipHeight = height;
                _lastClipRadius = radius;

                // IMPORTANT: Do NOT clip LyricsBorder itself!
                // Clipping a visual root container in WPF forces an off-screen alpha mask layer,
                // which completely disables subpixel ClearType rendering and causes blurry/pixelated text.
                // Border natively clips its background to CornerRadius, and BackdropMaskBorder clips the blurred image.
                LyricsBorder.Clip = null;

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
            _backdropWriteableBitmap = null;
            DesktopBackdropImage.Source = null;
            DesktopBackdropImage.Effect = null;
            if (LyricsItemsControl != null)
            {
                LyricsItemsControl.ItemsSource = null;
            }
            _previousActiveBorder = null;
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
                UpdateBackdrop();
            }
            else
            {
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

                    scaleAnim.Completed += (_, _) =>
                    {
                        WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        WindowScale.ScaleX = 1.0;
                        WindowScale.ScaleY = 1.0;
                    };
                    fadeAnim.Completed += (_, _) =>
                    {
                        ContentRoot.BeginAnimation(UIElement.OpacityProperty, null);
                        ContentRoot.Opacity = 1.0;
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
                _mainWindow.CloseAndReleaseLyricsWindow();
                return;
            }

            _isClosing = true;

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
                _isClosing = false;
                _mainWindow.CloseAndReleaseLyricsWindow();
            };

            WindowScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            WindowScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            ContentRoot.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        public void SetCustomPosition(double left, double top)
        {
            _isCustomPositioned = true;
            Left = left;
            Top = top;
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

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            _mainWindow.PauseCollapseTimer();
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            _mainWindow.StartCollapseTimerWithDelay(TimeSpan.FromSeconds(3));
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
                _mainWindow.PauseCollapseTimer();
                DragMove();
                UpdateBackdrop();
                _mainWindow.StartCollapseTimerWithDelay(TimeSpan.FromSeconds(3));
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
                _mainWindow.PauseCollapseTimer();
                DragMove();
                UpdateBackdrop();
                _mainWindow.StartCollapseTimerWithDelay(TimeSpan.FromSeconds(3));
            }
        }

        private void DockButton_Click(object sender, RoutedEventArgs e)
        {
            DockToIsland();
        }

        #region Dynamic Resizing & Persistence
        private void LoadSavedDimensions()
        {
            double savedW = _settingsService?.Settings?.LyricsIslandWidth ?? 380;
            double savedH = _settingsService?.Settings?.LyricsIslandHeight ?? 215;

            savedW = Math.Clamp(savedW, 320.0, 600.0);
            savedH = Math.Clamp(savedH, 180.0, 500.0);

            ApplyDimensions(savedW, savedH);
        }

        public void ApplyDimensions(double width, double height)
        {
            LyricsBorder.Width = width;
            LyricsBorder.Height = height;

            LyricsShadow.Width = width;
            LyricsShadow.Height = height;

            Width = width + 20;
            Height = height + 30;

            UpdateLyricsScale(width, height);
            UpdateIslandClip();
        }

        private void UpdateLyricsScale(double width, double height)
        {
            double scaleW = width / 380.0;
            double scaleH = height / 215.0;

            // Weighted scale: 40% width influence + 60% height influence for optimal lyric readability
            double scale = (scaleW * 0.40) + (scaleH * 0.60);
            scale = Math.Clamp(scale, 0.85, 1.75);

            // Round font sizes to clean 0.5pt increments for razor-sharp vector rasterization
            double normalSize = Math.Round(13.5 * scale * 2.0) / 2.0;
            double activeSize = Math.Round(15.5 * scale * 2.0) / 2.0;
            double statusSize = Math.Round(12.0 * scale * 2.0) / 2.0;

            double padH = Math.Round(8.0 * scale * 2.0) / 2.0;
            double padV = Math.Round(5.0 * scale * 2.0) / 2.0;

            Resources["LyricNormalFontSize"] = normalSize;
            Resources["LyricActiveFontSize"] = activeSize;
            Resources["LyricStatusFontSize"] = statusSize;
            Resources["LyricLinePadding"] = new Thickness(padH, padV, padH, padV);
        }

        public void ResetToDefaultDimensions()
        {
            ApplyDimensions(380.0, 215.0);
            SaveCurrentDimensions();
            UpdateBackdrop();
            ScrollToActiveLyric();
        }

        private void SaveCurrentDimensions()
        {
            try
            {
                if (_settingsService?.Settings != null)
                {
                    _settingsService.Settings.LyricsIslandWidth = LyricsBorder.Width;
                    _settingsService.Settings.LyricsIslandHeight = LyricsBorder.Height;
                    _settingsService.Save(_settingsService.Settings);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LyricsWindow] SaveCurrentDimensions error: {ex.Message}");
            }
        }

        private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ResetToDefaultDimensions();
                e.Handled = true;
                return;
            }

            _isResizing = true;
            _mainWindow.PauseCollapseTimer();
            _resizeStartPoint = PointToScreen(e.GetPosition(this));
            _resizeStartWidth = LyricsBorder.ActualWidth > 0 ? LyricsBorder.ActualWidth : LyricsBorder.Width;
            _resizeStartHeight = LyricsBorder.ActualHeight > 0 ? LyricsBorder.ActualHeight : LyricsBorder.Height;
            ResizeGrip.CaptureMouse();
            e.Handled = true;
        }

        private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isResizing) return;

            Point currentPoint = PointToScreen(e.GetPosition(this));
            DpiScale dpi = VisualTreeHelper.GetDpi(this);

            double deltaX = (currentPoint.X - _resizeStartPoint.X) / dpi.DpiScaleX;
            double deltaY = (currentPoint.Y - _resizeStartPoint.Y) / dpi.DpiScaleY;

            double newWidth = Math.Clamp(_resizeStartWidth + deltaX, 320.0, 600.0);
            double newHeight = Math.Clamp(_resizeStartHeight + deltaY, 180.0, 500.0);

            ApplyDimensions(newWidth, newHeight);
            e.Handled = true;
        }

        private void ResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isResizing) return;

            _isResizing = false;
            ResizeGrip.ReleaseMouseCapture();

            SaveCurrentDimensions();
            UpdateBackdrop();
            ScrollToActiveLyric();
            _mainWindow.StartCollapseTimerWithDelay(TimeSpan.FromSeconds(3));
            e.Handled = true;
        }
        #endregion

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
                        double normalSize = Resources["LyricNormalFontSize"] as double? ?? 13.5;
                        double estLineHeight = normalSize * 2.2;
                        itemTop = activeIdx * estLineHeight;
                        itemHeight = estLineHeight;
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
                    var scaleDownAnim = new DoubleAnimation(prevScale.ScaleX, 1.0, TimeSpan.FromMilliseconds(200))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    scaleDownAnim.Completed += (_, _) =>
                    {
                        prevScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        prevScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        prevScale.ScaleX = 1.0;
                        prevScale.ScaleY = 1.0;
                    };
                    prevScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleDownAnim);
                    prevScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleDownAnim);
                }
                if (prevBorder.Child is TextBlock prevText)
                {
                    var fadeOutAnim = new DoubleAnimation(prevText.Opacity, 0.38, TimeSpan.FromMilliseconds(200))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    fadeOutAnim.Completed += (_, _) =>
                    {
                        prevText.BeginAnimation(UIElement.OpacityProperty, null);
                        prevText.Opacity = 0.38;
                    };
                    prevText.BeginAnimation(UIElement.OpacityProperty, fadeOutAnim);
                }
            }

            // Punch pop transition that returns to exactly 1.0 so text is NEVER left scaled by a GPU transform
            if (currentBorder.RenderTransform is ScaleTransform currScale)
            {
                var bounceAnim = new DoubleAnimationUsingKeyFrames();
                bounceAnim.KeyFrames.Add(new SplineDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120)), new KeySpline(0.2, 0.8, 0.2, 1.0)));
                bounceAnim.KeyFrames.Add(new SplineDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260)), new KeySpline(0.2, 0.0, 0.2, 1.0)));
                bounceAnim.Completed += (_, _) =>
                {
                    currScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    currScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    currScale.ScaleX = 1.0;
                    currScale.ScaleY = 1.0;
                };
                currScale.BeginAnimation(ScaleTransform.ScaleXProperty, bounceAnim);
                currScale.BeginAnimation(ScaleTransform.ScaleYProperty, bounceAnim);
            }
            if (currentBorder.Child is TextBlock currText)
            {
                var fadeInAnim = new DoubleAnimation(currText.Opacity, 1.0, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeInAnim.Completed += (_, _) =>
                {
                    currText.BeginAnimation(UIElement.OpacityProperty, null);
                    currText.Opacity = 1.0;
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
                if (element is Border border && (border.Name == "LineBorder" || border.Name == "ResizeGrip"))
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

                try
                {
                    IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                    if (hdcDest != IntPtr.Zero)
                    {
                        try
                        {
                            IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, targetW, targetH);
                            if (hBitmap != IntPtr.Zero)
                            {
                                try
                                {
                                    IntPtr hOld = SelectObject(hdcDest, hBitmap);
                                    try
                                    {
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
                                    }
                                    finally
                                    {
                                        if (hOld != IntPtr.Zero)
                                        {
                                            SelectObject(hdcDest, hOld);
                                        }
                                    }
                                }
                                finally
                                {
                                    DeleteObject(hBitmap);
                                }
                            }
                        }
                        finally
                        {
                            DeleteDC(hdcDest);
                        }
                    }
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, hdcSrc);
                }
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
