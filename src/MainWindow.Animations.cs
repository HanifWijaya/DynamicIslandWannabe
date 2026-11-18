using System;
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

namespace DynamicIsland
{
    public partial class MainWindow
    {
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
                    IdleWidgetType.SystemPerformance => 210,
                    IdleWidgetType.Weather => 200,
                    IdleWidgetType.CalendarDate => (is24H ? 210 : 230),
                    IdleWidgetType.DownloadTracker => 338,
                    _ => (is24H ? 180 : 220)
                };
            }
            else
            {
                normalWidth = _viewModel.CurrentIdleWidget switch
                {
                    IdleWidgetType.SystemPerformance => 150,
                    IdleWidgetType.Weather => 140,
                    IdleWidgetType.CalendarDate => 160,
                    IdleWidgetType.DownloadTracker => 270,
                    _ => (is24H ? 110 : 140)
                };
            }
            double targetWidth = isHovered ? Math.Max(285, normalWidth + 15) : normalWidth;
            double targetHeight = 42;
            double targetRadius = 21;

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
                if (_viewModel.IsInternalLyricsVisible)
                {
                    ScrollToActiveLyric();
                    ResetIdleTrimTimer();
                    MemoryHelper.TrimMemoryAsync(200);
                }
                else if (targetState == IslandState.Compact || targetState == IslandState.Idle)
                {
                    ResetIdleTrimTimer();
                    MemoryHelper.TrimMemoryAsync(120);
                }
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
                    HomeDockBar.BeginAnimation(OpacityProperty, null);
                    var dockFadeOut = new DoubleAnimation(HomeDockBar.Opacity, 0.0, TimeSpan.FromMilliseconds(160));
                    dockFadeOut.Completed += (_, _) =>
                    {
                        if (!_isExpanded && !_isIdleHovered && !_viewModel.IsLauncherTrayActive && !_viewModel.IsFileTrayActive && !_viewModel.IsScheduleActive)
                        {
                            HomeDockBar.Visibility = Visibility.Collapsed;
                            HomeDockBar.Opacity = 0.0;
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
            else if (_viewModel.IsIdleViewModeActive || _viewModel.CurrentViewMode == ActiveViewMode.Idle)
            {
                if (_isIdleHovered)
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
            else if ((_isExpanded || (_settingsService.Settings.IsExpandLocked && _viewModel.CurrentViewMode == ActiveViewMode.NowPlaying)) && _viewModel.HasActiveTrack)
            {
                _isExpanded = true;
                AnimateToState(IslandState.Expanded);
            }
            else if (_viewModel.HasActiveTrack)
            {
                _isExpanded = false;
                AnimateToState(IslandState.Compact);
            }
            else
            {
                if (_isIdleHovered)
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
            if (_viewModel.CurrentState != targetState)
            {
                _viewModel.CurrentState = targetState;
            }
            _currentState = targetState;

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
                            IdleWidgetType.SystemPerformance => 210,
                            IdleWidgetType.Weather => 200,
                            IdleWidgetType.CalendarDate => (is24H ? 210 : 230),
                            IdleWidgetType.DownloadTracker => 338,
                            _ => (is24H ? 180 : 220)
                        };
                        targetHeight = 42;
                        targetRadius = 21;
                    }
                    else
                    {
                        targetWidth = _viewModel.CurrentIdleWidget switch
                        {
                            IdleWidgetType.SystemPerformance => 150,
                            IdleWidgetType.Weather => 140,
                            IdleWidgetType.CalendarDate => 160,
                            IdleWidgetType.DownloadTracker => 270,
                            _ => (is24H ? 110 : 140)
                        };
                        targetHeight = 42;
                        targetRadius = 21;
                    }
                    break;

                case IslandState.Expanded:
                    bool showInternalLyrics = !_viewModel.IsSplitLyricsEnabled && _viewModel.IsLyricsModeActive;
                    if (showInternalLyrics || _viewModel.IsInternalLyricsVisible)
                    {
                        targetWidth = 700;
                        targetHeight = 242;
                    }
                    else
                    {
                        targetWidth = 380;
                        targetHeight = 215;
                    }
                    targetRadius = 28;
                    break;

                case IslandState.Compact:
                default:
                    bool splitActive = _viewModel.IsSplitLyricsActive;
                    targetWidth = splitActive ? 190 : (_viewModel.IsDualActive ? 338 : 270);
                    targetHeight = 42;
                    targetRadius = 21;
                    break;
            }

            // If the island is already in the target state and at the target dimensions, avoid re-triggering spring bounces/vibrations!
            if (_currentState == targetState &&
                Math.Abs(IslandBorder.ActualWidth - targetWidth) < 1.0 &&
                Math.Abs(IslandBorder.ActualHeight - targetHeight) < 1.0)
            {
                if (targetState == IslandState.Expanded)
                {
                    SplitLyricsContainer.Visibility = Visibility.Collapsed;
                    if (_viewModel.IsSplitLyricsEnabled && _viewModel.IsLyricsModeActive && _viewModel.HasSyncedLyrics)
                    {
                        EnsureLyricsWindow().ShowLyricsWindow();
                    }
                    else
                    {
                        _lyricsWindow?.HideLyricsWindow();
                    }
                }
                else
                {
                    _lyricsWindow?.HideLyricsWindow();
                    bool isSplitNow = targetState == IslandState.Compact && _viewModel.IsSplitLyricsActive;
                    AnimateSplitLyrics(isSplitNow, false);
                    if (_idleTrimTimer != null && !_idleTrimTimer.IsEnabled)
                    {
                        ResetIdleTrimTimer();
                    }
                }
                return;
            }
            _currentState = targetState;
            if (targetState == IslandState.Idle || targetState == IslandState.Compact || (targetState == IslandState.Expanded && _viewModel.IsInternalLyricsVisible))
            {
                ResetIdleTrimTimer();
            }
            else
            {
                _idleTrimTimer?.Stop();
            }

            if (targetState == IslandState.Expanded)
            {
                SplitLyricsContainer.Visibility = Visibility.Collapsed;
                if (_viewModel.IsSplitLyricsEnabled && _viewModel.IsLyricsModeActive && _viewModel.HasSyncedLyrics)
                {
                    EnsureLyricsWindow().ShowLyricsWindow();
                }
                else
                {
                    _lyricsWindow?.HideLyricsWindow();
                }
            }
            else
            {
                _lyricsWindow?.HideLyricsWindow();
                bool isSplitActive = targetState == IslandState.Compact && _viewModel.IsSplitLyricsActive;
                AnimateSplitLyrics(isSplitActive, false);
            }

            // Floating Home Dock Bar: Visible during expand mode (Expanded, PomodoroExpanded, LauncherTray, FileTray, Schedule) or when user is hovering Idle island
            bool isExpandMode = targetState == IslandState.Expanded || 
                               targetState == IslandState.PomodoroExpanded || 
                               targetState == IslandState.LauncherTray ||
                               targetState == IslandState.FileTray ||
                               targetState == IslandState.Schedule;

            bool shouldShowDock = isExpandMode || (targetState == IslandState.Idle && _isIdleHovered) || _isIdleHovered;

            if (shouldShowDock)
            {
                HomeDockBar.Visibility = Visibility.Visible;
                var dockFade = new DoubleAnimation(HomeDockBar.Opacity, 0.90, TimeSpan.FromMilliseconds(220));
                HomeDockBar.BeginAnimation(OpacityProperty, dockFade);
            }
            else
            {
                HomeDockBar.BeginAnimation(OpacityProperty, null);
                if (HomeDockBar.Visibility == Visibility.Visible)
                {
                    var dockFadeOut = new DoubleAnimation(HomeDockBar.Opacity, 0.0, TimeSpan.FromMilliseconds(160));
                    dockFadeOut.Completed += (_, _) =>
                    {
                        bool isStillExpanded = _currentState == IslandState.Expanded ||
                                              _currentState == IslandState.PomodoroExpanded ||
                                              _currentState == IslandState.LauncherTray ||
                                              _currentState == IslandState.FileTray ||
                                              _currentState == IslandState.Schedule ||
                                              _isIdleHovered;
                        if (!isStillExpanded)
                        {
                            HomeDockBar.Visibility = Visibility.Collapsed;
                            HomeDockBar.Opacity = 0.0;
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
                if (_viewModel.IsInternalLyricsVisible)
                {
                    ScrollToActiveLyric();
                    ResetIdleTrimTimer();
                    MemoryHelper.TrimMemoryAsync(200);
                }
                else if (targetState == IslandState.Compact || targetState == IslandState.Idle)
                {
                    ResetIdleTrimTimer();
                    MemoryHelper.TrimMemoryAsync(120);
                }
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
                ExpandedView.BeginAnimation(OpacityProperty, null);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                ExpandedScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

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

                IdleNormalView.BeginAnimation(OpacityProperty, null);
                IdleHoverView.BeginAnimation(OpacityProperty, null);
                IdleNormalView.Visibility = Visibility.Visible;
                IdleNormalView.Opacity = 1.0;
                IdleHoverView.Visibility = Visibility.Collapsed;
                IdleHoverView.Opacity = 0.0;
                IdleView.BeginAnimation(OpacityProperty, fadeAnim);
            }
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

        private void AnimateSplitLyrics(bool show, bool expanded)
        {
            if (SplitLyricsContainer == null || SplitLyricsBorder == null || SplitLyricsShadow == null) return;

            bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;

            if (!show)
            {
                if (SplitLyricsItemsControl != null) SplitLyricsItemsControl.ItemsSource = null;

                if (SplitLyricsContainer.Visibility == Visibility.Collapsed && SplitLyricsContainer.Opacity <= 0.01)
                {
                    return;
                }

                if (isLowMem)
                {
                    SplitLyricsContainer.BeginAnimation(OpacityProperty, null);
                    SplitLyricsContainer.Opacity = 0.0;
                    SplitLyricsContainer.Visibility = Visibility.Collapsed;
                    return;
                }

                var fadeOut = new DoubleAnimation(SplitLyricsContainer.Opacity, 0.0, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fadeOut.Completed += (_, _) =>
                {
                    if (!_viewModel.IsSplitLyricsActive)
                    {
                        SplitLyricsContainer.Visibility = Visibility.Collapsed;
                    }
                };
                SplitLyricsContainer.BeginAnimation(OpacityProperty, fadeOut);
                return;
            }

            if (SplitLyricsItemsControl != null)
            {
                SplitLyricsItemsControl.ItemsSource = expanded ? _viewModel.CurrentLyrics?.Lines : null;
            }

            double targetWidth = expanded ? 360.0 : 240.0;
            double targetHeight = expanded ? 215.0 : 42.0;
            double targetRadius = expanded ? 28.0 : 21.0;

            if (SplitLyricsContainer.Visibility != Visibility.Visible)
            {
                SplitLyricsContainer.Visibility = Visibility.Visible;
                SplitLyricsContainer.Opacity = 0.0;
            }

            if (isLowMem)
            {
                SplitLyricsContainer.BeginAnimation(OpacityProperty, null);
                SplitLyricsContainer.Opacity = 1.0;

                SplitLyricsBorder.BeginAnimation(WidthProperty, null);
                SplitLyricsBorder.BeginAnimation(HeightProperty, null);
                SplitLyricsBorder.BeginAnimation(Border.CornerRadiusProperty, null);

                SplitLyricsShadow.BeginAnimation(WidthProperty, null);
                SplitLyricsShadow.BeginAnimation(HeightProperty, null);
                SplitLyricsShadow.BeginAnimation(Border.CornerRadiusProperty, null);

                SplitLyricsBorder.Width = targetWidth;
                SplitLyricsBorder.Height = targetHeight;
                SplitLyricsBorder.CornerRadius = new CornerRadius(targetRadius);

                SplitLyricsShadow.Width = targetWidth;
                SplitLyricsShadow.Height = targetHeight;
                SplitLyricsShadow.CornerRadius = new CornerRadius(targetRadius);
                return;
            }

            if (SplitLyricsContainer.Opacity < 0.99)
            {
                var fadeIn = new DoubleAnimation(SplitLyricsContainer.Opacity, 1.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                SplitLyricsContainer.BeginAnimation(OpacityProperty, fadeIn);
            }

            var duration = TimeSpan.FromMilliseconds(320);
            IEasingFunction easing = expanded
                ? new BackEase { Amplitude = 0.15, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseInOut };

            double curWidth = SplitLyricsBorder.ActualWidth > 0 ? SplitLyricsBorder.ActualWidth : (expanded ? 240.0 : 360.0);
            double curHeight = SplitLyricsBorder.ActualHeight > 0 ? SplitLyricsBorder.ActualHeight : (expanded ? 42.0 : 215.0);
            CornerRadius curRadius = SplitLyricsBorder.CornerRadius;

            var widthAnim = new DoubleAnimation(curWidth, targetWidth, duration) { EasingFunction = easing };
            var heightAnim = new DoubleAnimation(curHeight, targetHeight, duration) { EasingFunction = easing };
            var radiusAnim = new CornerRadiusAnimation
            {
                From = curRadius,
                To = new CornerRadius(targetRadius),
                Duration = duration,
                EasingFunction = easing
            };

            var shadowWidthAnim = new DoubleAnimation(SplitLyricsShadow.ActualWidth > 0 ? SplitLyricsShadow.ActualWidth : curWidth, targetWidth, duration) { EasingFunction = easing };
            var shadowHeightAnim = new DoubleAnimation(SplitLyricsShadow.ActualHeight > 0 ? SplitLyricsShadow.ActualHeight : curHeight, targetHeight, duration) { EasingFunction = easing };

            SplitLyricsBorder.BeginAnimation(WidthProperty, widthAnim);
            SplitLyricsBorder.BeginAnimation(HeightProperty, heightAnim);
            SplitLyricsBorder.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);

            SplitLyricsShadow.BeginAnimation(WidthProperty, shadowWidthAnim);
            SplitLyricsShadow.BeginAnimation(HeightProperty, shadowHeightAnim);
            SplitLyricsShadow.BeginAnimation(Border.CornerRadiusProperty, radiusAnim);
        }

        private void AnimateSplitLyricLineChange()
        {
            if (SplitLyricTickerText == null || SplitLyricTickerTranslate == null) return;
            if (!_viewModel.IsSplitLyricsActive || _viewModel.IsSplitLyricsExpanded) return;

            bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            if (isLowMem) return;

            var opacityAnim = new DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var slideAnim = new DoubleAnimation(4.0, 0.0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            SplitLyricTickerText.BeginAnimation(OpacityProperty, opacityAnim);
            SplitLyricTickerTranslate.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }

        private Border? _previousActiveBorder;
        private Border? _previousSplitActiveBorder;

        private void ResetLyricsScroll()
        {
            if (LyricsScrollViewer != null)
            {
                LyricsScrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, null);
                SetAnimatedVerticalOffset(LyricsScrollViewer, 0);
                LyricsScrollViewer.ScrollToVerticalOffset(0);
            }

            if (SplitLyricsScrollViewer != null)
            {
                SplitLyricsScrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, null);
                SetAnimatedVerticalOffset(SplitLyricsScrollViewer, 0);
                SplitLyricsScrollViewer.ScrollToVerticalOffset(0);
            }

            if (_previousActiveBorder != null)
            {
                ResetLineAnimation(_previousActiveBorder);
                _previousActiveBorder = null;
            }

            if (_previousSplitActiveBorder != null)
            {
                ResetLineAnimation(_previousSplitActiveBorder);
                _previousSplitActiveBorder = null;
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

        private void AnimateActiveLyricTransition(FrameworkElement container, bool isSplit = false)
        {
            Border? currentBorder = container as Border;
            if (currentBorder == null && VisualTreeHelper.GetChildrenCount(container) > 0)
            {
                currentBorder = VisualTreeHelper.GetChild(container, 0) as Border;
            }

            if (currentBorder == null) return;

            bool isLowMemory = _settingsService?.Settings?.IsLowMemoryMode ?? false;
            Border? prevBorder = isSplit ? _previousSplitActiveBorder : _previousActiveBorder;

            // In Low Memory Mode: zero animation clocks for ultra-low RAM usage
            if (isLowMemory)
            {
                if (prevBorder != null && prevBorder != currentBorder)
                {
                    ResetLineAnimation(prevBorder);
                }
                if (isSplit) _previousSplitActiveBorder = currentBorder;
                else _previousActiveBorder = currentBorder;
                return;
            }

            // Animate previous active line out: smooth scale down to 1.0 and fade to 0.38
            if (prevBorder != null && prevBorder != currentBorder)
            {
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

            // Animate current active line in: punch pop and settle back to exact 1.0 (no persistent GPU stretch)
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

            if (isSplit) _previousSplitActiveBorder = currentBorder;
            else _previousActiveBorder = currentBorder;
        }

        private void ScrollToActiveLyric()
        {
            if (_viewModel.IsInternalLyricsVisible && LyricsItemsControl != null && LyricsScrollViewer != null)
            {
                ScrollLyricsViewerToActive(LyricsItemsControl, LyricsScrollViewer, false);
            }
            else if (_viewModel.IsSplitLyricsActive && _viewModel.IsSplitLyricsExpanded && SplitLyricsItemsControl != null && SplitLyricsScrollViewer != null)
            {
                ScrollLyricsViewerToActive(SplitLyricsItemsControl, SplitLyricsScrollViewer, true);
            }
        }

        private void ScrollLyricsViewerToActive(ItemsControl itemsControl, ScrollViewer scrollViewer, bool isSplit)
        {
            int activeIdx = _viewModel.ActiveLyricIndex;
            if (activeIdx < 0)
            {
                Border? prev = isSplit ? _previousSplitActiveBorder : _previousActiveBorder;
                if (prev != null)
                {
                    ResetLineAnimation(prev);
                    if (isSplit) _previousSplitActiveBorder = null;
                    else _previousActiveBorder = null;
                }
                return;
            }
            if (activeIdx >= itemsControl.Items.Count) return;

            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    double itemTop = 0;
                    double itemHeight = 32;

                    var container = itemsControl.ItemContainerGenerator.ContainerFromIndex(activeIdx) as FrameworkElement;
                    if (container != null && container.IsLoaded)
                    {
                        var transform = container.TransformToAncestor(itemsControl);
                        var point = transform.Transform(new System.Windows.Point(0, 0));
                        itemTop = point.Y;
                        itemHeight = container.ActualHeight > 0 ? container.ActualHeight : 32;

                        // Smart Direct-Target Animation (runs on 2 items only, never 100+ items)
                        AnimateActiveLyricTransition(container, isSplit);
                    }
                    else
                    {
                        itemTop = activeIdx * 34.0;
                    }

                    double viewportHeight = scrollViewer.ViewportHeight > 0 ? scrollViewer.ViewportHeight : scrollViewer.ActualHeight;
                    double targetOffset = Math.Max(0, itemTop - (viewportHeight / 2.0) + (itemHeight / 2.0));

                    double currentOffset = scrollViewer.VerticalOffset;
                    if (Math.Abs(currentOffset - targetOffset) > 1.0)
                    {
                        scrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, null);
                        SetAnimatedVerticalOffset(scrollViewer, targetOffset);

                        bool isLowMem = _settingsService?.Settings?.IsLowMemoryMode ?? false;
                        if (isLowMem)
                        {
                            scrollViewer.ScrollToVerticalOffset(targetOffset);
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
                            scrollViewer.BeginAnimation(AnimatedVerticalOffsetProperty, scrollAnim);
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

                if (_lyricsWindow != null && _lyricsWindow.IsVisible)
                {
                    _lyricsWindow.UpdateBackdrop();
                }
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
