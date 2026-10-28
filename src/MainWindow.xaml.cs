using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;
using DynamicIsland.Views;

namespace DynamicIsland
{
    public partial class MainWindow : Window
    {
        private readonly IslandViewModel _viewModel;
        private readonly ISettingsService _settingsService;
        private readonly TrayIconService _trayIconService;
        private readonly SystemHudService _systemHudService;
        private readonly DispatcherTimer _collapseTimer;
        private readonly DispatcherTimer _visibilityCheckTimer;
        private readonly DispatcherTimer _peekTimer;
        private readonly DispatcherTimer _memoryTrimTimer;
        private readonly DispatcherTimer _hudTimer;
        private readonly DispatcherTimer _backdropTimer;
        private bool _isCapturingBackdrop;
        private SettingsWindow? _settingsWindow;

        private bool _isExpanded;
        private bool _isIdleHovered;
        private bool _isAutoHidden;
        private bool _isSoundWaveAnimating;
        private bool _isShowingHud;
        private bool _isTimesUpAnimating;
        private IslandState? _currentState;
        private string? _lastTrackTitle;

        // Step 4: Sticky Top Bezel state
        private bool _isDockedToTop = true;
        private Point _dragStartScreenPoint;
        private bool _isDraggingFromDock;
        // Step 5: Side taskbar window reference
        private Views.SideTaskbarWindow? _sideTaskbarWindow;
        // Hyprland Canvas Frame window reference
        private Views.DesktopFrameWindow? _desktopFrameWindow;

        public MainWindow(IslandViewModel viewModel, ISettingsService? settingsService = null)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _settingsService = settingsService ?? new SettingsService();
            DataContext = _viewModel;

            _systemHudService = new SystemHudService();
            _systemHudService.HudNotificationRequested += (_, e) => Dispatcher.InvokeAsync(() => ShowHud(e));

