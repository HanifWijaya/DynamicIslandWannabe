using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class MainWindow : Window
    {
        private readonly IslandViewModel _viewModel;
        private readonly DispatcherTimer _collapseTimer;
        private readonly DispatcherTimer _soundWaveTimer;
        private readonly DispatcherTimer _fullscreenCheckTimer;
        private readonly Random _random = new Random();

        private bool _isExpanded;
        private bool _isAutoHidden;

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

            _soundWaveTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _soundWaveTimer.Tick += SoundWaveTimer_Tick;

            _fullscreenCheckTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(800)
            };
            _fullscreenCheckTimer.Tick += FullscreenCheckTimer_Tick;

            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.SetToolWindow(this);
            WindowHelper.CenterTop(this, this.Width, 10);
            WindowHelper.MakeTopmost(this);

            _soundWaveTimer.Start();
            _fullscreenCheckTimer.Start();
            UpdateViewState();
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IslandViewModel.CurrentState) ||
                e.PropertyName == nameof(IslandViewModel.HasActiveTrack))
            {
                Dispatcher.InvokeAsync(UpdateViewState);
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
            }
            else if (!isFullscreen && _isAutoHidden)
            {
                _isAutoHidden = false;
                Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250));
                BeginAnimation(OpacityProperty, fadeIn);
            }
        }

        private void SoundWaveTimer_Tick(object? sender, EventArgs e)
        {
            if (_viewModel.IsPlaying && !_isExpanded && !_isAutoHidden)
            {
                // Animate tiny equalizer bars randomly to mimic audio wave
                Bar1.Height = _random.Next(4, 15);
                Bar2.Height = _random.Next(6, 17);
                Bar3.Height = _random.Next(4, 13);
                Bar4.Height = _random.Next(5, 16);
            }
            else
            {
                Bar1.Height = 4;
                Bar2.Height = 8;
                Bar3.Height = 5;
                Bar4.Height = 4;
            }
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

            switch (targetState)
            {
                case IslandState.Idle:
                    targetWidth = 110;
                    targetHeight = 30;
                    targetRadius = 15;
                    IdleView.Visibility = Visibility.Visible;
                    CompactView.Visibility = Visibility.Collapsed;
                    ExpandedView.Visibility = Visibility.Collapsed;
                    break;

                case IslandState.Expanded:
                    targetWidth = 380;
                    targetHeight = 180;
                    targetRadius = 28;
                    IdleView.Visibility = Visibility.Collapsed;
                    CompactView.Visibility = Visibility.Collapsed;
                    ExpandedView.Visibility = Visibility.Visible;
                    break;

                case IslandState.Compact:
                default:
                    targetWidth = 270;
                    targetHeight = 42;
                    targetRadius = 21;
                    IdleView.Visibility = Visibility.Collapsed;
                    CompactView.Visibility = Visibility.Visible;
                    ExpandedView.Visibility = Visibility.Collapsed;
                    break;
            }

            var duration = TimeSpan.FromMilliseconds(320);
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

            var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : targetWidth, targetWidth, duration)
            {
                EasingFunction = easing
            };

            var heightAnim = new DoubleAnimation(IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : targetHeight, targetHeight, duration)
            {
                EasingFunction = easing
            };

            IslandBorder.BeginAnimation(WidthProperty, widthAnim);
            IslandBorder.BeginAnimation(HeightProperty, heightAnim);
            IslandBorder.CornerRadius = new CornerRadius(targetRadius);

            if (targetState == IslandState.Expanded)
            {
                var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(250))
                {
                    EasingFunction = easing
                };
                ExpandedView.BeginAnimation(OpacityProperty, fadeAnim);
            }
            else if (targetState == IslandState.Compact)
            {
                var fadeAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = easing
                };
                CompactView.BeginAnimation(OpacityProperty, fadeAnim);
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
            await _viewModel.SeekToPercentageAsync(TrackSlider.Value);
            _viewModel.IsSeeking = false;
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
    }
}
