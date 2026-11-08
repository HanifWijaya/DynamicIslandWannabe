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
        private readonly DispatcherTimer _fileTrayIdleTimer;
        private DateTime _lastFileTrayActivity = DateTime.UtcNow;
        private bool _isCapturingBackdrop;
        private SettingsWindow? _settingsWindow;

        private bool _isExpanded;
        private bool _isIdleHovered;
        private bool _isAutoHidden;
        private bool _isSoundWaveAnimating;
        private bool _isShowingHud;
        private bool _isShowingNotification;
        private bool _isTimesUpAnimating;
        private IslandState? _currentState;
        private string? _lastTrackTitle;
        private readonly DispatcherTimer _notificationTimer = new() { Interval = TimeSpan.FromSeconds(4.5) };

        private double _lastClipWidth = -1;
        private double _lastClipHeight = -1;
        private double _lastClipRadius = -1;
        private RectangleGeometry? _cachedOuterClipGeom;
        private RectangleGeometry? _cachedInnerClipGeom;
        private WriteableBitmap? _backdropWriteableBitmap;

        public MainWindow(IslandViewModel viewModel, ISettingsService? settingsService = null)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _settingsService = settingsService ?? new SettingsService();
            DataContext = _viewModel;

            _systemHudService = new SystemHudService(_viewModel.AudioService);
            _systemHudService.HudNotificationRequested += (_, e) => Dispatcher.InvokeAsync(() => ShowHud(e));

            _hudTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1800)
            };
            _hudTimer.Tick += HudTimer_Tick;
            _notificationTimer.Tick += NotificationTimer_Tick;

            _backdropTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(1.5)
            };
            _backdropTimer.Tick += (_, _) =>
            {
                if (!_isExpanded && !_viewModel.IsLyricsModeActive)
                {
                    UpdateDesktopBackdrop();
                }
            };
            _backdropTimer.Start();

            ThemeService.ThemeChanged += (_, preset) => Dispatcher.InvokeAsync(() =>
            {
                if (preset == ThemePreset.FrostedGlass || preset == ThemePreset.PureGlass)
                {
                    UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
                    if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                    UpdateDesktopBackdrop();
                }
                else
                {
                    _backdropTimer.Stop();
                    _backdropWriteableBitmap = null;
                    DesktopBackdropImage.Source = null;
                }
            });

            _trayIconService = new TrayIconService();
            _trayIconService.OpenSettingsRequested += (_, _) => Dispatcher.InvokeAsync(OpenSettings);
            _trayIconService.ShowIslandRequested += (_, _) => Dispatcher.InvokeAsync(ForceRevealIsland);
            _trayIconService.ResetPositionRequested += (_, _) => Dispatcher.InvokeAsync(() => WindowHelper.CenterTop(this, this.Width, 0));
            _trayIconService.ToggleLockPositionRequested += (_, _) => Dispatcher.InvokeAsync(ToggleLockPosition);
            _trayIconService.ToggleLockExpandRequested += (_, _) => Dispatcher.InvokeAsync(ToggleLockExpand);
            _trayIconService.ExitRequested += (_, _) => Dispatcher.InvokeAsync(() => Application.Current.Shutdown());
            _trayIconService.UpdateLockPositionState(_settingsService.Settings.IsPositionLocked);
            _trayIconService.UpdateLockExpandState(_settingsService.Settings.IsExpandLocked);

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

            _fileTrayIdleTimer = new DispatcherTimer();
            _fileTrayIdleTimer.Tick += FileTrayIdleTimer_Tick;

            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            _settingsService.SettingsChanged += (_, s) => Dispatcher.InvokeAsync(() =>
            {
                _trayIconService.UpdateLockPositionState(s.IsPositionLocked);
                _trayIconService.UpdateLockExpandState(s.IsExpandLocked);
                UpdateViewState();
                UpdateSoundWaveState();
                UpdateDesktopBackdrop();
                VisibilityCheckTimer_Tick(null, EventArgs.Empty);

                if (_viewModel.IsFileTrayActive)
                {
                    ResetFileTrayIdleTimer();
                }

                if (s.IsLowMemoryMode)
                {
                    _backdropTimer.Stop();
                    _backdropWriteableBitmap = null;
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
            });
            InitializeLauncherFeatures();
            Closed += MainWindow_Closed;
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _backdropTimer?.Stop();
            _notificationTimer?.Stop();
            _systemHudService?.Dispose();
            _trayIconService?.Dispose();
            _backdropWriteableBitmap = null;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.SetToolWindow(this);
            WindowHelper.CenterTop(this, this.Width, 0);
            WindowHelper.MakeTopmost(this);

            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

            IslandBorder.SizeChanged += (_, args) =>
            {
                UpdateIslandClip(args.NewSize.Width, args.NewSize.Height, IslandBorder.CornerRadius.TopLeft);
            };

            _visibilityCheckTimer.Start();
            UpdateViewState();
            UpdateSoundWaveState();
            Dispatcher.InvokeAsync(UpdateDesktopBackdrop, DispatcherPriority.Background);

            if (_settingsService?.Settings?.IsLowMemoryMode ?? false)
            {
                _backdropTimer.Stop();
                DesktopBackdropImage.Source = null;
                StopSoundWaveAnimation();
                MemoryHelper.TrimWorkingSet();
            }
            else
            {
                MemoryHelper.TrimMemoryAsync(1200);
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
                e.PropertyName == nameof(IslandViewModel.IsFileTrayActive) ||
                e.PropertyName == nameof(IslandViewModel.IsPomodoroViewActive) ||
                e.PropertyName == nameof(IslandViewModel.IsIdleViewModeActive) ||
                e.PropertyName == nameof(IslandViewModel.CurrentIdleWidget))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (e.PropertyName == nameof(IslandViewModel.CurrentViewMode))
                    {
                        if (_viewModel.CurrentViewMode == ActiveViewMode.NowPlaying)
                        {
                            _isExpanded = true;
                            _isIdleHovered = false;
                        }
                        else if (_viewModel.CurrentViewMode == ActiveViewMode.Idle)
                        {
                            _isExpanded = false;
                            _isIdleHovered = false;
                        }
                        else if (_viewModel.CurrentViewMode == ActiveViewMode.FileTray ||
                                 _viewModel.CurrentViewMode == ActiveViewMode.Schedule ||
                                 _viewModel.CurrentViewMode == ActiveViewMode.LauncherTray)
                        {
                            _isExpanded = true;
                            _isIdleHovered = false;
                        }
                        else if (_viewModel.CurrentViewMode == ActiveViewMode.Pomodoro)
                        {
                            _isExpanded = _viewModel.TimerService.IsActive || _settingsService.Settings.IsExpandLocked;
                            _isIdleHovered = false;
                        }
                        else if (_viewModel.CurrentViewMode == ActiveViewMode.Auto)
                        {
                            _isExpanded = false;
                            _isIdleHovered = false;
                        }
                    }
                    else if (e.PropertyName == nameof(IslandViewModel.CurrentState))
                    {
                        if (_viewModel.CurrentState == IslandState.Idle)
                        {
                            _isExpanded = false;
                            if (!IslandBorder.IsMouseOver && !HomeDockBar.IsMouseOver)
                            {
                                _isIdleHovered = false;
                            }
                        }
                    }
                    else if (e.PropertyName == nameof(IslandViewModel.HasActiveTrack))
                    {
                        if (!_viewModel.HasActiveTrack && !_viewModel.IsIdleViewModeActive)
                        {
                            _isExpanded = false;
                            if (!IslandBorder.IsMouseOver && !HomeDockBar.IsMouseOver)
                            {
                                _isIdleHovered = false;
                            }
                        }
                    }
                    UpdateViewState();
                    MemoryHelper.TrimMemoryAsync(250);
                });
            }
            else if (e.PropertyName == nameof(IslandViewModel.IsNotificationActive))
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (_viewModel.IsNotificationActive)
                    {
                        ShowNotificationBanner();
                    }
                    else
                    {
                        HideNotificationBanner();
                    }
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

            double compactWidth = _viewModel.IsDualActive ? 338 : 270;
            double peekWidth = Math.Max(320, compactWidth + 20);

            // Briefly expand pill width with a subtle green border glow
            var springEase = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
            var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : compactWidth, peekWidth, TimeSpan.FromMilliseconds(350))
            {
                EasingFunction = springEase
            };
            IslandBorder.BeginAnimation(WidthProperty, widthAnim);

            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : compactWidth, peekWidth, TimeSpan.FromMilliseconds(350))
            {
                EasingFunction = springEase
            };
            IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);

            if (IslandBorder.BorderBrush is SolidColorBrush)
            {
                var glowAnim = new ColorAnimation(
                    Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF),
                    Color.FromArgb(0x70, 0x1D, 0xB9, 0x54),
                    new Duration(TimeSpan.FromMilliseconds(300)))
                {
                    AutoReverse = true
                };
                IslandBorder.BorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, glowAnim);
            }

            _peekTimer.Start();
        }

        private void PeekTimer_Tick(object? sender, EventArgs e)
        {
            _peekTimer.Stop();

            // Return smoothly to compact size if user hasn't hovered
            if (!_isExpanded && _viewModel.HasActiveTrack)
            {
                double compactWidth = _viewModel.IsDualActive ? 338 : 270;
                var cubicEase = new CubicEase { EasingMode = EasingMode.EaseInOut };
                var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth, compactWidth, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = cubicEase
                };
                IslandBorder.BeginAnimation(WidthProperty, widthAnim);

                var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : compactWidth + 20, compactWidth, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = cubicEase
                };
                IslandShadow.BeginAnimation(WidthProperty, shadowWidthAnim);
            }
        }

        private void VisibilityCheckTimer_Tick(object? sender, EventArgs e)
        {
            // If Settings Window is open and visible, always keep island visible and never auto-hide
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                if (_isAutoHidden)
                {
                    _isAutoHidden = false;
                    Visibility = Visibility.Visible;
                    Opacity = 1.0;
                }
                return;
            }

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
            }
            else if (!shouldHide && _isAutoHidden)
            {
                _isAutoHidden = false;
                Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250));
                BeginAnimation(OpacityProperty, fadeIn);
                UpdateSoundWaveState();
            }
        }

        private void AnimateIdleHover(bool isHovered)
        {
            if (_viewModel.HasActiveTrack && !_viewModel.IsIdleViewModeActive) return;
            if (isHovered)
            {
                _isExpanded = false;
            }
            _isIdleHovered = isHovered;
            _currentState = isHovered ? null : IslandState.Idle;

            // Ensure IdleView is visible and all conflicting views are strictly collapsed
            IdleView.Visibility = Visibility.Visible;
            IdleView.Opacity = 1.0;
            LauncherTrayView.Visibility = Visibility.Collapsed;
            LauncherTrayView.Opacity = 0.0;
            FileTrayView.Visibility = Visibility.Collapsed;
            ScheduleView.Visibility = Visibility.Collapsed;
            FileTrayView.Opacity = 0.0;
            ScheduleView.Visibility = Visibility.Collapsed;
            ScheduleView.Opacity = 0.0;
            DropZoneView.Visibility = Visibility.Collapsed;
            DropZoneView.Opacity = 0.0;
            CompactView.Visibility = Visibility.Collapsed;
            CompactView.Opacity = 0.0;
            ExpandedView.Visibility = Visibility.Collapsed;
            ExpandedView.Opacity = 0.0;
            PomodoroView.Visibility = Visibility.Collapsed;
            PomodoroView.Opacity = 0.0;
            PomodoroExpandedView.Visibility = Visibility.Collapsed;
            PomodoroExpandedView.Opacity = 0.0;
            HudView.Visibility = Visibility.Collapsed;
            NotificationBannerView.Visibility = Visibility.Collapsed;

            bool is24H = _settingsService?.Settings?.Use24HourClock ?? true;
            double normalWidth;
            if (_viewModel.IsDualActive)
            {
                normalWidth = _viewModel.CurrentIdleWidget switch
                {
                    IdleWidgetType.SystemPerformance => 195,
                    IdleWidgetType.Weather => 185,
                    IdleWidgetType.CalendarDate => (is24H ? 190 : 210),
                    _ => (is24H ? 165 : 205)
                };
            }
            else
            {
                normalWidth = _viewModel.CurrentIdleWidget switch
                {
                    IdleWidgetType.SystemPerformance => 140,
                    IdleWidgetType.Weather => 130,
                    IdleWidgetType.CalendarDate => 150,
                    _ => (is24H ? 88 : 132)
                };
            }
            double targetWidth = isHovered ? (is24H ? 250 : 275) : normalWidth;
            double targetHeight = isHovered ? 34 : (_viewModel.IsDualActive ? 32 : 30);
            double targetRadius = isHovered ? 17 : (_viewModel.IsDualActive ? 16 : 15);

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
                IslandShadow.BeginAnimation(Border.CornerRadiusProperty, null);

                IslandBorder.Width = targetWidth;
                IslandBorder.Height = targetHeight;
                IslandBorder.CornerRadius = new CornerRadius(targetRadius);
                BackdropMaskBorder.CornerRadius = new CornerRadius(targetRadius);
                GlassSheenOverlay.CornerRadius = new CornerRadius(targetRadius);
                GlassFrostOverlay.CornerRadius = new CornerRadius(targetRadius);
                IslandShadow.Width = targetWidth;
                IslandShadow.Height = targetHeight;
                IslandShadow.CornerRadius = new CornerRadius(targetRadius);
                UpdateIslandClip(targetWidth, targetHeight, targetRadius);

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
            double currentHeight = IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : 30;
            var currentRadius = IslandBorder.CornerRadius;

            var widthAnim = new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = easing };
            var heightAnim = new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = easing };
            var radiusAnim = new CornerRadiusAnimation
            {
                From = currentRadius,
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing };
            var shadowHeightAnim = new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing };

            radiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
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
            IslandShadow.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            // Cleanly reset any active animations on normal/hover views to prevent animation collisions
            IdleNormalView.BeginAnimation(OpacityProperty, null);
            IdleHoverView.BeginAnimation(OpacityProperty, null);

            if (isHovered)
            {
                HomeDockBar.Visibility = Visibility.Visible;
                var dockFadeIn = new DoubleAnimation(HomeDockBar.Opacity, 0.90, TimeSpan.FromMilliseconds(240));
                HomeDockBar.BeginAnimation(OpacityProperty, dockFadeIn);

                IdleHoverView.Visibility = Visibility.Visible;
                IdleNormalView.Visibility = Visibility.Visible;

                var fadeOut = new DoubleAnimation(IdleNormalView.Opacity, 0.0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (_isIdleHovered) IdleNormalView.Visibility = Visibility.Collapsed;
                };
                var fadeIn = new DoubleAnimation(IdleHoverView.Opacity, 1.0, TimeSpan.FromMilliseconds(240))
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
                IdleHoverView.Visibility = Visibility.Visible;

                var fadeOut = new DoubleAnimation(IdleHoverView.Opacity, 0.0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (!_isIdleHovered) IdleHoverView.Visibility = Visibility.Collapsed;
                };
                var fadeIn = new DoubleAnimation(IdleNormalView.Opacity, 1.0, TimeSpan.FromMilliseconds(220))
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

            var vm = new SettingsViewModel(_settingsService, _viewModel.NotificationService, _viewModel.ScheduleService, _viewModel.GoogleAuthService, _viewModel.GoogleApiService);
            _settingsWindow = new SettingsWindow(vm)
            {
                Owner = this
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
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
            if (_isShowingHud || _isShowingNotification) return;

            if (_viewModel.IsFileTrayActive)
            {
                AnimateToState(IslandState.FileTray);
            }
            else if (_viewModel.IsScheduleActive)
            {
                AnimateToState(IslandState.Schedule);
            }
            else if (_viewModel.IsLauncherTrayActive)
            {
                AnimateToState(IslandState.LauncherTray);
            }
            else if (_viewModel.IsIdleViewModeActive)
            {
                if (_currentState == IslandState.Idle && _isIdleHovered)
                {
                    return;
                }
                _isExpanded = false;
                _isIdleHovered = false;
                AnimateToState(IslandState.Idle);
            }
            else if (_viewModel.IsPomodoroViewActive)
            {
                AnimateToState((_isExpanded || _settingsService.Settings.IsExpandLocked) ? IslandState.PomodoroExpanded : IslandState.Pomodoro);
            }
            else if ((_isExpanded || _settingsService.Settings.IsExpandLocked) && _viewModel.HasActiveTrack)
            {
                _isExpanded = true;
                AnimateToState(IslandState.Expanded);
            }
            else if (_viewModel.HasActiveTrack)
            {
                AnimateToState(IslandState.Compact);
            }
            else
            {
                if (_currentState == IslandState.Idle && _isIdleHovered)
                {
                    return;
                }
                _isExpanded = false;
                _isIdleHovered = false;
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
                               targetState == IslandState.LauncherTray ||
                               targetState == IslandState.FileTray ||
                               targetState == IslandState.Schedule;

            switch (targetState)
            {
                case IslandState.Schedule:
                    targetWidth = 510;
                    targetHeight = 250;
                    targetRadius = 26;
                    break;

                case IslandState.FileTray:
                    targetWidth = 420;
                    targetHeight = 185;
                    targetRadius = 26;
                    break;

                case IslandState.LauncherTray:
                    targetWidth = 490;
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
                    bool is24H = _settingsService?.Settings?.Use24HourClock ?? true;
                    if (_viewModel.IsDualActive)
                    {
                        targetWidth = _viewModel.CurrentIdleWidget switch
                        {
                            IdleWidgetType.SystemPerformance => 195,
                            IdleWidgetType.Weather => 185,
                            IdleWidgetType.CalendarDate => (is24H ? 190 : 210),
                            _ => (is24H ? 165 : 205)
                        };
                        targetHeight = 32;
                        targetRadius = 16;
                    }
                    else
                    {
                        targetWidth = _viewModel.CurrentIdleWidget switch
                        {
                            IdleWidgetType.SystemPerformance => 140,
                            IdleWidgetType.Weather => 130,
                            IdleWidgetType.CalendarDate => 150,
                            _ => (is24H ? 88 : 132)
                        };
                        targetHeight = 30;
                        targetRadius = 15;
                    }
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
                        targetHeight = 210;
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

            // Floating Home Dock Bar: Visible during expand mode (Expanded, PomodoroExpanded, LauncherTray, FileTray) or idle hover
            bool isExpandMode = targetState == IslandState.Expanded || 
                               targetState == IslandState.PomodoroExpanded || 
                               targetState == IslandState.LauncherTray ||
                               targetState == IslandState.FileTray ||
                               targetState == IslandState.Schedule ||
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
                IslandShadow.BeginAnimation(Border.CornerRadiusProperty, null);

                IslandBorder.Width = targetWidth;
                IslandBorder.Height = targetHeight;
                IslandBorder.CornerRadius = new CornerRadius(targetRadius);
                BackdropMaskBorder.CornerRadius = new CornerRadius(targetRadius);
                GlassSheenOverlay.CornerRadius = new CornerRadius(targetRadius);
                GlassFrostOverlay.CornerRadius = new CornerRadius(targetRadius);

                IslandShadow.Width = targetWidth;
                IslandShadow.Height = targetHeight;
                IslandShadow.CornerRadius = new CornerRadius(targetRadius);
                UpdateIslandClip(targetWidth, targetHeight, targetRadius);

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
                FileTrayView.BeginAnimation(OpacityProperty, null);
                ScheduleView.BeginAnimation(OpacityProperty, null);
                DropZoneView.BeginAnimation(OpacityProperty, null);

                HudView.Visibility = Visibility.Collapsed;
                NotificationBannerView.Visibility = Visibility.Collapsed;
                DropZoneView.Visibility = Visibility.Collapsed;
                IdleView.Visibility = targetState == IslandState.Idle ? Visibility.Visible : Visibility.Collapsed;
                CompactView.Visibility = targetState == IslandState.Compact ? Visibility.Visible : Visibility.Collapsed;
                ExpandedView.Visibility = targetState == IslandState.Expanded ? Visibility.Visible : Visibility.Collapsed;
                PomodoroView.Visibility = targetState == IslandState.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
                PomodoroExpandedView.Visibility = targetState == IslandState.PomodoroExpanded ? Visibility.Visible : Visibility.Collapsed;
                LauncherTrayView.Visibility = targetState == IslandState.LauncherTray ? Visibility.Visible : Visibility.Collapsed;
                FileTrayView.Visibility = targetState == IslandState.FileTray ? Visibility.Visible : Visibility.Collapsed;
                ScheduleView.Visibility = targetState == IslandState.Schedule ? Visibility.Visible : Visibility.Collapsed;

                if (targetState == IslandState.Idle)
                {
                    IdleNormalView.Visibility = Visibility.Visible;
                    IdleNormalView.Opacity = 1.0;
                    IdleHoverView.Visibility = Visibility.Collapsed;
                    IdleHoverView.Opacity = 0.0;
                }
                else if (targetState == IslandState.Expanded)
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
                else if (targetState == IslandState.FileTray)
                {
                    FileTrayView.Opacity = 1.0;
                }
                else if (targetState == IslandState.Schedule)
                {
                    ScheduleView.Opacity = 1.0;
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
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            var shadowWidthAnim = new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing };
            var shadowHeightAnim = new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing };

            radiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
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
            IslandShadow.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            // 4. Content Morphing & Scale bloom
            HudView.Visibility = Visibility.Collapsed;
            NotificationBannerView.Visibility = Visibility.Collapsed;
            DropZoneView.Visibility = Visibility.Collapsed;

            IdleView.Visibility = targetState == IslandState.Idle ? Visibility.Visible : Visibility.Collapsed;
            CompactView.Visibility = targetState == IslandState.Compact ? Visibility.Visible : Visibility.Collapsed;
            ExpandedView.Visibility = targetState == IslandState.Expanded ? Visibility.Visible : Visibility.Collapsed;
            PomodoroView.Visibility = targetState == IslandState.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
            PomodoroExpandedView.Visibility = targetState == IslandState.PomodoroExpanded ? Visibility.Visible : Visibility.Collapsed;
            LauncherTrayView.Visibility = targetState == IslandState.LauncherTray ? Visibility.Visible : Visibility.Collapsed;
            FileTrayView.Visibility = targetState == IslandState.FileTray ? Visibility.Visible : Visibility.Collapsed;
            ScheduleView.Visibility = targetState == IslandState.Schedule ? Visibility.Visible : Visibility.Collapsed;

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            if (targetState == IslandState.FileTray)
            {
                _lastFileTrayActivity = DateTime.UtcNow;
                ResetFileTrayIdleTimer();
            }
            else
            {
                _fileTrayIdleTimer.Stop();
            }

            if (targetState == IslandState.FileTray)
            {
                FileTrayView.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (targetState == IslandState.Schedule)
            {
                ScheduleView.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (targetState == IslandState.LauncherTray)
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
                ScheduleView.BeginAnimation(OpacityProperty, null);
                ScheduleView.Visibility = Visibility.Collapsed;
                ScheduleView.Opacity = 0.0;
                FileTrayView.BeginAnimation(OpacityProperty, null);
                FileTrayView.Visibility = Visibility.Collapsed;
                FileTrayView.Opacity = 0.0;
                LauncherTrayView.BeginAnimation(OpacityProperty, null);
                LauncherTrayView.Visibility = Visibility.Collapsed;
                LauncherTrayView.Opacity = 0.0;

                HomeDockBar.BeginAnimation(OpacityProperty, null);
                HomeDockBar.Visibility = Visibility.Collapsed;
                HomeDockBar.Opacity = 0.0;

                IdleNormalView.BeginAnimation(OpacityProperty, null);
                IdleHoverView.BeginAnimation(OpacityProperty, null);
                IdleNormalView.Visibility = Visibility.Visible;
                IdleNormalView.Opacity = 1.0;
                IdleHoverView.Visibility = Visibility.Collapsed;
                IdleHoverView.Opacity = 0.0;
                IdleView.BeginAnimation(OpacityProperty, fadeAnim);
            }
        }

        private void IslandBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();

            if (_isShowingNotification)
            {
                _notificationTimer.Stop(); // Pause dismissal while reading notification
                return;
            }

            if (_viewModel.IsFileTrayActive)
            {
                ResetFileTrayIdleTimer();
                return;
            }

            if (_viewModel.IsLauncherTrayActive || _viewModel.IsScheduleActive)
            {
                return;
            }

            if (_viewModel.IsIdleViewModeActive)
            {
                _isExpanded = false;
                _isIdleHovered = true;
                AnimateIdleHover(true);
            }
            else if (_viewModel.IsPomodoroViewActive)
            {
                if (!_isExpanded)
                {
                    _isExpanded = true;
                    AnimateToState(IslandState.PomodoroExpanded);
                }
            }
            else if (_viewModel.HasActiveTrack)
            {
                if (!_isExpanded)
                {
                    _isExpanded = true;
                    _viewModel.ExpandCommand.Execute(null);
                    AnimateToState(IslandState.Expanded);
                }
            }
            else
            {
                _isExpanded = false;
                _isIdleHovered = true;
                AnimateIdleHover(true);
            }
        }

        private void IslandBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_isShowingNotification)
            {
                _notificationTimer.Stop();
                _notificationTimer.Interval = TimeSpan.FromSeconds(2.5); // Resume with 2.5s remaining
                _notificationTimer.Start();
                return;
            }

            if (_viewModel.IsFileTrayActive)
            {
                ResetFileTrayIdleTimer();
                return;
            }

            if (_viewModel.IsLauncherTrayActive || _viewModel.IsScheduleActive)
            {
                return;
            }

            if (_isExpanded && !_viewModel.IsSeeking && !_viewModel.IsDraggingVolume && !_isDraggingOut)
            {
                if (!_settingsService.Settings.IsExpandLocked)
                {
                    _collapseTimer.Stop();
                    _collapseTimer.Start();
                }
            }
            else if ((_viewModel.IsIdleViewModeActive || !_viewModel.HasActiveTrack) && _isIdleHovered)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void IslandBorder_MouseMove(object sender, MouseEventArgs e)
        {
            if ((_viewModel.IsIdleViewModeActive || !_viewModel.HasActiveTrack) && !_viewModel.IsPomodoroViewActive && !_viewModel.IsLauncherTrayActive && !_viewModel.IsFileTrayActive && !_viewModel.IsScheduleActive)
            {
                if (!_isIdleHovered)
                {
                    _collapseTimer.Stop();
                    _isExpanded = false;
                    _isIdleHovered = true;
                    AnimateIdleHover(true);
                }
            }
        }

        private void CollapseTimer_Tick(object? sender, EventArgs e)
        {
            _collapseTimer.Stop();

            if (_settingsService.Settings.IsExpandLocked)
            {
                return;
            }

            if (!IslandBorder.IsMouseOver && !HomeDockBar.IsMouseOver)
            {
                if (_viewModel.IsFileTrayActive)
                {
                    ResetFileTrayIdleTimer();
                    return;
                }

                if (_viewModel.IsLauncherTrayActive || _viewModel.IsScheduleActive)
                {
                    return;
                }

                if (_isExpanded && !_viewModel.IsSeeking && !_viewModel.IsDraggingVolume && !_isDraggingOut)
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
                if (element is Button ||
                    element is Slider ||
                    element is TextBox ||
                    element is System.Windows.Controls.Primitives.Thumb ||
                    element is ScrollViewer ||
                    element is System.Windows.Controls.Primitives.ToggleButton ||
                    element is CheckBox ||
                    element is RadioButton ||
                    element is ComboBox)
                {
                    return true;
                }

                if (element is FrameworkElement fe)
                {
                    if (fe.Name == "LauncherTrayView" ||
                        fe.Name == "LauncherSlotsGrid" ||
                        fe.Name == "FileTrayView" ||
                        fe.Name == "ScheduleView" ||
                        fe.Name == "HomeDockBar" ||
                        fe.Name == "NotificationBannerView" ||
                        fe.Name == "DropZoneView" ||
                        fe.Name == "IdleHoverView" ||
                        fe.Name == "DragAllButton" ||
                        fe.Name.StartsWith("LauncherSlot") ||
                        fe.Name.StartsWith("LauncherBadge") ||
                        fe.Name.StartsWith("LauncherIcon") ||
                        fe.Name.StartsWith("LauncherText") ||
                        fe.Name.EndsWith("Tile") ||
                        fe.Name.EndsWith("Button") ||
                        fe.Tag is FileTrayItem)
                    {
                        return true;
                    }

                    // Any element explicitly styled with a Hand cursor (excluding the root draggable island border)
                    if (fe.Cursor == Cursors.Hand && fe.Name != "IslandBorder")
                    {
                        return true;
                    }
                }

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
            if (!_settingsService.Settings.IsExpandLocked)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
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

        #region Launcher Carousel (Max 5 Features with Circular Seamless Looping)

        private class LauncherFeature
        {
            public string Title { get; set; } = "";
            public string ToolTip { get; set; } = "";
            public string BadgeBg { get; set; } = "#007AFF";
            public string? BadgeBorder { get; set; }
            public string IconGeometryKey { get; set; } = "";
            public string IconFill { get; set; } = "#FFFFFF";
            public double IconWidth { get; set; } = 24;
            public double IconHeight { get; set; } = 24;
            public Action ClickAction { get; set; } = () => { };
        }

        private List<LauncherFeature> _allFeatures = new();
        private int _launcherStartIndex = 0;
        private Point _carouselDragStart;
        private bool _isCarouselDragging = false;
        private bool _hasDraggedCarousel = false;

        private void InitializeLauncherFeatures()
        {
            _allFeatures = new List<LauncherFeature>
            {
                new LauncherFeature
                {
                    Title = "Standby",
                    ToolTip = "Mode Standby (Jam & Widget)",
                    BadgeBg = "#007AFF",
                    IconGeometryKey = "PomodoroClockIconGeometry",
                    IconFill = "#FFFFFF",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => IdleTile_Click(this, null!)
                },
                new LauncherFeature
                {
                    Title = "Now Playing",
                    ToolTip = "Now Playing (Pemutar Musik)",
                    BadgeBg = "#FA2D48",
                    IconGeometryKey = "GenericMusicIconGeometry",
                    IconFill = "#FFFFFF",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => NowPlayingTile_Click(this, null!)
                },
                new LauncherFeature
                {
                    Title = "Pomodoro",
                    ToolTip = "Mulai Pomodoro Focus Timer",
                    BadgeBg = "#1C1C1E",
                    BadgeBorder = "#33FFFFFF",
                    IconGeometryKey = "TimerIconGeometry",
                    IconFill = "#FF9500",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => PomodoroTile_Click(this, null!)
                },
                new LauncherFeature
                {
                    Title = "File Shelf",
                    ToolTip = "File Shelf (Tempat Singgah File)",
                    BadgeBg = "#FF9F0A",
                    IconGeometryKey = "FolderIconGeometry",
                    IconFill = "#FFFFFF",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => FileShelfTile_Click(this, null!)
                },
                new LauncherFeature
                {
                    Title = "Schedule",
                    ToolTip = "Kalender & Agenda Harian",
                    BadgeBg = "#0A84FF",
                    IconGeometryKey = "CalendarIconGeometry",
                    IconFill = "#FFFFFF",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => CalendarTile_Click(this, null!)
                },
                new LauncherFeature
                {
                    Title = "Settings",
                    ToolTip = "Buka Pengaturan Dynamic Island",
                    BadgeBg = "#2C2C2E",
                    IconGeometryKey = "SettingsIconGeometry",
                    IconFill = "#FFFFFF",
                    IconWidth = 24,
                    IconHeight = 24,
                    ClickAction = () => SettingsTile_Click(this, null!)
                }
            };

            UpdateLauncherSlots(false);
        }

        private void UpdateLauncherSlots(bool animate = true)
        {
            if (_allFeatures.Count == 0 || LauncherSlot0 == null) return;

            var brushConv = new BrushConverter();
            var slots = new[]
            {
                (LauncherSlot0, LauncherBadge0, LauncherIcon0, LauncherText0),
                (LauncherSlot1, LauncherBadge1, LauncherIcon1, LauncherText1),
                (LauncherSlot2, LauncherBadge2, LauncherIcon2, LauncherText2),
                (LauncherSlot3, LauncherBadge3, LauncherIcon3, LauncherText3),
                (LauncherSlot4, LauncherBadge4, LauncherIcon4, LauncherText4)
            };

            for (int i = 0; i < slots.Length; i++)
            {
                int featIdx = (_launcherStartIndex + i) % _allFeatures.Count;
                var feat = _allFeatures[featIdx];
                var (slotBorder, badgeBorder, iconPath, titleText) = slots[i];

                slotBorder.ToolTip = feat.ToolTip;
                titleText.Text = feat.Title;

                badgeBorder.Background = (Brush)brushConv.ConvertFromString(feat.BadgeBg)!;
                if (!string.IsNullOrEmpty(feat.BadgeBorder))
                {
                    badgeBorder.BorderBrush = (Brush)brushConv.ConvertFromString(feat.BadgeBorder)!;
                    badgeBorder.BorderThickness = new Thickness(1);
                }
                else
                {
                    badgeBorder.BorderThickness = new Thickness(0);
                }

                iconPath.Data = (Geometry)FindResource(feat.IconGeometryKey);
                iconPath.Fill = (Brush)brushConv.ConvertFromString(feat.IconFill)!;
                iconPath.Width = feat.IconWidth;
                iconPath.Height = feat.IconHeight;
            }

            if (animate && LauncherSlotsGrid != null)
            {
                var fade = new DoubleAnimation(0.4, 1.0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                LauncherSlotsGrid.BeginAnimation(OpacityProperty, fade);
            }
        }

        private void ScrollCarousel(int direction)
        {
            if (_allFeatures.Count == 0) return;
            _launcherStartIndex = (_launcherStartIndex + direction + _allFeatures.Count) % _allFeatures.Count;
            UpdateLauncherSlots(true);
        }

        private void LauncherSlot_Click(object sender, MouseButtonEventArgs e)
        {
            if (_hasDraggedCarousel || _isCarouselDragging) return;
            if (sender is FrameworkElement fe && fe.Tag is string tagStr && int.TryParse(tagStr, out int slotIndex))
            {
                int featureIndex = (_launcherStartIndex + slotIndex) % _allFeatures.Count;
                _allFeatures[featureIndex].ClickAction?.Invoke();
                e.Handled = true;
            }
        }

        private void LauncherPrevButton_Click(object sender, RoutedEventArgs e)
        {
            ScrollCarousel(-1);
        }

        private void LauncherNextButton_Click(object sender, RoutedEventArgs e)
        {
            ScrollCarousel(1);
        }

        private void LauncherTray_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta < 0)
            {
                ScrollCarousel(1);
            }
            else if (e.Delta > 0)
            {
                ScrollCarousel(-1);
            }
            e.Handled = true;
        }

        private void LauncherTray_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _carouselDragStart = e.GetPosition(this);
            _isCarouselDragging = false;
            _hasDraggedCarousel = false;
        }

        private void LauncherTray_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                var cur = e.GetPosition(this);
                double deltaX = cur.X - _carouselDragStart.X;
                if (Math.Abs(deltaX) > 20 && !_isCarouselDragging)
                {
                    _isCarouselDragging = true;
                    _hasDraggedCarousel = true;
                    if (deltaX < 0)
                    {
                        ScrollCarousel(1);
                    }
                    else
                    {
                        ScrollCarousel(-1);
                    }
                    _carouselDragStart = cur;
                }
            }
        }

        private void LauncherTray_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isCarouselDragging = false;
            Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(120);
                _hasDraggedCarousel = false;
            });
        }

        #endregion

        private void IdleTile_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.Idle;
            _viewModel.CurrentState = IslandState.Idle;
            _isExpanded = false;
            _isIdleHovered = false;
            UpdateViewState();
        }

        private void NowPlayingTile_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.NowPlaying;
            _isExpanded = true;
            _isIdleHovered = false;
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
            _isIdleHovered = false;
            UpdateViewState();
        }

        private void SettingsTile_Click(object sender, MouseButtonEventArgs e)
        {
            OpenSettings();
            _viewModel.CurrentViewMode = ActiveViewMode.Auto;
        }

        private void CalendarWidget_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.Schedule;
            _isExpanded = true;
            _isIdleHovered = false;
            UpdateViewState();
        }

        private void CalendarTile_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.Schedule;
            _isExpanded = true;
            _isIdleHovered = false;
            UpdateViewState();
        }

        private void FileShelfTile_Click(object sender, MouseButtonEventArgs e)
        {
            _viewModel.CurrentViewMode = ActiveViewMode.FileTray;
            _isExpanded = true;
            _isIdleHovered = false;
            UpdateViewState();
        }

        private Point _dragStartPoint;
        private bool _isDraggingOut;
        private IslandState? _preDragState = IslandState.Idle;
        private bool _isDragOverActive;

        private void IslandBorder_DragEnter(object sender, DragEventArgs e)
        {
            if (_isDraggingOut) return;

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;

                // If already in FileTray, do NOT morph or shrink to DropZone! Stay in FileTray.
                if (_viewModel.IsFileTrayActive || _currentState == IslandState.FileTray)
                {
                    _isDragOverActive = true;
                    ResetFileTrayIdleTimer();
                    e.Handled = true;
                    return;
                }

                if (!_isDragOverActive)
                {
                    _isDragOverActive = true;
                    _preDragState = _currentState;
                    ShowDropZone(true);
                }
                e.Handled = true;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void IslandBorder_DragOver(object sender, DragEventArgs e)
        {
            if (_isDraggingOut) return;

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                if (_viewModel.IsFileTrayActive || _currentState == IslandState.FileTray)
                {
                    ResetFileTrayIdleTimer();
                }
                e.Handled = true;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void IslandBorder_DragLeave(object sender, DragEventArgs e)
        {
            if (_isDraggingOut) return;

            Point pt = e.GetPosition(IslandBorder);
            if (pt.X < 0 || pt.Y < 0 || pt.X > IslandBorder.ActualWidth || pt.Y > IslandBorder.ActualHeight)
            {
                if (_isDragOverActive)
                {
                    _isDragOverActive = false;
                    IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");

                    if (_viewModel.IsFileTrayActive || _preDragState == IslandState.FileTray)
                    {
                        ResetFileTrayIdleTimer();
                    }
                    else
                    {
                        ShowDropZone(false);
                        AnimateToState(_preDragState ?? IslandState.Idle);
                    }
                }
            }
            e.Handled = true;
        }

        private async void IslandBorder_Drop(object sender, DragEventArgs e)
        {
            _isDragOverActive = false;
            IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
            bool wasInFileTray = _viewModel.IsFileTrayActive || _currentState == IslandState.FileTray;

            if (!wasInFileTray)
            {
                ShowDropZone(false);
            }

            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    await _viewModel.FileTrayService.AddFilesAsync(files);
                    _viewModel.CurrentViewMode = ActiveViewMode.FileTray;
                    _isExpanded = true;
                    AnimateToState(IslandState.FileTray);
                    ResetFileTrayIdleTimer();
                }
                else if (!wasInFileTray)
                {
                    AnimateToState(_preDragState ?? IslandState.Idle);
                }
                e.Handled = true;
            }
            else if (!wasInFileTray)
            {
                AnimateToState(_preDragState ?? IslandState.Idle);
            }
        }

        private void ShowDropZone(bool show)
        {
            if (show)
            {
                IdleView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Collapsed;
                PomodoroView.Visibility = Visibility.Collapsed;
                PomodoroExpandedView.Visibility = Visibility.Collapsed;
                LauncherTrayView.Visibility = Visibility.Collapsed;
                FileTrayView.Visibility = Visibility.Collapsed;
                ScheduleView.Visibility = Visibility.Collapsed;

                DropZoneView.Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180));
                DropZoneView.BeginAnimation(OpacityProperty, fadeIn);

                double targetWidth = Math.Max(310, IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : 310);
                double targetHeight = Math.Max(52, IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : 52);

                var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth, targetWidth, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };
                var heightAnim = new DoubleAnimation(IslandBorder.ActualHeight, targetHeight, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };
                var cornerAnim = new CornerRadiusAnimation
                {
                    From = IslandBorder.CornerRadius,
                    To = new CornerRadius(Math.Min(26, targetHeight / 2)),
                    Duration = TimeSpan.FromMilliseconds(240),
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };

                IslandBorder.BeginAnimation(WidthProperty, widthAnim);
                IslandBorder.BeginAnimation(HeightProperty, heightAnim);
                IslandBorder.BeginAnimation(Border.CornerRadiusProperty, cornerAnim);
            }
            else
            {
                DropZoneView.Visibility = Visibility.Collapsed;
                DropZoneView.Opacity = 0.0;
            }
        }

        private void FileCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(this);
            _isDraggingOut = false;
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();
        }

        private void FileCard_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isDraggingOut && sender is FrameworkElement elem && elem.Tag is FileTrayItem item)
            {
                if (e.OriginalSource is DependencyObject dep)
                {
                    DependencyObject? curr = dep;
                    while (curr != null && curr != elem)
                    {
                        if (curr is Button) return;
                        curr = System.Windows.Media.VisualTreeHelper.GetParent(curr);
                    }
                }

                Point currentPoint = e.GetPosition(this);
                Vector diff = _dragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    _isDraggingOut = true;
                    try
                    {
                        if (Mouse.Captured != null)
                        {
                            Mouse.Capture(null);
                        }

                        var fileList = new System.Collections.Specialized.StringCollection { item.FilePath };
                        var data = new DataObject();
                        data.SetFileDropList(fileList);
                        data.SetData(DataFormats.FileDrop, new string[] { item.FilePath });

                        DragDrop.DoDragDrop(elem, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[FileTray] DragDrop error: {ex.Message}");
                    }
                    finally
                    {
                        _isDraggingOut = false;
                        _lastFileTrayActivity = DateTime.UtcNow;
                        ResetFileTrayIdleTimer();
                        IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
                    }
                    e.Handled = true;
                }
            }
        }

        private void FileCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();

            if (e.ClickCount == 2 && sender is FrameworkElement elem && elem.Tag is FileTrayItem item)
            {
                _viewModel.FileTrayService.OpenFile(item);
                e.Handled = true;
            }
        }

        private void DragAllButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(this);
            _isDraggingOut = false;
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();
        }

        private void DragAllButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isDraggingOut && sender is FrameworkElement elem)
            {
                Point currentPoint = e.GetPosition(this);
                Vector diff = _dragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    var paths = _viewModel.FileTrayService.StagedFiles
                        .Select(f => f.FilePath)
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .ToArray();

                    if (paths.Length > 0)
                    {
                        _isDraggingOut = true;
                        try
                        {
                            if (Mouse.Captured != null)
                            {
                                Mouse.Capture(null);
                            }

                            var fileList = new System.Collections.Specialized.StringCollection();
                            fileList.AddRange(paths);

                            var data = new DataObject();
                            data.SetFileDropList(fileList);
                            data.SetData(DataFormats.FileDrop, paths);

                            DragDrop.DoDragDrop(elem, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[FileTray] DragAll error: {ex.Message}");
                        }
                        finally
                        {
                            _isDraggingOut = false;
                            _lastFileTrayActivity = DateTime.UtcNow;
                            ResetFileTrayIdleTimer();
                            IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
                        }
                        e.Handled = true;
                    }
                }
            }
        }

        private void FileTrayView_MouseMove(object sender, MouseEventArgs e)
        {
            if (_viewModel.IsFileTrayActive)
            {
                _lastFileTrayActivity = DateTime.UtcNow;
                ResetFileTrayIdleTimer();
            }
        }

        private void ResetFileTrayIdleTimer()
        {
            _fileTrayIdleTimer.Stop();

            if (!_viewModel.IsFileTrayActive) return;

            int timeoutSeconds = _settingsService.Settings.FileTrayAutoCloseSeconds;
            if (timeoutSeconds <= 0)
            {
                return;
            }

            _fileTrayIdleTimer.Interval = TimeSpan.FromSeconds(timeoutSeconds);
            _fileTrayIdleTimer.Start();
        }

        private void FileTrayIdleTimer_Tick(object? sender, EventArgs e)
        {
            _fileTrayIdleTimer.Stop();

            if (!_viewModel.IsFileTrayActive) return;

            if (_isDraggingOut || _isDragOverActive)
            {
                ResetFileTrayIdleTimer();
                return;
            }

            int timeoutSeconds = _settingsService.Settings.FileTrayAutoCloseSeconds;
            if (timeoutSeconds <= 0) return;

            var elapsed = DateTime.UtcNow - _lastFileTrayActivity;
            if (IslandBorder.IsMouseOver && elapsed < TimeSpan.FromSeconds(timeoutSeconds))
            {
                ResetFileTrayIdleTimer();
                return;
            }

            _viewModel.CloseFileTrayCommand.Execute(null);
        }

        private void IslandBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_isTimesUpAnimating)
            {
                StopTimesUpAnimation();
            }

            // Allow dragging the island window if not clicking a button or slider and position is not locked
            if (!_settingsService.Settings.IsPositionLocked && !IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            }

            // If in compact, click expands it immediately
            if (!_isExpanded)
            {
                if (_viewModel.IsIdleViewModeActive)
                {
                    if (!_isIdleHovered)
                    {
                        _isExpanded = false;
                        _isIdleHovered = true;
                        AnimateIdleHover(true);
                    }
                }
                else if (_viewModel.IsPomodoroViewActive)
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
                else if (!_isIdleHovered)
                {
                    _isExpanded = false;
                    _isIdleHovered = true;
                    AnimateIdleHover(true);
                }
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

        private bool IsAnyExpandedMode()
        {
            if (_isExpanded || _viewModel.IsExpanded || _isIdleHovered)
                return true;

            if (_settingsService?.Settings?.IsExpandLocked == true)
                return true;

            if (_currentState == IslandState.Expanded ||
                _currentState == IslandState.PomodoroExpanded ||
                _currentState == IslandState.Schedule ||
                _currentState == IslandState.LauncherTray ||
                _currentState == IslandState.FileTray)
                return true;

            if (_viewModel.IsScheduleActive ||
                _viewModel.IsFileTrayActive ||
                _viewModel.IsLauncherTrayActive ||
                _viewModel.IsPomodoroViewActive ||
                _viewModel.CurrentState == IslandState.Expanded ||
                _viewModel.CurrentState == IslandState.PomodoroExpanded ||
                _viewModel.CurrentState == IslandState.Schedule ||
                _viewModel.CurrentState == IslandState.LauncherTray ||
                _viewModel.CurrentState == IslandState.FileTray)
                return true;

            return false;
        }

        private void ShowHud(HudNotificationEventArgs e)
        {
            bool isExpandedMode = IsAnyExpandedMode();

            if (isExpandedMode && e.Type == HudType.Volume)
            {
                // In any expanded mode (player, calendar, pomodoro, etc.),
                // suppress small HUD pill morphing so the expanded player/card remains intact.
                return;
            }

            if (e.Type == HudType.CapsLock)
            {
                // CapsLock notification is ONLY displayed in compact Standby (Idle) or compact Playing mode.
                // It is strictly suppressed in ANY expanded mode (player, pomodoro, calendar, tray, locked, hovered),
                // or when a notification banner is active, preventing UI overlap/merge bugs.
                if (isExpandedMode || _isShowingNotification)
                {
                    return;
                }

                bool isStandby = (_currentState == IslandState.Idle) || (_viewModel.CurrentState == IslandState.Idle);
                bool isPlayingCompact = (_currentState == IslandState.Compact || _viewModel.CurrentState == IslandState.Compact) && _viewModel.HasActiveTrack;

                if (!isStandby && !isPlayingCompact)
                {
                    return;
                }
            }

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
                    UpdateHudProgressBar(e.IsMuted ? 0 : e.ValuePercent);
                    HudValueText.Text = e.Title;
                    break;

                case HudType.Brightness:
                    HudIcon.Data = (Geometry)FindResource("BrightnessIconGeometry");
                    HudBarContainer.Visibility = Visibility.Visible;
                    HudSubtitleText.Visibility = Visibility.Collapsed;
                    UpdateHudProgressBar(e.ValuePercent);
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
            hudCornerRadiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
                UpdateDesktopBackdrop();
            }, DispatcherPriority.Background);
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);
            GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);

            IslandShadow.BeginAnimation(WidthProperty, new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing });
            IslandShadow.BeginAnimation(HeightProperty, new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing });
            IslandShadow.BeginAnimation(Border.CornerRadiusProperty, hudCornerRadiusAnim);

            IdleView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Collapsed;
            PomodoroView.Visibility = Visibility.Collapsed;
            PomodoroExpandedView.Visibility = Visibility.Collapsed;
            LauncherTrayView.Visibility = Visibility.Collapsed;
            FileTrayView.Visibility = Visibility.Collapsed;
            ScheduleView.Visibility = Visibility.Collapsed;
            HomeDockBar.Visibility = Visibility.Collapsed;
            DropZoneView.Visibility = Visibility.Collapsed;
            HudView.Visibility = Visibility.Visible;

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160));
            HudView.BeginAnimation(OpacityProperty, fadeAnim);

            _hudTimer.Stop();
            _hudTimer.Interval = e.Duration;
            _hudTimer.Start();
        }

        private void UpdateHudProgressBar(double valuePercent)
        {
            double percent = Math.Clamp(valuePercent, 0, 100);
            HudFillCol.Width = new GridLength(percent, GridUnitType.Star);
            HudEmptyCol.Width = new GridLength(100.0 - percent, GridUnitType.Star);
            HudProgressFill.Visibility = percent > 0 ? Visibility.Visible : Visibility.Collapsed;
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

        private void ShowNotificationBanner()
        {
            if (_viewModel.ActiveNotification == null) return;
            _isShowingNotification = true;

            // Target size for Notification Banner: 360 x 58 px, Corner Radius: 29
            double targetWidth = 360;
            double targetHeight = 58;
            double targetRadius = 29;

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
                IslandShadow.BeginAnimation(Border.CornerRadiusProperty, null);

                IslandBorder.Width = targetWidth;
                IslandBorder.Height = targetHeight;
                IslandBorder.CornerRadius = new CornerRadius(targetRadius);
                BackdropMaskBorder.CornerRadius = new CornerRadius(targetRadius);
                GlassSheenOverlay.CornerRadius = new CornerRadius(targetRadius);
                GlassFrostOverlay.CornerRadius = new CornerRadius(targetRadius);
                IslandShadow.Width = targetWidth;
                IslandShadow.Height = targetHeight;
                IslandShadow.CornerRadius = new CornerRadius(targetRadius);
                UpdateIslandClip(targetWidth, targetHeight, targetRadius);

                IdleView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Collapsed;
                PomodoroView.Visibility = Visibility.Collapsed;
                PomodoroExpandedView.Visibility = Visibility.Collapsed;
                LauncherTrayView.Visibility = Visibility.Collapsed;
                FileTrayView.Visibility = Visibility.Collapsed;
            ScheduleView.Visibility = Visibility.Collapsed;
                ScheduleView.Visibility = Visibility.Collapsed;
                DropZoneView.Visibility = Visibility.Collapsed;
                HudView.Visibility = Visibility.Collapsed;
                NotificationBannerView.Visibility = Visibility.Visible;
                NotificationBannerView.Opacity = 1.0;

                _notificationTimer.Stop();
                _notificationTimer.Interval = TimeSpan.FromSeconds(4.5);
                _notificationTimer.Start();
                MemoryHelper.TrimWorkingSet();
                return;
            }

            var duration = TimeSpan.FromMilliseconds(280);
            var easing = new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut };

            double currentWidth = IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : targetWidth;
            double currentHeight = IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : targetHeight;

            IslandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(currentWidth, targetWidth, duration) { EasingFunction = easing });
            IslandBorder.BeginAnimation(HeightProperty, new DoubleAnimation(currentHeight, targetHeight, duration) { EasingFunction = easing });
            var bannerRadiusAnim = new CornerRadiusAnimation
            {
                From = IslandBorder.CornerRadius,
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };
            bannerRadiusAnim.Completed += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
                UpdateDesktopBackdrop();
            }, DispatcherPriority.Background);
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, bannerRadiusAnim);
            BackdropMaskBorder.BeginAnimation(Border.CornerRadiusProperty, bannerRadiusAnim);
            GlassSheenOverlay.BeginAnimation(Border.CornerRadiusProperty, bannerRadiusAnim);
            GlassFrostOverlay.BeginAnimation(Border.CornerRadiusProperty, bannerRadiusAnim);

            IslandShadow.BeginAnimation(WidthProperty, new DoubleAnimation(IslandShadow.ActualWidth > 0 ? IslandShadow.ActualWidth : targetWidth, targetWidth, duration) { EasingFunction = easing });
            IslandShadow.BeginAnimation(HeightProperty, new DoubleAnimation(IslandShadow.ActualHeight > 0 ? IslandShadow.ActualHeight : targetHeight, targetHeight, duration) { EasingFunction = easing });
            IslandShadow.BeginAnimation(Border.CornerRadiusProperty, bannerRadiusAnim);

            IdleView.Visibility = Visibility.Collapsed;
            CompactView.Visibility = Visibility.Collapsed;
            ExpandedView.Visibility = Visibility.Collapsed;
            PomodoroView.Visibility = Visibility.Collapsed;
            PomodoroExpandedView.Visibility = Visibility.Collapsed;
            LauncherTrayView.Visibility = Visibility.Collapsed;
            FileTrayView.Visibility = Visibility.Collapsed;
            ScheduleView.Visibility = Visibility.Collapsed;
            DropZoneView.Visibility = Visibility.Collapsed;
            HudView.Visibility = Visibility.Collapsed;
            NotificationBannerView.Visibility = Visibility.Visible;

            var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200));
            NotificationBannerView.BeginAnimation(OpacityProperty, fadeAnim);

            _notificationTimer.Stop();
            _notificationTimer.Interval = TimeSpan.FromSeconds(4.5);
            _notificationTimer.Start();
        }

        private void HideNotificationBanner()
        {
            _notificationTimer.Stop();
            if (!_isShowingNotification) return;
            _isShowingNotification = false;

            var fadeOut = new DoubleAnimation(NotificationBannerView.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) =>
            {
                NotificationBannerView.Visibility = Visibility.Collapsed;
                _viewModel.ActiveNotification = null;
                UpdateViewState();
            };
            NotificationBannerView.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void NotificationTimer_Tick(object? sender, EventArgs e)
        {
            HideNotificationBanner();
        }

        private void NotificationBanner_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            HideNotificationBanner();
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

        private void VolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _viewModel.IsDraggingVolume = true;
            _collapseTimer.Stop();
            if (VolumeSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(VolumeSlider);
                double ratio = Math.Clamp(pt.X / VolumeSlider.ActualWidth, 0.0, 1.0);
                int val = (int)Math.Round(VolumeSlider.Minimum + ratio * (VolumeSlider.Maximum - VolumeSlider.Minimum));
                VolumeSlider.Value = val;
                _viewModel.SetVolume(val);
            }
            VolumeSlider.CaptureMouse();
            e.Handled = true;
        }

        private void VolumeSlider_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (VolumeSlider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed && _viewModel.IsDraggingVolume && VolumeSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(VolumeSlider);
                double ratio = Math.Clamp(pt.X / VolumeSlider.ActualWidth, 0.0, 1.0);
                int val = (int)Math.Round(VolumeSlider.Minimum + ratio * (VolumeSlider.Maximum - VolumeSlider.Minimum));
                VolumeSlider.Value = val;
                _viewModel.SetVolume(val);
                e.Handled = true;
            }
        }

        private void VolumeSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (VolumeSlider.IsMouseCaptured)
            {
                VolumeSlider.ReleaseMouseCapture();
            }
            _viewModel.IsDraggingVolume = false;
            int val = (int)Math.Round(VolumeSlider.Value);
            _viewModel.SetVolume(val);
            e.Handled = true;
        }

        private void VolumeSlider_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _viewModel.IsDraggingVolume = false;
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
            LockExpandMenuItem.IsChecked = _settingsService.Settings.IsExpandLocked;
        }

        private void LockPositionMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var settings = _settingsService.Settings;
            settings.IsPositionLocked = LockPositionMenuItem.IsChecked;
            _settingsService.Save(settings);
        }

        private void LockExpandMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ToggleLockExpand();
        }

        private void ToggleLockExpand()
        {
            var settings = _settingsService.Settings;
            settings.IsExpandLocked = !settings.IsExpandLocked;
            _settingsService.Save(settings);
            if (!settings.IsExpandLocked && !IslandBorder.IsMouseOver && !HomeDockBar.IsMouseOver)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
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

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, IntPtr lpvBits, ref BITMAPINFO lpbi, uint uUsage);

        private const int SRCCOPY = 0x00CC0020;
        private const uint DIB_RGB_COLORS = 0;

        private void UpdateIslandClip(double width, double height, double radius)
        {
            if (width > 0 && height > 0 && radius > 0)
            {
                if (Math.Abs(_lastClipWidth - width) < 0.001 &&
                    Math.Abs(_lastClipHeight - height) < 0.001 &&
                    Math.Abs(_lastClipRadius - radius) < 0.001 &&
                    _cachedOuterClipGeom != null &&
                    _cachedInnerClipGeom != null)
                {
                    IslandBorder.Clip = _cachedOuterClipGeom;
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
                IslandBorder.Clip = outerGeom;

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

        private void UpdateDesktopBackdrop()
        {
            if (_isCapturingBackdrop) return;

            // In Low Memory Mode: bypass all GDI bitmap captures & GPU blur buffers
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

                // Prepare reusable WriteableBitmap backbuffer without per-tick managed heap allocations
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
                bmi.bmiHeader.biHeight = -targetH; // Top-down scan lines
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB

                _backdropWriteableBitmap.Lock();
                try
                {
                    GetDIBits(hdcDest, hBitmap, 0, (uint)targetH, _backdropWriteableBitmap.BackBuffer, ref bmi, DIB_RGB_COLORS);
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
                Debug.WriteLine($"[Backdrop] Capture error: {ex.Message}");
            }
            finally
            {
                _isCapturingBackdrop = false;
            }
        }
    }
}