            _hudTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1800)
            };
            _hudTimer.Tick += HudTimer_Tick;

            _backdropTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                // Step 2: Increased to 3s (was 1.5s) to reduce iGPU load on low-spec laptops.
                // The timer is started conditionally in Window_Loaded based on the active theme.
                Interval = TimeSpan.FromSeconds(3)
            };
            _backdropTimer.Tick += (_, _) =>
            {
                if (!_isExpanded && !_viewModel.IsLyricsModeActive)
                {
                    UpdateDesktopBackdrop();
                }
            };
            // Do NOT unconditionally start here — started conditionally in Window_Loaded

            ThemeService.ThemeChanged += (_, preset) => Dispatcher.InvokeAsync(() =>
            {
                if (preset == ThemePreset.FrostedGlass || preset == ThemePreset.PureGlass)
                {
                    if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                    UpdateDesktopBackdrop();
                }
                else
                {
                    _backdropTimer.Stop();
                    DesktopBackdropImage.Source = null;
                }
            });

            _trayIconService = new TrayIconService();
            _trayIconService.OpenSettingsRequested += (_, _) => Dispatcher.InvokeAsync(OpenSettings);
            _trayIconService.ShowIslandRequested += (_, _) => Dispatcher.InvokeAsync(ForceRevealIsland);
            _trayIconService.ResetPositionRequested += (_, _) => Dispatcher.InvokeAsync(() => WindowHelper.CenterTop(this, this.Width, 0));
            _trayIconService.ToggleLockPositionRequested += (_, _) => Dispatcher.InvokeAsync(ToggleLockPosition);
            _trayIconService.ExitRequested += (_, _) => Dispatcher.InvokeAsync(() => Application.Current.Shutdown());
            _trayIconService.UpdateLockPositionState(_settingsService.Settings.IsPositionLocked);

            _collapseTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(450)
            };
            _collapseTimer.Tick += CollapseTimer_Tick;

            _visibilityCheckTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(600)
            };
            _visibilityCheckTimer.Tick += VisibilityCheckTimer_Tick;

            _peekTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(2600)
            };
            _peekTimer.Tick += PeekTimer_Tick;

            _memoryTrimTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _memoryTrimTimer.Tick += (_, _) =>
            {
                if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
                {
                    MemoryHelper.TrimWorkingSet();
                }
                else
                {
                    MemoryHelper.TrimMemoryAsync(0);
                }
            };
            _memoryTrimTimer.Start();

            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            _settingsService.SettingsChanged += (_, s) => Dispatcher.InvokeAsync(() =>
            {
                _trayIconService.UpdateLockPositionState(s.IsPositionLocked);
                UpdateViewState();
                UpdateSoundWaveState();
                UpdateDesktopBackdrop();
                VisibilityCheckTimer_Tick(null, EventArgs.Empty);

                if (s.IsLowMemoryMode)
                {
                    _backdropTimer.Stop();
                    if (DesktopBackdropImage.Source != null)
                    {
                        DesktopBackdropImage.Source = null;
                    }
                    StopSoundWaveAnimation();
                    MemoryHelper.TrimWorkingSet();
                }
                else
                {
                    var preset = _settingsService.Settings.Theme;
                    if (preset == ThemePreset.FrostedGlass || preset == ThemePreset.PureGlass)
                    {
                        if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                    }
                    UpdateSoundWaveState();
                }

                // Step 4 & 5/6: React to Side Taskbar and Sticky Top setting changes live
                if (s.IsSideTaskbarEnabled)
                    ShowSideTaskbar();
                else
                    HideSideTaskbar();

                if (s.IsDesktopCanvasFrameEnabled)
                    ShowDesktopFrame();
                else
                    HideDesktopFrame();

                // If sticky mode toggled on, re-dock island to top
                if (s.IsStickyTopDocked && !_isDockedToTop)
                {
                    _isDockedToTop = true;
                    UpdateDockMargin();
                    ApplyCurrentCornerRadius();
                    WindowHelper.CenterTop(this, this.Width, 0);
                }
                else if (!s.IsStickyTopDocked && _isDockedToTop)
                {
                    _isDockedToTop = false;
                    UpdateDockMargin();
                    ApplyCurrentCornerRadius();
                    WindowHelper.CenterTop(this, this.Width, 10);
                }
            });
            Closed += MainWindow_Closed;
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _backdropTimer?.Stop();
            _systemHudService?.Dispose();
            _trayIconService?.Dispose();
            // Step 5/6: ensure side dock is cleaned up on app close
            HideSideTaskbar();
            HideDesktopFrame();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.SetToolWindow(this);

            // Step 4: Apply Sticky Top mode at startup — dock to bezel top (Top=0)
            _isDockedToTop = _settingsService?.Settings?.IsStickyTopDocked ?? true;
            UpdateDockMargin();
            ApplyCurrentCornerRadius();
            if (_isDockedToTop)
            {
                WindowHelper.CenterTop(this, this.Width, 0);
            }
            else
            {
                WindowHelper.CenterTop(this, this.Width, 10);
            }
            WindowHelper.MakeTopmost(this);

            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

            _visibilityCheckTimer.Start();
            UpdateViewState();
            UpdateSoundWaveState();

            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                // Eco Mode: no backdrop, no animations — minimal footprint
                _backdropTimer.Stop();
                DesktopBackdropImage.Source = null;
                StopSoundWaveAnimation();
                MemoryHelper.TrimWorkingSet();
            }
            else
            {
                // Step 2: Only start backdrop timer if the active theme actually needs wallpaper sampling
                var activeTheme = _settingsService?.Settings?.Theme ?? ThemePreset.DarkObsidian;
                if (activeTheme == ThemePreset.FrostedGlass || activeTheme == ThemePreset.PureGlass)
                {
                    if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                    Dispatcher.InvokeAsync(UpdateDesktopBackdrop, DispatcherPriority.Background);
                }
                MemoryHelper.TrimMemoryAsync(1200);
            }

            // Step 5/6: Initialize side taskbar if enabled
            if (_settingsService?.Settings?.IsSideTaskbarEnabled ?? false)
            {
                ShowSideTaskbar();
            }

            // Initialize desktop canvas frame if enabled
            if (_settingsService?.Settings?.IsDesktopCanvasFrameEnabled ?? false)
            {
                ShowDesktopFrame();
            }
        }

        private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(() => WindowHelper.CenterTop(this, this.Width, 0));
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IslandViewModel.CurrentState) ||
                e.PropertyName == nameof(IslandViewModel.HasActiveTrack) ||
                e.PropertyName == nameof(IslandViewModel.IsLyricsModeActive) ||
                e.PropertyName == nameof(IslandViewModel.IsLyricsExpanded) ||
                e.PropertyName == nameof(IslandViewModel.IsDualActive) ||
                e.PropertyName == nameof(IslandViewModel.CurrentViewMode) ||
                e.PropertyName == nameof(IslandViewModel.IsLauncherTrayActive) ||
                e.PropertyName == nameof(IslandViewModel.IsPomodoroViewActive))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    UpdateViewState();
                    MemoryHelper.TrimMemoryAsync(250);
                });
            }
            else if (e.PropertyName == nameof(IslandViewModel.IsTimerFinished))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (_viewModel.IsTimerFinished)
                    {
                        TriggerTimesUpAnimation();
                    }
                    else
                    {
                        StopTimesUpAnimation();
                    }
                });
            }
            else if (e.PropertyName == nameof(IslandViewModel.IsPlaying))
            {
                Dispatcher.InvokeAsync(UpdateSoundWaveState);
            }
            else if (e.PropertyName == nameof(IslandViewModel.CurrentTrack) ||
                     e.PropertyName == nameof(IslandViewModel.CurrentLyrics))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    ResetLyricsScroll();
                    HandleTrackChangePeek();
                    MemoryHelper.TrimMemoryAsync(300);
                });
            }
            else if (e.PropertyName == nameof(IslandViewModel.ActiveLyricIndex))
            {
                ScrollToActiveLyric();
            }
        }

        private void HandleTrackChangePeek()
        {
            string? currentTitle = _viewModel.CurrentTrack?.Title;
            if (string.IsNullOrWhiteSpace(currentTitle)) return;

            // Trigger peek only when a new song starts and island is currently in compact mode
            if (!string.IsNullOrEmpty(_lastTrackTitle) && _lastTrackTitle != currentTitle && !_isExpanded && !_isAutoHidden)
            {
                TriggerTrackPeekAnimation();
            }

            _lastTrackTitle = currentTitle;
        }

        private void TriggerTrackPeekAnimation()
        {
            _peekTimer.Stop();

            // Briefly expand pill width to 320px with a subtle green border glow
            var springEase = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth, 320, TimeSpan.FromMilliseconds(350))
            {
                EasingFunction = springEase
            };
            IslandBorder.BeginAnimation(WidthProperty, widthAnim);

            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : 270, 320, TimeSpan.FromMilliseconds(350))
            {
                EasingFunction = springEase
            };
            IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);

            var glowAnim = new ColorAnimation(
                Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x70, 0x1D, 0xB9, 0x54),
                new Duration(TimeSpan.FromMilliseconds(300)))
            {
                AutoReverse = true
            };
            IslandBorder.BorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, glowAnim);

            _peekTimer.Start();
        }

        private void PeekTimer_Tick(object? sender, EventArgs e)
        {
            _peekTimer.Stop();

            // Return smoothly to compact size if user hasn't hovered
            if (!_isExpanded && _viewModel.HasActiveTrack)
            {
                var cubicEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
                var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth, 270, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = cubicEase
                };
                IslandBorder.BeginAnimation(WidthProperty, widthAnim);

                var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : 320, 270, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = cubicEase
                };
                IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);
            }
        }

        private void VisibilityCheckTimer_Tick(object? sender, EventArgs e)
        {
            bool shouldHide = false;

            if (_settingsService.Settings.AutoFadeFullscreen && FullscreenDetector.IsForegroundWindowFullscreen(this))
            {
                shouldHide = true;
            }
            else if (!ForegroundAppHelper.ShouldShowIsland(_settingsService.Settings, this, !_isAutoHidden))
            {
                shouldHide = true;
            }

            if (shouldHide && !_isAutoHidden)
            {
                _isAutoHidden = true;
                var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(200));
                fadeOut.Completed += (_, _) => Visibility = Visibility.Collapsed;
                BeginAnimation(OpacityProperty, fadeOut);
                StopSoundWaveAnimation();
                _sideTaskbarWindow?.SetVisibilityForFullscreen(true);
                if (_desktopFrameWindow != null) _desktopFrameWindow.Visibility = Visibility.Collapsed;
            }
            else if (!shouldHide && _isAutoHidden)
            {
                _isAutoHidden = false;
                Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250));
                BeginAnimation(OpacityProperty, fadeIn);
                UpdateSoundWaveState();
                _sideTaskbarWindow?.SetVisibilityForFullscreen(false);
                if (_desktopFrameWindow != null)
                {
                    _desktopFrameWindow.Visibility = Visibility.Visible;
                    WindowHelper.MakeTopmost(_desktopFrameWindow);
                }
            }
        }

        private void AnimateIdleHover(bool isHovered)
        {
            if (_viewModel.HasActiveTrack || _isExpanded) return;
            _currentState = isHovered ? null : IslandState.Idle;

            bool is24H = _settingsService?.Settings?.Use24HourClock ?? true;
            double normalWidth = _viewModel.IsDualActive ? 165 : (is24H ? 88 : 96);
            double targetWidth = isHovered ? 228 : normalWidth;
            double targetHeight = isHovered ? 34 : (_viewModel.IsDualActive ? 32 : 28);
            double targetRadius = isHovered ? 17 : (_viewModel.IsDualActive ? 16 : 14);

            bool isLowMemory = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            if (isLowMemory)
            {
                IslandBorder.BeginAnimation(WidthProperty, null);
                IslandBorder.BeginAnimation(HeightProperty, null);
                IslandBorder.BeginAnimation(Border.CornerRadiusProperty, null);
                BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, null);
                GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, null);
                GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, null);
                IslandShadow.BeginAnimation(WidthProperty, null);
                IslandShadow.BeginAnimation(HeightProperty, null);
                IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusXProperty, null);
                IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusYProperty, null);

                IslandBorder.Width = targetWidth;
                IslandBorder.Height = targetHeight;
                var adaptiveCr = GetAdaptiveCornerRadius(targetRadius);
                IslandBorder.CornerRadius = adaptiveCr;
                BackdropMaskBorder.CornerRadius = adaptiveCr;
                GlassSheenOverlay.CornerRadius = adaptiveCr;
                GlassFrostOverlay.CornerRadius = adaptiveCr;
                IslandShadow.Width = targetWidth;
                IslandShadow.Height = targetHeight;
                IslandShadow.RadiusX = targetRadius;
                IslandShadow.RadiusY = targetRadius;

                IdleNormalView.BeginAnimation(OpacityProperty, null);
                IdleHoverView.BeginAnimation(OpacityProperty, null);
                IdleNormalView.Visibility = isHovered ? Visibility.Collapsed : Visibility.Visible;
                IdleHoverView.Visibility = isHovered ? Visibility.Visible : Visibility.Collapsed;
                IdleHoverView.Opacity = isHovered ? 1.0 : 0.0;
                IdleNormalView.Opacity = isHovered ? 0.0 : 1.0;

                HomeDockBar.Visibility = isHovered ? Visibility.Visible : Visibility.Collapsed;
                HomeDockBar.Opacity = isHovered ? 0.90 : 0.0;

                MemoryHelper.TrimWorkingSet();
                return;
            }

            var duration = TimeSpan.FromMilliseconds(isHovered ? 320 : 260);
            IEasingFunction easing = isHovered
                ? new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseInOut };

            double currentWidth = IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : normalWidth;
            double currentHeight = IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : 28;
            var currentRadius = IslandBorder.CornerRadius;

            var widthAnim = new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = easing };
            var heightAnim = new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = easing };
            var radiusAnim = new CornerRadiusAnimation
            {
                From = currentRadius,
                To = GetAdaptiveCornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            var shadowRadiusXAnim = new DoubleAnimation(IslandShadow.RadiusX, targetRadius, duration) { EasingFunction = easing };
            var shadowRadiusYAnim = new DoubleAnimation(IslandShadow.RadiusY, targetRadius, duration) { EasingFunction = easing };
            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing };
            var shadowHeightAnim = new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing };

            radiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateDesktopBackdrop();
                MemoryHelper.TrimMemoryAsync(200);
            }, DispatcherPriority.Background);

            IslandBorder.BeginAnimation(WidthProperty, widthAnim);
            IslandBorder.BeginAnimation(HeightProperty, heightAnim);
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);
            IslandShadow.BeginAnimation(HeightProperty, shadowHeightAnim);
            IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusXProperty, shadowRadiusXAnim);
            IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusYProperty, shadowRadiusYAnim);

            if (isHovered)
            {
                HomeDockBar.Visibility = Visibility.Visible;
                var dockFadeIn = new DoubleAnimation(HomeDockBar.Opacity, 0.90, TimeSpan.FromMilliseconds(240));
                HomeDockBar.BeginAnimation(OpacityProperty, dockFadeIn);

                IdleHoverView.Visibility = Visibility.Visible;
                var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (_isIdleHovered) IdleNormalView.Visibility = Visibility.Collapsed;
                };
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                IdleNormalView.BeginAnimation(OpacityProperty, fadeOut);
                IdleHoverView.BeginAnimation(OpacityProperty, fadeIn);
            }
            else
            {
                if (HomeDockBar.Visibility == Visibility.Visible)
                {
                    var dockFadeOut = new DoubleAnimation(HomeDockBar.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
                    dockFadeOut.Completed += (_, _) =>
                    {
                        if (!_isExpanded && !_isIdleHovered && !_viewModel.IsLauncherTrayActive)
                        {
                            HomeDockBar.Visibility = Visibility.Collapsed;
                        }
                    };
                    HomeDockBar.BeginAnimation(OpacityProperty, dockFadeOut);
                }

                IdleNormalView.Visibility = Visibility.Visible;
                var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (!_isIdleHovered) IdleHoverView.Visibility = Visibility.Collapsed;
                };
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                IdleHoverView.BeginAnimation(OpacityProperty, fadeOut);
                IdleNormalView.BeginAnimation(OpacityProperty, fadeIn);
            }
        }

        private void TriggerTimesUpAnimation()
        {
            if (_isTimesUpAnimating) return;
            _isTimesUpAnimating = true;

            bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            if (isLowMem)
            {
                var simpleShake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(400) };
                simpleShake.KeyFrames.Add(new LinearDoubleKeyFrame(-3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
                simpleShake.KeyFrames.Add(new LinearDoubleKeyFrame(3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
                simpleShake.KeyFrames.Add(new LinearDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
                simpleShake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
                simpleShake.Completed += (_, _) => StopTimesUpAnimation();
                IslandShake.BeginAnimation(TranslateTransform.XProperty, simpleShake);
                return;
            }

            // 1. Subtle Haptic Jitter / Shake on Island and Shadow
            var shakeAnim = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(450),
                RepeatBehavior = new RepeatBehavior(3)
            };
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-3.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(3.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-3.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(3.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-2.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(2.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(-1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
            shakeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450))));

            // 2. Breathing Pulse on Scale (scale 1.0 -> 1.04)
            var breathAnim = new DoubleAnimation
            {
                From = 1.0,
                To = 1.04,
                Duration = TimeSpan.FromMilliseconds(700),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(5),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };

            // 3. Orange Glowing Warning Border
            var glowBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0x95, 0x00));
            IslandBorder.BorderBrush = glowBrush;
            var borderAnim = new ColorAnimation
            {
                From = Color.FromArgb(0x40, 0xFF, 0x95, 0x00),
                To = Color.FromArgb(0xFF, 0xFF, 0x95, 0x00),
                Duration = TimeSpan.FromMilliseconds(700),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(5),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };

            breathAnim.Completed += (_, _) =>
            {
                StopTimesUpAnimation();
            };

            IslandShake.BeginAnimation(TranslateTransform.XProperty, shakeAnim);
            IslandShadowShake.BeginAnimation(TranslateTransform.XProperty, shakeAnim);

            IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, breathAnim);
            IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, breathAnim);
            IslandShadowScale.BeginAnimation(ScaleTransform.ScaleXProperty, breathAnim);
            IslandShadowScale.BeginAnimation(ScaleTransform.ScaleYProperty, breathAnim);

            glowBrush.BeginAnimation(SolidColorBrush.ColorProperty, borderAnim);
        }

        private void StopTimesUpAnimation()
        {
            if (!_isTimesUpAnimating) return;
            _isTimesUpAnimating = false;

            IslandShake.BeginAnimation(TranslateTransform.XProperty, null);
            IslandShake.X = 0;
            IslandShadowShake.BeginAnimation(TranslateTransform.XProperty, null);
            IslandShadowShake.X = 0;

            IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IslandScale.ScaleX = 1.0;
            IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IslandScale.ScaleY = 1.0;

            IslandShadowScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IslandShadowScale.ScaleX = 1.0;
            IslandShadowScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IslandShadowScale.ScaleY = 1.0;

            IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            OpenSettings();
        }

        public void ForceRevealIsland()
        {
            _isAutoHidden = false;
            Visibility = Visibility.Visible;
            Opacity = 1.0;
            WindowHelper.MakeTopmost(this);
            UpdateSoundWaveState();
        }

        public void OpenSettings()
        {
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                _settingsWindow.Activate();
                return;
            }

            var vm = new SettingsViewModel(_settingsService);
            _settingsWindow = new SettingsWindow(vm)
            {
                Owner = this
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        public void ToggleExpandMedia()
        {
            if (_isExpanded)
            {
                _isExpanded = false;
                _viewModel.CollapseCommand.Execute(null);
                UpdateViewState();
            }
            else
            {
                _isExpanded = true;
                _viewModel.ExpandCommand.Execute(null);
                AnimateToState(IslandState.Expanded);
            }
        }

        public void ToggleFocusTimer()
        {
            if (_viewModel.IsPomodoroViewActive)
            {
                if (_isExpanded)
                {
                    _isExpanded = false;
                    AnimateToState(IslandState.Pomodoro);
                }
                else
                {
                    _isExpanded = true;
                    AnimateToState(IslandState.PomodoroExpanded);
                }
            }
            else
            {
                _viewModel.SwitchToPomodoroCommand?.Execute(null);
                _isExpanded = true;
                AnimateToState(IslandState.PomodoroExpanded);
            }
        }

        private void UpdateSoundWaveState()
        {
            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                StopSoundWaveAnimation();
                return;
            }

            if (_viewModel.IsPlaying && !_isAutoHidden)
            {
                if (!_isSoundWaveAnimating)
                {
                    StartSoundWaveAnimation();
                }
            }
            else
            {
                if (_isSoundWaveAnimating)
                {
                    StopSoundWaveAnimation();
                }
            }
        }

        private void StartSoundWaveAnimation()
        {
            if (_settingsService?.Settings?.IsLowMemoryMode ?? false) return;

            _isSoundWaveAnimating = true;
            AnimateBar(Bar1, 4, 15, 0.44);
            AnimateBar(Bar2, 6, 17, 0.58);
            AnimateBar(Bar3, 3, 14, 0.38);
            AnimateBar(Bar4, 5, 16, 0.50);
        }

        private void StopSoundWaveAnimation()
        {
            _isSoundWaveAnimating = false;

            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                Bar1.BeginAnimation(HeightProperty, null);
                Bar2.BeginAnimation(HeightProperty, null);
                Bar3.BeginAnimation(HeightProperty, null);
                Bar4.BeginAnimation(HeightProperty, null);
                Bar1.Height = 4;
                Bar2.Height = 8;
                Bar3.Height = 5;
                Bar4.Height = 4;
            }
            else
            {
                ResetBar(Bar1, 4);
                ResetBar(Bar2, 8);
                ResetBar(Bar3, 5);
                ResetBar(Bar4, 4);
            }
        }

        private static void AnimateBar(Border bar, double from, double to, double durationSeconds)
        {
            var anim = new DoubleAnimation(from, to, TimeSpan.FromSeconds(durationSeconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            bar.BeginAnimation(HeightProperty, anim);
        }

        private static void ResetBar(Border bar, double targetHeight)
        {
            bar.BeginAnimation(HeightProperty, null);
            var anim = new DoubleAnimation(bar.Height, targetHeight, TimeSpan.FromMilliseconds(250))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            bar.BeginAnimation(HeightProperty, anim);
        }

        internal void SetExpandedForTesting(bool expanded)
        {
            _isExpanded = expanded;
            UpdateViewState();
        }

        private void UpdateViewState()
        {
            if (_isShowingHud) return;

            if (_viewModel.IsLauncherTrayActive)
            {
                AnimateToState(IslandState.LauncherTray);
            }
            else if (_viewModel.IsPomodoroViewActive)
            {
                AnimateToState(_isExpanded ? IslandState.PomodoroExpanded : IslandState.Pomodoro);
            }
            else if (_isExpanded)
            {
                AnimateToState(IslandState.Expanded);
            }
            else if (_viewModel.HasActiveTrack)
            {
                AnimateToState(IslandState.Compact);
            }
            else
            {
                AnimateToState(IslandState.Idle);
            }
        }

        private void AnimateToState(IslandState targetState)
        {
            double targetWidth;
            double targetHeight;
            double targetRadius;
            bool isExpanding = targetState == IslandState.Expanded || 
                               targetState == IslandState.PomodoroExpanded || 
                               targetState == IslandState.LauncherTray;

            switch (targetState)
            {
                case IslandState.LauncherTray:
                    targetWidth = 400;
                    targetHeight = 126;
                    targetRadius = 28;
                    break;

                case IslandState.PomodoroExpanded:
                    targetWidth = 380;
                    targetHeight = 185;
                    targetRadius = 28;
                    break;

                case IslandState.Pomodoro:
                    targetWidth = 200;
                    targetHeight = 38;
                    targetRadius = 19;
                    break;

                case IslandState.Idle:
                    targetWidth = _viewModel.IsDualActive ? 165 : 110;
                    targetHeight = _viewModel.IsDualActive ? 32 : 30;
                    targetRadius = _viewModel.IsDualActive ? 16 : 15;
                    break;

                case IslandState.Expanded:
                    if (_viewModel.IsLyricsModeActive)
                    {
                        targetWidth = 700;
                        targetHeight = 242;
                        targetRadius = 28;
                    }
                    else
                    {
                        targetWidth = 380;
                        targetHeight = 180;
                        targetRadius = 28;
                    }
                    break;

                case IslandState.Compact:
                default:
                    targetWidth = _viewModel.IsDualActive ? 338 : 270;
                    targetHeight = 42;
                    targetRadius = 21;
                    break;
            }

            // If the island is already in the target state and at the target dimensions, avoid re-triggering spring bounces/vibrations!
            if (_currentState == targetState &&
                Math.Abs(IslandBorder.ActualWidth - targetWidth) < 1.0 &&
                Math.Abs(IslandBorder.ActualHeight - targetHeight) < 1.0)
            {
                return;
            }
            _currentState = targetState;

            // Floating Home Dock Bar: Visible during expand mode (Expanded, PomodoroExpanded, LauncherTray) or idle hover
            bool isExpandMode = targetState == IslandState.Expanded || 
                               targetState == IslandState.PomodoroExpanded || 
                               targetState == IslandState.LauncherTray ||
                               (targetState == IslandState.Idle && _isIdleHovered);

            if (isExpandMode)
            {
                HomeDockBar.Visibility = Visibility.Visible;
                var dockFade = new DoubleAnimation(HomeDockBar.Opacity, 0.90, TimeSpan.FromMilliseconds(220));
                HomeDockBar.BeginAnimation(OpacityProperty, dockFade);
            }
            else
            {
                if (HomeDockBar.Visibility == Visibility.Visible)
                {
                    var dockFadeOut = new DoubleAnimation(HomeDockBar.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
                    dockFadeOut.Completed += (_, _) =>
                    {
                        if (!_isExpanded && !_viewModel.IsLauncherTrayActive && !_isIdleHovered)
                        {
                            HomeDockBar.Visibility = Visibility.Collapsed;
                        }
                    };
                    HomeDockBar.BeginAnimation(OpacityProperty, dockFadeOut);
                }
                else
                {
                    HomeDockBar.Visibility = Visibility.Collapsed;
                    HomeDockBar.Opacity = 0.0;
                }
            }

            bool isLowMemory = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            if (isLowMemory)
            {
                IslandBorder.BeginAnimation(WidthProperty, null);
                IslandBorder.BeginAnimation(HeightProperty, null);
                IslandBorder.BeginAnimation(Border.CornerRadiusProperty, null);
                BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, null);
                GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, null);
                GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, null);
                IslandShadow.BeginAnimation(WidthProperty, null);
                IslandShadow.BeginAnimation(HeightProperty, null);
                IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusXProperty, null);
                IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusYProperty, null);

                IslandBorder.Width = targetWidth;
                IslandBorder.Height = targetHeight;
                var adaptiveCr = GetAdaptiveCornerRadius(targetRadius);
                IslandBorder.CornerRadius = adaptiveCr;
                BackdropMaskBorder.CornerRadius = adaptiveCr;
                GlassSheenOverlay.CornerRadius = adaptiveCr;
                GlassFrostOverlay.CornerRadius = adaptiveCr;

                IslandShadow.Width = targetWidth;
                IslandShadow.Height = targetHeight;
                IslandShadow.RadiusX = targetRadius;
                IslandShadow.RadiusY = targetRadius;

                ExpandedView.BeginAnimation(OpacityProperty, null);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                CompactView.BeginAnimation(OpacityProperty, null);
                CompactScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                CompactScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                PomodoroView.BeginAnimation(OpacityProperty, null);
                PomodoroExpandedView.BeginAnimation(OpacityProperty, null);
                PomodoroExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                PomodoroExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                LauncherTrayView.BeginAnimation(OpacityProperty, null);

                HudView.Visibility = Visibility.Collapsed;
                IdleView.Visibility = targetState == IslandState.Idle ? Visibility.Visible : Visibility.Collapsed;
                CompactView.Visibility = targetState == IslandState.Compact ? Visibility.Visible : Visibility.Collapsed;
                ExpandedView.Visibility = targetState == IslandState.Expanded ? Visibility.Visible : Visibility.Collapsed;
                PomodoroView.Visibility = targetState == IslandState.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
                PomodoroExpandedView.Visibility = targetState == IslandState.PomodoroExpanded ? Visibility.Visible : Visibility.Collapsed;
                LauncherTrayView.Visibility = targetState == IslandState.LauncherTray ? Visibility.Visible : Visibility.Collapsed;

                if (targetState == IslandState.Expanded)
                {
                    ExpandedView.Opacity = 1.0;
                    ExpandedScale.ScaleX = 1.0;
                    ExpandedScale.ScaleY = 1.0;
                }
                else if (targetState == IslandState.PomodoroExpanded)
                {
                    PomodoroExpandedView.Opacity = 1.0;
                    PomodoroExpandedScale.ScaleX = 1.0;
                    PomodoroExpandedScale.ScaleY = 1.0;
                }
                else if (targetState == IslandState.Compact)
                {
                    CompactView.Opacity = 1.0;
                    CompactScale.ScaleX = 1.0;
                    CompactScale.ScaleY = 1.0;
                }
                else if (targetState == IslandState.Pomodoro)
                {
                    PomodoroView.Opacity = 1.0;
                }
                else if (targetState == IslandState.LauncherTray)
                {
                    LauncherTrayView.Opacity = 1.0;
                }

                MemoryHelper.TrimWorkingSet();
                return;
            }

            // Bouncy Spring Physics for expanding, Smooth Cubic for collapsing
            var duration = TimeSpan.FromMilliseconds(isExpanding ? 380 : 320);
            IEasingFunction easing = isExpanding
                ? new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseInOut };

            double currentWidth = IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : targetWidth;
            double currentHeight = IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : targetHeight;
            var currentRadius = IslandBorder.CornerRadius;

            // 1. Width Spring Animation
            var widthAnim = new DoubleAnimation(currentWidth, targetWidth, duration)
            {
                EasingFunction = easing
            };

            // 2. Height Spring Animation
            var heightAnim = new DoubleAnimation(currentHeight, targetHeight, duration)
            {
                EasingFunction = easing
            };

            // 3. Synchronized CornerRadius & Vector Shadow Animation
            var radiusAnim = new CornerRadiusAnimation
            {
                From = currentRadius,
                To = GetAdaptiveCornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            var shadowRadiusXAnim = new DoubleAnimation(IslandShadow.RadiusX, targetRadius, duration) { EasingFunction = easing };
            var shadowRadiusYAnim = new DoubleAnimation(IslandShadow.RadiusY, targetRadius, duration) { EasingFunction = easing };
            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing };
            var shadowHeightAnim = new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing };

            radiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateDesktopBackdrop();
                MemoryHelper.TrimMemoryAsync(200);
            }, DispatcherPriority.Background);

            IslandBorder.BeginAnimation(WidthProperty, widthAnim);
            IslandBorder.BeginAnimation(HeightProperty, heightAnim);
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
            GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);
            IslandShadow.BeginAnimation(HeightProperty, shadowHeightAnim);
            IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusXProperty, shadowRadiusXAnim);
            IslandShadow.BeginAnimation(System.Windows.Shapes.Rectangle.RadiusYProperty, shadowRadiusYAnim);

            // 4. Content Morphing & Scale bloom
            HudView.Visibility = Visibility.Collapsed;

            IdleView.Visibility = targetState == IslandState.Idle ? Visibility.Visible : Visibility.Collapsed;
            CompactView.Visibility = targetState == IslandState.Compact ? Visibility.Visible : Visibility.Collapsed;
            ExpandedView.Visibility = targetState == IslandState.Expanded ? Visibility.Visible : Visibility.Collapsed;
            PomodoroView.Visibility = targetState == IslandState.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
            PomodoroExpandedView.Visibility = targetState == IslandState.PomodoroExpanded ? Visibility.Visible : Visibility.Collapsed;
            LauncherTrayView.Visibility = targetState == IslandState.LauncherTray ? Visibility.Visible : Visibility.Collapsed;

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            if (targetState == IslandState.LauncherTray)
            {
                LauncherTrayView.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (targetState == IslandState.Pomodoro)
            {
                PomodoroView.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (targetState == IslandState.PomodoroExpanded)
            {
                var expFade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var expScale = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(320))
                {
                    EasingFunction = new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut }
                };

                PomodoroExpandedView.BeginAnimation(OpacityProperty, expFade);
                PomodoroExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, expScale);
                PomodoroExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, expScale);
            }
            else if (targetState == IslandState.Expanded)
            {
                var expFade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var expScale = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(320))
                {
                    EasingFunction = new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut }
                };

                ExpandedView.BeginAnimation(OpacityProperty, expFade);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, expScale);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, expScale);
            }
            else if (targetState == IslandState.Compact)
            {
                var compFade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var compScale = new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                CompactView.BeginAnimation(OpacityProperty, compFade);
                CompactScale.BeginAnimation(ScaleTransform.ScaleXProperty, compScale);
                CompactScale.BeginAnimation(ScaleTransform.ScaleYProperty, compScale);
            }
            else
            {
                IdleView.BeginAnimation(OpacityProperty, fadeAnim);
            }
        }

        private void IslandBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();

            if (_viewModel.IsLauncherTrayActive)
            {
                return;
            }

            if (_viewModel.IsPomodoroViewActive)
            {
                if (!_isExpanded)
                {
                    _isExpanded = true;
                    AnimateToState(IslandState.PomodoroExpanded);
                }
            }
            else if (_viewModel.HasActiveTrack && !_isExpanded)
            {
                _isExpanded = true;
                _viewModel.ExpandCommand.Execute(null);
                AnimateToState(IslandState.Expanded);
            }
            else if (!_viewModel.HasActiveTrack && !_isIdleHovered)
            {
                _isIdleHovered = true;
                AnimateIdleHover(true);
            }
        }

        private void IslandBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_isExpanded && !_viewModel.IsSeeking)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
            else if (!_viewModel.HasActiveTrack && _isIdleHovered)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void CollapseTimer_Tick(object? sender, EventArgs e)
        {
            _collapseTimer.Stop();

            if (!IslandBorder.IsMouseOver && !HomeDockBar.IsMouseOver)
            {
                if (_isExpanded && !_viewModel.IsSeeking)
                {
                    _isExpanded = false;
                    _viewModel.CollapseCommand.Execute(null);
                    UpdateViewState();
                    MemoryHelper.TrimMemoryAsync(200);
                }
                else if (_isIdleHovered)
                {
                    _isIdleHovered = false;
                    AnimateIdleHover(false);
                    MemoryHelper.TrimMemoryAsync(200);
                }
            }
        }

        private static bool IsInteractiveElement(DependencyObject? element)
        {
            while (element != null)
            {
                if (element is Button || element is Slider || element is TextBox || element is System.Windows.Controls.Primitives.Thumb)
                    return true;
                element = VisualTreeHelper.GetParent(element);
            }
            return false;
        }

        private void TimerRing_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }
            _viewModel.ToggleTimerCommand.Execute(null);
            e.Handled = true;
        }

        private void PomodoroView_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }
            if (!IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                _isExpanded = true;
                AnimateToState(IslandState.PomodoroExpanded);
                e.Handled = true;
            }
        }

        private void TimerNumber_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }
            _viewModel.ToggleTimerCommand.Execute(null);
            e.Handled = true;
        }

        private void GiantTimerText_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }
            _viewModel.ToggleCustomTimeEditorCommand.Execute(null);
            e.Handled = true;
        }

        private void HomeDockBar_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();
            var anim = new DoubleAnimation(HomeDockBar.Opacity, 1.0, TimeSpan.FromMilliseconds(180));
            HomeDockBar.BeginAnimation(OpacityProperty, anim);
        }

        private void HomeDockBar_MouseLeave(object sender, MouseEventArgs e)
        {
            var anim = new DoubleAnimation(HomeDockBar.Opacity, 0.70, TimeSpan.FromMilliseconds(240));
            HomeDockBar.BeginAnimation(OpacityProperty, anim);
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }

        private void HomeDockBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_settingsService.Settings.IsPositionLocked && !IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            }
        }

        private void NowPlayingTile_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.NowPlaying;
            _isExpanded = true;
            UpdateViewState();
        }

        private void PomodoroTile_Click(object sender, MouseButtonEventArgs e)
        {
            if (!_viewModel.TimerService.IsActive || _viewModel.TimerService.IsFinished)
            {
                _viewModel.TimerService.SetDuration(TimeSpan.FromMinutes(_viewModel.TimerService.CustomDurationMinutes > 0 ? _viewModel.TimerService.CustomDurationMinutes : 25));
            }
            _viewModel.CurrentViewMode = ActiveViewMode.Pomodoro;
            _isExpanded = true;
            UpdateViewState();
        }

        private void SettingsTile_Click(object sender, MouseButtonEventArgs e)
        {
            OpenSettings();
            _viewModel.CurrentViewMode = ActiveViewMode.Auto;
        }

        private void IslandBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }

            if (!_settingsService.Settings.IsPositionLocked && !IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    // Step 4: Pull-to-Detach from sticky top bezel
                    bool isStickyEnabled = _settingsService.Settings.IsStickyTopDocked;
                    if (_isDockedToTop && isStickyEnabled)
                    {
                        // Record drag start point and enter drag monitoring mode
                        _dragStartScreenPoint = e.GetPosition(null);
                        _isDraggingFromDock = true;
                        IslandBorder.MouseMove += IslandBorder_MouseMoveDrag;
                        IslandBorder.MouseLeftButtonUp += IslandBorder_MouseLeftButtonUpSnap;
                        IslandBorder.CaptureMouse();
                    }
                    else
                    {
                        DragMove();
                    }
                }
            }

            // If in compact, click expands it immediately
            if (!_isExpanded)
            {
                if (_viewModel.IsPomodoroViewActive)
                {
                    _isExpanded = true;
                    AnimateToState(IslandState.PomodoroExpanded);
                }
                else if (_viewModel.HasActiveTrack)
                {
                    _isExpanded = true;
                    _viewModel.ExpandCommand.Execute(null);
                    AnimateToState(IslandState.Expanded);
                }
            }
        }

        private CornerRadius GetAdaptiveCornerRadius(double radius)
        {
            if (_isDockedToTop && (_settingsService?.Settings?.IsStickyTopDocked ?? true))
            {
                // Flat against top bezel, bottom corners rounded
                return new CornerRadius(0, 0, radius, radius);
            }
            return new CornerRadius(radius);
        }

        private void UpdateDockMargin()
        {
            if (RootHostPanel == null) return;
            if (_isDockedToTop && (_settingsService?.Settings?.IsStickyTopDocked ?? true))
            {
                RootHostPanel.Margin = new Thickness(0, 0, 0, 0);
            }
            else
            {
                RootHostPanel.Margin = new Thickness(0, 10, 0, 0);
            }
        }

        private void ApplyCurrentCornerRadius()
        {
            double r = IslandBorder.ActualHeight > 0 ? (IslandBorder.ActualHeight / 2.0) : 21;
            var cr = GetAdaptiveCornerRadius(r);
            IslandBorder.CornerRadius = cr;
            BackdropMaskBorder.CornerRadius = cr;
            GlassSheenOverlay.CornerRadius = cr;
            GlassFrostOverlay.CornerRadius = cr;
        }

        /// <summary>
        /// Step 4: Monitors mouse movement during a sticky-dock drag.
        /// If the user pulls down more than 35px, detach from bezel and switch to free-floating DragMove.
        /// </summary>
        private void IslandBorder_MouseMoveDrag(object sender, MouseEventArgs e)
        {
            if (!_isDraggingFromDock) return;

            var currentPoint = e.GetPosition(null);
            double deltaY = currentPoint.Y - _dragStartScreenPoint.Y;

            const double DetachThreshold = 35.0;
            if (deltaY > DetachThreshold)
            {
                // Detach: release capture, unhook temp handlers, and switch to free DragMove
                _isDraggingFromDock = false;
                _isDockedToTop = false;
                UpdateDockMargin();
                ApplyCurrentCornerRadius();
                IslandBorder.ReleaseMouseCapture();
                IslandBorder.MouseMove -= IslandBorder_MouseMoveDrag;
                IslandBorder.MouseLeftButtonUp -= IslandBorder_MouseLeftButtonUpSnap;

                // Slight downward offset so island doesn't immediately re-snap
                Top = Math.Max(10, Top + 5);
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    DragMove();
                    // After DragMove returns (mouse up), check for snap-back
                    TrySnapBackToBezel();
                }
            }
        }

        /// <summary>
        /// Step 4: Mouse-up while still in dock-monitoring mode (didn't reach detach threshold).
        /// Release capture and clean up temp handlers — was a tap/click, not a real drag.
        /// </summary>
        private void IslandBorder_MouseLeftButtonUpSnap(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingFromDock) return;
            _isDraggingFromDock = false;
            IslandBorder.ReleaseMouseCapture();
            IslandBorder.MouseMove -= IslandBorder_MouseMoveDrag;
            IslandBorder.MouseLeftButtonUp -= IslandBorder_MouseLeftButtonUpSnap;
        }

        /// <summary>
        /// Step 4: After a free drag ends, check if the island is close enough to the top bezel.
        /// If Top &lt; 40px and AutoSnapToTop is enabled, animate a spring snap back to Top=0.
        /// </summary>
        private void TrySnapBackToBezel()
        {
            if (!(_settingsService.Settings.AutoSnapToTop)) return;

            const double SnapZone = 40.0;
            if (Top < SnapZone)
            {
                _isDockedToTop = true;
                UpdateDockMargin();
                ApplyCurrentCornerRadius();
                // Spring snap animation back to Top=0
                var snapAnim = new DoubleAnimation
                {
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(280),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                BeginAnimation(TopProperty, snapAnim);
            }
        }

        /// <summary>
        /// Step 5/6: Create and show the Side Taskbar dock window.
        /// </summary>
        private void ShowSideTaskbar()
        {
            if (_sideTaskbarWindow == null)
            {
                _sideTaskbarWindow = new Views.SideTaskbarWindow(_settingsService);
                _sideTaskbarWindow.Closed += (_, _) => _sideTaskbarWindow = null;
                _sideTaskbarWindow.Show();
            }
            else
            {
                _sideTaskbarWindow.Show();
                _sideTaskbarWindow.Activate();
            }
        }

        /// <summary>
        /// Step 5/6: Close and dispose the Side Taskbar dock window.
        /// </summary>
        private void HideSideTaskbar()
        {
            if (_sideTaskbarWindow != null)
            {
                _sideTaskbarWindow.Close();
                _sideTaskbarWindow = null;
                MemoryHelper.TrimWorkingSet();
            }
        }

        private void ShowDesktopFrame()
        {
            if (_desktopFrameWindow == null)
            {
                _desktopFrameWindow = new Views.DesktopFrameWindow();
                _desktopFrameWindow.Closed += (_, _) => _desktopFrameWindow = null;
                _desktopFrameWindow.Show();
                WindowHelper.MakeTopmost(_desktopFrameWindow);
            }
            else
            {
                _desktopFrameWindow.Show();
                WindowHelper.MakeTopmost(_desktopFrameWindow);
            }
        }

        private void HideDesktopFrame()
        {
            if (_desktopFrameWindow != null)
            {
                _desktopFrameWindow.Close();
                _desktopFrameWindow = null;
                MemoryHelper.TrimWorkingSet();
            }
        }

        private void IslandBorder_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Direct system audio volume control with real-time HUD feedback
            if (e.Delta > 0)
            {
                _systemHudService.Audio.StepUp();
            }
            else if (e.Delta < 0)
            {
                _systemHudService.Audio.StepDown();
            }
            e.Handled = true;
        }

        private void ShowHud(HudNotificationEventArgs e)
        {
            _isShowingHud = true;

            // Configure HUD visuals based on notification type
            switch (e.Type)
            {
                case HudType.Volume:
                    if (e.IsMuted)
                        HudIcon.Data = (Geometry)FindResource("SpeakerMuteIconGeometry");
                    else if (e.ValuePercent <= 33)
                        HudIcon.Data = (Geometry)FindResource("SpeakerLowIconGeometry");
                    else if (e.ValuePercent <= 66)
                        HudIcon.Data = (Geometry)FindResource("SpeakerMediumIconGeometry");
                    else
                        HudIcon.Data = (Geometry)FindResource("SpeakerHighIconGeometry");

                    HudBarContainer.Visibility = Visibility.Visible;
                    HudSubtitleText.Visibility = Visibility.Collapsed;
                    HudProgressFill.Width = Math.Max(0, (e.ValuePercent / 100.0) * 110.0);
                    HudValueText.Text = e.Title;
                    break;

                case HudType.Brightness:
                    HudIcon.Data = (Geometry)FindResource("BrightnessIconGeometry");
                    HudBarContainer.Visibility = Visibility.Visible;
                    HudSubtitleText.Visibility = Visibility.Collapsed;
                    HudProgressFill.Width = Math.Max(0, (e.ValuePercent / 100.0) * 110.0);
                    HudValueText.Text = e.Title;
                    break;

                case HudType.BatteryCharging:
                    HudIcon.Data = (Geometry)FindResource("BatteryChargingIconGeometry");
                    HudBarContainer.Visibility = Visibility.Collapsed;
                    HudSubtitleText.Visibility = Visibility.Visible;
                    HudSubtitleText.Text = e.Subtitle;
                    HudValueText.Text = e.Title;
                    break;

                case HudType.BatteryUnplugged:
                case HudType.BatteryLow:
                    HudIcon.Data = (Geometry)FindResource("BatteryNormalIconGeometry");
                    HudBarContainer.Visibility = Visibility.Collapsed;
                    HudSubtitleText.Visibility = Visibility.Visible;
                    HudSubtitleText.Text = e.Subtitle;
                    HudValueText.Text = e.Title;
                    break;

                case HudType.CapsLock:
                    HudIcon.Data = (Geometry)FindResource("CapsLockIconGeometry");
                    HudBarContainer.Visibility = Visibility.Collapsed;
                    HudSubtitleText.Visibility = Visibility.Visible;
                    HudSubtitleText.Text = e.Subtitle;
                    HudValueText.Text = e.Title;
                    break;
            }

            // Morph pill to HUD size (236 x 36 px)
            double targetWidth = 236;
            double targetHeight = 36;
            double targetRadius = 18;
            var duration = TimeSpan.FromMilliseconds(240);
            var easing = new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut };

            double currentWidth = IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : targetWidth;
            double currentHeight = IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : targetHeight;

            IslandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = easing });
            IslandBorder.BeginAnimation(HeightProperty, new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = easing });
            var hudCornerRadiusAnim = new CornerRadiusAnimation
            {
                From = IslandBorder.CornerRadius,
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);

            IslandShadow.BeginAnimation(WidthProperty, new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing });
            IslandShadow.BeginAnimation(HeightProperty, new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing });

            IdleView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Collapsed;
            HudView.Visibility = Visibility.Visible;

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160));
            HudView.BeginAnimation(OpacityProperty, fadeAnim);

            _hudTimer.Stop();
            _hudTimer.Interval = e.Duration;
            _hudTimer.Start();
        }

        private void HudTimer_Tick(object? sender, EventArgs e)
        {
            _hudTimer.Stop();
            _isShowingHud = false;

            var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) =>
            {
                HudView.Visibility = Visibility.Collapsed;
                UpdateViewState();
            };
            HudView.BeginAnimation(OpacityProperty, fadeOut);
        }

        private bool _isCommittingSeek = false;

        private async Task CommitSeekAsync(double percentage)
        {
            if (_isCommittingSeek) return;
            _isCommittingSeek = true;
            try
            {
                await _viewModel.SeekToPercentageAsync(percentage);
                // Allow media subsystem to synchronize the sought position before releasing seek lock
                await Task.Delay(400);
            }
            finally
            {
                _viewModel.IsSeeking = false;
                _isCommittingSeek = false;
            }
        }

        private void TrackSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _viewModel.IsSeeking = true;
            _collapseTimer.Stop();
            if (TrackSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(TrackSlider);
                double ratio = Math.Clamp(pt.X / TrackSlider.ActualWidth, 0.0, 1.0);
                TrackSlider.Value = TrackSlider.Minimum + ratio * (TrackSlider.Maximum - TrackSlider.Minimum);
            }
            TrackSlider.CaptureMouse();
            e.Handled = true;
        }

        private void TrackSlider_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (TrackSlider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed && _viewModel.IsSeeking && TrackSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(TrackSlider);
                double ratio = Math.Clamp(pt.X / TrackSlider.ActualWidth, 0.0, 1.0);
                TrackSlider.Value = TrackSlider.Minimum + ratio * (TrackSlider.Maximum - TrackSlider.Minimum);
                e.Handled = true;
            }
        }

        private void TrackSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (TrackSlider.IsMouseCaptured)
            {
                TrackSlider.ReleaseMouseCapture();
            }
            if (_viewModel.IsSeeking)
            {
                double targetVal = TrackSlider.Value;
                _ = CommitSeekAsync(targetVal);
                e.Handled = true;
            }
        }

        private void TrackSlider_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_viewModel.IsSeeking && !_isCommittingSeek)
            {
                _ = CommitSeekAsync(TrackSlider.Value);
            }
        }

        private void OpenSpotify_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.OpenActiveMediaAppCommand.Execute(null);
        }

        private void SettingsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            OpenSettings();
        }

        private void ResetPosition_Click(object sender, RoutedEventArgs e)
        {
            WindowHelper.CenterTop(this, this.Width, 0);
        }

        private void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            StartupMenuItem.IsChecked = StartupHelper.IsRunOnStartupEnabled();
            LockPositionMenuItem.IsChecked = _settingsService.Settings.IsPositionLocked;
        }

        private void LockPositionMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var settings = _settingsService.Settings;
            settings.IsPositionLocked = LockPositionMenuItem.IsChecked;
            _settingsService.Save(settings);
        }

        private void ToggleLockPosition()
        {
            var settings = _settingsService.Settings;
            settings.IsPositionLocked = !settings.IsPositionLocked;
            _settingsService.Save(settings);
        }

        private void StartupMenuItem_Click(object sender, RoutedEventArgs e)
        {
            StartupHelper.SetRunOnStartup(StartupMenuItem.IsChecked);
        }
        public static readonly DependencyProperty AnimatedVerticalOffsetProperty = DependencyProperty.RegisterAttached(
            "AnimatedVerticalOffset",
            typeof(double),
            typeof(MainWindow),
            new FrameworkPropertyMetadata(0.0, OnAnimatedVerticalOffsetChanged));

        public static double GetAnimatedVerticalOffset(DependencyObject obj) => (double)obj.GetValue(AnimatedVerticalOffsetProperty);
        public static void SetAnimatedVerticalOffset(DependencyObject obj, double value) => obj.SetValue(AnimatedVerticalOffsetProperty, value);

        private static void OnAnimatedVerticalOffsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ScrollViewer sv)
            {
                sv.ScrollToVerticalOffset((double)e.NewValue);
            }
        }

        private Border? _previousActiveBorder;

        private void ResetLyricsScroll()
        {
            if (LyricsScrollViewer == null) return;

            LyricsScrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, null);
            SetAnimatedVerticalOffset(LyricsScrollViewer, 0);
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

        private void AnimateActiveLyricTransition(FrameworkElement container)
        {
            Border? currentBorder = container as Border;
            if (currentBorder == null && VisualTreeHelper.GetChildrenCount(container) > 0)
            {
                currentBorder = VisualTreeHelper.GetChild(container, 0) as Border;
            }

            if (currentBorder == null) return;

            bool isLowMemory = _settingsService?.Settings?.IsLowMemoryMode ?? false;

            // In Low Memory Mode: zero animation clocks for ultra-low RAM usage
            if (isLowMemory)
            {
                if (_previousActiveBorder != null && _previousActiveBorder != currentBorder)
                {
                    ResetLineAnimation(_previousActiveBorder);
                }
                _previousActiveBorder = currentBorder;
                return;
            }

            // Animate previous active line out: smooth scale down to 1.0 and fade to 0.38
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

            // Animate current active line in: gentle spring zoom to 1.05 and crisp fade in to 1.0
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

        private void ScrollToActiveLyric()
        {
            if (!_viewModel.IsLyricsModeActive || LyricsItemsControl == null || LyricsScrollViewer == null) return;

            int activeIdx = _viewModel.ActiveLyricIndex;
            if (activeIdx < 0)
            {
                ResetLyricsScroll();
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
                        var point = transform.Transform(new System.Windows.Point(0, 0));
                        itemTop = point.Y;
                        itemHeight = container.ActualHeight > 0 ? container.ActualHeight : 32;

                        // Smart Direct-Target Animation (runs on 2 items only, never 100+ items)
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
                        LyricsScrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, null);
                        SetAnimatedVerticalOffset(LyricsScrollViewer, targetOffset);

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
                            LyricsScrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, scrollAnim);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Lyrics] Scroll error: {ex.Message}");
                }
            }, DispatcherPriority.Background);
        }

        private async void LyricLine_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement elem && elem.DataContext is LyricLine line)
            {
                await _viewModel.SeekToTimestampAsync(line.Timestamp);
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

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

        private const int SRCCOPY = 0x00CC0020;

        private void UpdateDesktopBackdrop()
        {
            if (_isCapturingBackdrop) return;

            // In Low Memory Mode: bypass all GDI bitmap captures & GPU blur buffers
            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                if (DesktopBackdropImage.Source != null)
                {
                    DesktopBackdropImage.Source = null;
                }
                return;
            }

            var frostVis = TryFindResource("IslandGlassFrostVisibility");
            if (frostVis is not Visibility vis || vis != Visibility.Visible)
            {
                if (DesktopBackdropImage.Source != null)
                {
                    DesktopBackdropImage.Source = null;
                }
                return;
            }

            if (!IsLoaded || ActualWidth <= 0 || ActualHeight <= 0 || IslandBorder.ActualWidth <= 0 || IslandBorder.ActualHeight <= 0)
                return;

            _isCapturingBackdrop = true;

            try
            {
                Point screenPos = IslandBorder.PointToScreen(new Point(0, 0));
                int x = Math.Max(0, (int)screenPos.X);
                int y = Math.Max(0, (int)screenPos.Y);
                int srcW = Math.Max(1, (int)IslandBorder.ActualWidth);
                int srcH = Math.Max(1, (int)IslandBorder.ActualHeight);

                // Downscale capture 2x to reduce unmanaged bitmap size & GPU ping-pong buffers by 75%
                const int scale = 2;
                int targetW = Math.Max(1, srcW / scale);
                int targetH = Math.Max(1, srcH / scale);

                IntPtr hdcSrc = GetDC(IntPtr.Zero);
                if (hdcSrc == IntPtr.Zero) return;

                IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, targetW, targetH);
                IntPtr hOld = SelectObject(hdcDest, hBitmap);

                SetStretchBltMode(hdcDest, 3); // COLORONCOLOR
                StretchBlt(hdcDest, 0, 0, targetW, targetH, hdcSrc, x, y, srcW, srcH, SRCCOPY);

                SelectObject(hdcDest, hOld);
                DeleteDC(hdcDest);
                ReleaseDC(IntPtr.Zero, hdcSrc);

                var bitmapSource = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bitmapSource.Freeze();
                DeleteObject(hBitmap);

                DesktopBackdropImage.Source = bitmapSource;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Backdrop] Capture error: {ex.Message}");
            }
            finally
            {
                _isCapturingBackdrop = false;
            }
        }
    }
}
