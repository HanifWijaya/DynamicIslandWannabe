using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class MainWindow
    {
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

            // Immediately close active notification banner so it never collides or overlaps with HUD
            if (_isShowingNotification)
            {
                _notificationTimer.Stop();
                _isShowingNotification = false;
                NotificationBannerView.Visibility = Visibility.Collapsed;
                _viewModel.ActiveNotification = null;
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
                    double volPct = Math.Clamp(e.IsMuted ? 0 : e.ValuePercent, 0, 100);
                    HudProgressFilledCol.Width = new GridLength(volPct, GridUnitType.Star);
                    HudProgressUnfilledCol.Width = new GridLength(100.0 - volPct, GridUnitType.Star);
                    HudProgressFill.Visibility = volPct > 0 ? Visibility.Visible : Visibility.Collapsed;
                    HudValueText.Text = e.Title;
                    break;

                case HudType.Brightness:
                    HudIcon.Data = (Geometry)FindResource("BrightnessIconGeometry");
                    HudBarContainer.Visibility = Visibility.Visible;
                    HudSubtitleText.Visibility = Visibility.Collapsed;
                    double briPct = Math.Clamp(e.ValuePercent, 0, 100);
                    HudProgressFilledCol.Width = new GridLength(briPct, GridUnitType.Star);
                    HudProgressUnfilledCol.Width = new GridLength(100.0 - briPct, GridUnitType.Star);
                    HudProgressFill.Visibility = briPct > 0 ? Visibility.Visible : Visibility.Collapsed;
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
            // Never disrupt or cover the island while the user is actively sliding volume!
            if (_viewModel.IsDraggingVolume) return;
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
                DropZoneView.Visibility = Visibility.Collapsed;
                HudView.Visibility = Visibility.Collapsed;
                NotificationBannerView.Visibility = Visibility.Visible;
                NotificationBannerView.Opacity = 1.0;

                _notificationTimer.Stop();
                _notificationTimer.Interval = TimeSpan.FromSeconds(4.5);
                _notificationTimer.Start();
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
            if (_viewModel.ActiveNotification?.AppName == "File Shelf")
            {
                HideNotificationBanner();
                _viewModel.CurrentViewMode = ActiveViewMode.FileTray;
                _viewModel.CurrentState = IslandState.FileTray;
                e.Handled = true;
                return;
            }
            HideNotificationBanner();
        }
    }
}
