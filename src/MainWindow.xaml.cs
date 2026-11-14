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
        private Views.LyricsIslandWindow? _lyricsWindow;

        internal Views.LyricsIslandWindow EnsureLyricsWindow()
        {
            if (_lyricsWindow == null)
            {
                _lyricsWindow = new Views.LyricsIslandWindow(this, _viewModel, _settingsService);
                _lyricsWindow.Owner = this;
            }
            return _lyricsWindow;
        }

        public void UpdateLyricsWindowPosition()
        {
            if (_lyricsWindow != null && _lyricsWindow.IsVisible && !_lyricsWindow.IsCustomPositioned)
            {
                _lyricsWindow.UpdateDockedPosition();
            }
        }

        public MainWindow(IslandViewModel viewModel, ISettingsService? settingsService = null)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _settingsService = settingsService ?? new SettingsService();
            DataContext = _viewModel;
            PreviewKeyDown += Window_PreviewKeyDown;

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

            void ApplyGlassBackdropEffect(ThemePreset preset)
            {
                if (preset == ThemePreset.FrostedGlass || preset == ThemePreset.PureGlass)
                {
                    DesktopBackdropImage.Effect ??= new System.Windows.Media.Effects.BlurEffect
                    {
                        Radius = 15,
                        KernelType = System.Windows.Media.Effects.KernelType.Gaussian
                    };
                    UpdateIslandClip(IslandBorder.ActualWidth, IslandBorder.ActualHeight, IslandBorder.CornerRadius.TopLeft);
                    if (!_backdropTimer.IsEnabled) _backdropTimer.Start();
                    UpdateDesktopBackdrop();
                }
                else
                {
                    _backdropTimer.Stop();
                    _backdropWriteableBitmap = null;
                    DesktopBackdropImage.Source = null;
                    DesktopBackdropImage.Effect = null;
                }
                _lyricsWindow?.ApplyThemeEffects();
            }

            var initialTheme = _settingsService.Settings.Theme;
            ApplyGlassBackdropEffect(initialTheme);

            ThemeService.ThemeChanged += (_, preset) => Dispatcher.InvokeAsync(() => ApplyGlassBackdropEffect(preset));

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
                Interval = TimeSpan.FromMilliseconds(650)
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
                Interval = TimeSpan.FromSeconds(30)
            };
            _memoryTrimTimer.Tick += (_, _) =>
            {
                if (!_isExpanded && !_isIdleHovered && _currentState == IslandState.Idle)
                {
                    MemoryHelper.TrimWorkingSet();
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
            _lyricsWindow?.Close();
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

            LocationChanged += MainWindow_LocationChanged;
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

        private void MainWindow_LocationChanged(object? sender, EventArgs e)
        {
            UpdateLyricsWindowPosition();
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
                e.PropertyName == nameof(IslandViewModel.CurrentIdleWidget) ||
                e.PropertyName == nameof(IslandViewModel.IsSplitLyricsActive) ||
                e.PropertyName == nameof(IslandViewModel.IsSplitLyricsExpanded) ||
                e.PropertyName == nameof(IslandViewModel.IsSplitLyricsEnabled) ||
                e.PropertyName == nameof(IslandViewModel.IsInternalLyricsVisible))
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
                        else if (_viewModel.CurrentViewMode == ActiveViewMode.Auto || _viewModel.CurrentViewMode == ActiveViewMode.Idle)
                        {
                            _isExpanded = false;
                            _isIdleHovered = false;
                        }
                    }
                    else if (e.PropertyName == nameof(IslandViewModel.CurrentState))
                    {
                        if (_viewModel.CurrentState == IslandState.Idle || _viewModel.CurrentState == IslandState.Compact)
                        {
                            _isExpanded = false;
                            _isIdleHovered = false;
                        }
                    }
                    else if (e.PropertyName == nameof(IslandViewModel.HasActiveTrack))
                    {
                        if (!_viewModel.HasActiveTrack && !_viewModel.IsIdleViewModeActive)
                        {
                            _isExpanded = false;
                            _isIdleHovered = false;
                        }
                    }
                    UpdateViewState();
                    if (((e.PropertyName == nameof(IslandViewModel.IsSplitLyricsExpanded) && _viewModel.IsSplitLyricsExpanded) ||
                         (e.PropertyName == nameof(IslandViewModel.IsLyricsModeActive) && _viewModel.IsLyricsModeActive) ||
                         (e.PropertyName == nameof(IslandViewModel.IsInternalLyricsVisible) && _viewModel.IsInternalLyricsVisible)))
                    {
                        ScrollToActiveLyric();
                    }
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
            else if (e.PropertyName == nameof(IslandViewModel.CurrentLyricLineText))
            {
                Dispatcher.InvokeAsync(AnimateSplitLyricLineChange);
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


        internal void SetExpandedForTesting(bool expanded)
        {
            _isExpanded = expanded;
            UpdateViewState();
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

            if (_viewModel.IsIdleViewModeActive || _viewModel.CurrentViewMode == ActiveViewMode.Idle || _currentState == IslandState.Idle)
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

            // If mouse is moving towards or over HomeDockBar, do not collapse
            if (HomeDockBar.IsMouseOver)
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
            else
            {
                EnsureHomeDockBarVisibility();
            }
        }

        private void EnsureHomeDockBarVisibility()
        {
            bool isExpand = _isExpanded || 
                            _viewModel.IsLauncherTrayActive || 
                            _viewModel.IsFileTrayActive || 
                            _viewModel.IsScheduleActive || 
                            _currentState == IslandState.PomodoroExpanded ||
                            (_currentState == IslandState.Idle && _isIdleHovered);

            if (!isExpand)
            {
                HomeDockBar.BeginAnimation(OpacityProperty, null);
                HomeDockBar.Visibility = Visibility.Collapsed;
                HomeDockBar.Opacity = 0.0;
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
                    _isIdleHovered = false;
                    _viewModel.CollapseCommand.Execute(null);
                    UpdateViewState();
                    EnsureHomeDockBarVisibility();
                    MemoryHelper.TrimMemoryAsync(200);
                }
                else if (_isIdleHovered)
                {
                    _isIdleHovered = false;
                    AnimateIdleHover(false);
                    MemoryHelper.TrimMemoryAsync(200);
                }
                else
                {
                    EnsureHomeDockBarVisibility();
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
            _isIdleHovered = true;
            var anim = new DoubleAnimation(HomeDockBar.Opacity, 1.0, TimeSpan.FromMilliseconds(180));
            HomeDockBar.BeginAnimation(OpacityProperty, anim);
        }

        private void HomeDockBar_MouseLeave(object sender, MouseEventArgs e)
        {
            bool isExpand = _isExpanded || 
                            _viewModel.IsLauncherTrayActive || 
                            _viewModel.IsFileTrayActive || 
                            _viewModel.IsScheduleActive || 
                            _currentState == IslandState.PomodoroExpanded ||
                            (_currentState == IslandState.Idle && _isIdleHovered);

            if (!isExpand)
            {
                var anim = new DoubleAnimation(HomeDockBar.Opacity, 0.0, TimeSpan.FromMilliseconds(150));
                anim.Completed += (_, _) =>
                {
                    HomeDockBar.Visibility = Visibility.Collapsed;
                    HomeDockBar.Opacity = 0.0;
                };
                HomeDockBar.BeginAnimation(OpacityProperty, anim);
            }
            else
            {
                var anim = new DoubleAnimation(HomeDockBar.Opacity, 0.85, TimeSpan.FromMilliseconds(240));
                HomeDockBar.BeginAnimation(OpacityProperty, anim);
                if (!_settingsService.Settings.IsExpandLocked && !IslandBorder.IsMouseOver)
                {
                    _collapseTimer.Stop();
                    _collapseTimer.Start();
                }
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

        private void SplitLyricsBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                return;
            }

            if (!_viewModel.IsSplitLyricsExpanded)
            {
                _viewModel.IsSplitLyricsExpanded = true;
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
    }
}
