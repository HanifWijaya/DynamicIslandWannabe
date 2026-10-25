using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class MainWindow : Window
    {
        private readonly IslandViewModel _viewModel;
        private readonly DispatcherTimer _collapseTimer;
        private readonly DispatcherTimer _fullscreenCheckTimer;
        private readonly DispatcherTimer _peekTimer;

        private bool _isExpanded;
        private bool _isAutoHidden;
        private bool _isSoundWaveAnimating;
        private string? _lastTrackTitle;

        public MainWindow(IslandViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = _viewModel;

            _collapseTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(450)
            };
            _collapseTimer.Tick += CollapseTimer_Tick;

            _fullscreenCheckTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(800)
            };
            _fullscreenCheckTimer.Tick += FullscreenCheckTimer_Tick;

            _peekTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(2600)
            };
            _peekTimer.Tick += PeekTimer_Tick;

            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.SetToolWindow(this);
            WindowHelper.CenterTop(this, this.Width, 10);
            WindowHelper.MakeTopmost(this);

            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

            _fullscreenCheckTimer.Start();
            UpdateViewState();
            UpdateSoundWaveState();
        }

        private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(() => WindowHelper.CenterTop(this, this.Width, 10));
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IslandViewModel.CurrentState) ||
                e.PropertyName == nameof(IslandViewModel.HasActiveTrack))
            {
                Dispatcher.InvokeAsync(UpdateViewState);
            }
            else if (e.PropertyName == nameof(IslandViewModel.IsPlaying))
            {
                Dispatcher.InvokeAsync(UpdateSoundWaveState);
            }
            else if (e.PropertyName == nameof(IslandViewModel.CurrentTrack))
            {
                Dispatcher.InvokeAsync(HandleTrackChangePeek);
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

            var glowAnim = new ColorAnimation(
                Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF),
                Color.FromArgb(0x70, 0x1D, 0xB9, 0x54),
                TimeSpan.FromMilliseconds(300))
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
            }
        }

        private void FullscreenCheckTimer_Tick(object? sender, EventArgs e)
        {
            bool isFullscreen = FullscreenDetector.IsForegroundWindowFullscreen(this);

            if (isFullscreen && !_isAutoHidden)
            {
                _isAutoHidden = true;
                var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(200));
                fadeOut.Completed += (_, _) => Visibility = Visibility.Collapsed;
                BeginAnimation(OpacityProperty, fadeOut);
                StopSoundWaveAnimation();
            }
            else if (!isFullscreen && _isAutoHidden)
            {
                _isAutoHidden = false;
                Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250));
                BeginAnimation(OpacityProperty, fadeIn);
                UpdateSoundWaveState();
            }
        }

        private void UpdateSoundWaveState()
        {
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
            _isSoundWaveAnimating = true;
            AnimateBar(Bar1, 4, 15, 0.44);
            AnimateBar(Bar2, 6, 17, 0.58);
            AnimateBar(Bar3, 3, 14, 0.38);
            AnimateBar(Bar4, 5, 16, 0.50);
        }

        private void StopSoundWaveAnimation()
        {
            _isSoundWaveAnimating = false;
            ResetBar(Bar1, 4);
            ResetBar(Bar2, 8);
            ResetBar(Bar3, 5);
            ResetBar(Bar4, 4);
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

        private void UpdateViewState()
        {
            if (!_viewModel.HasActiveTrack)
            {
                AnimateToState(IslandState.Idle);
            }
            else if (_isExpanded)
            {
                AnimateToState(IslandState.Expanded);
            }
            else
            {
                AnimateToState(IslandState.Compact);
            }
        }

        private void AnimateToState(IslandState targetState)
        {
            double targetWidth;
            double targetHeight;
            double targetRadius;
            bool isExpanding = targetState == IslandState.Expanded;

            switch (targetState)
            {
                case IslandState.Idle:
                    targetWidth = 110;
                    targetHeight = 30;
                    targetRadius = 15;
                    break;

                case IslandState.Expanded:
                    targetWidth = 380;
                    targetHeight = 180;
                    targetRadius = 28;
                    break;

                case IslandState.Compact:
                default:
                    targetWidth = 270;
                    targetHeight = 42;
                    targetRadius = 21;
                    break;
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

            // 3. Synchronized CornerRadius Animation
            var radiusAnim = new CornerRadiusAnimation
            {
                From = currentRadius,
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            IslandBorder.BeginAnimation(WidthProperty, widthAnim);
            IslandBorder.BeginAnimation(HeightProperty, heightAnim);
            IslandBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            // 4. Content Morphing & Scale bloom
            if (targetState == IslandState.Expanded)
            {
                IdleView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Visible;

                var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(280))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var scaleAnim = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(320))
                {
                    EasingFunction = new BackEase { Amplitude = 0.18, EasingMode = EasingMode.EaseOut }
                };

                ExpandedView.BeginAnimation(OpacityProperty, fadeAnim);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            }
            else if (targetState == IslandState.Compact)
            {
                IdleView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Visible;
                ExpandedView.Visibility = Visibility.Collapsed;

                var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var scaleAnim = new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                CompactView.BeginAnimation(OpacityProperty, fadeAnim);
                CompactScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                CompactScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            }
            else
            {
                IdleView.Visibility = Visibility.Visible;
                CompactView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Collapsed;
            }
        }

        private void IslandBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();

            if (_viewModel.HasActiveTrack && !_isExpanded)
            {
                _isExpanded = true;
                _viewModel.ExpandCommand.Execute(null);
                AnimateToState(IslandState.Expanded);
            }
        }

        private void IslandBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_isExpanded && !_viewModel.IsSeeking)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void CollapseTimer_Tick(object? sender, EventArgs e)
        {
            _collapseTimer.Stop();

            if (!IslandBorder.IsMouseOver && _isExpanded && !_viewModel.IsSeeking)
            {
                _isExpanded = false;
                _viewModel.CollapseCommand.Execute(null);
                AnimateToState(IslandState.Compact);
            }
        }

        private void IslandBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Allow dragging the island window if not clicking a button or slider
            if (e.OriginalSource is not Button && e.OriginalSource is not Slider)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            }

            // If in compact, click expands it immediately
            if (!_isExpanded && _viewModel.HasActiveTrack)
            {
                _isExpanded = true;
                _viewModel.ExpandCommand.Execute(null);
                AnimateToState(IslandState.Expanded);
            }
        }

        private void IslandBorder_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Wheel up/down adjusts system volume
            if (e.Delta > 0)
            {
                WindowHelper.VolumeUp();
            }
            else if (e.Delta < 0)
            {
                WindowHelper.VolumeDown();
            }
            e.Handled = true;
        }

        private void TrackSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _viewModel.IsSeeking = true;
            _collapseTimer.Stop();
        }

        private async void TrackSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel.IsSeeking)
            {
                await _viewModel.SeekToPercentageAsync(TrackSlider.Value);
                _viewModel.IsSeeking = false;
            }
        }

        private void TrackSlider_DragStarted(object sender, DragStartedEventArgs e)
        {
            _viewModel.IsSeeking = true;
            _collapseTimer.Stop();
        }

        private async void TrackSlider_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            if (_viewModel.IsSeeking)
            {
                await _viewModel.SeekToPercentageAsync(TrackSlider.Value);
                _viewModel.IsSeeking = false;
            }
        }

        private void OpenSpotify_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to open Spotify: {ex.Message}");
            }
        }

        private void ResetPosition_Click(object sender, RoutedEventArgs e)
        {
            WindowHelper.CenterTop(this, this.Width, 10);
        }

        private void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            StartupMenuItem.IsChecked = StartupHelper.IsRunOnStartupEnabled();
        }

        private void StartupMenuItem_Click(object sender, RoutedEventArgs e)
        {
            StartupHelper.SetRunOnStartup(StartupMenuItem.IsChecked);
        }
    }
}
