using System;
using System.IO;
using System.Windows;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);

            AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
            {
                try
                {
                    File.AppendAllText("crash.log", $"[{DateTime.Now}] Domain Unhandled: {ev.ExceptionObject}\n");
                }
                catch { }
            };

            DispatcherUnhandledException += (s, ev) =>
            {
                try
                {
                    File.AppendAllText("crash.log", $"[{DateTime.Now}] Dispatcher Unhandled: {ev.Exception}\n");
                }
                catch { }
                ev.Handled = true;
            };
        }

        private async void Application_Startup(object sender, StartupEventArgs e)
        {
            var settingsService = new SettingsService();
            ThemeService.ApplyTheme(settingsService.Settings.Theme);
            FontService.ApplyFont(settingsService.Settings.SelectedFontFamily);

            var mediaService = new SpotifyMediaService();
            var viewModel = new IslandViewModel(mediaService, settingsService: settingsService);

            var mainWindow = new MainWindow(viewModel, settingsService);
            MainWindow = mainWindow;
            mainWindow.Show();

            if (Array.Exists(e.Args, a => a.Equals("--benchmark-lyrics", StringComparison.OrdinalIgnoreCase)))
            {
                var lines = new System.Collections.Generic.List<DynamicIsland.Models.LyricLine>();
                for (int i = 0; i < 150; i++)
                {
                    lines.Add(new DynamicIsland.Models.LyricLine(TimeSpan.FromSeconds(i * 2), $"Benchmark line {i:D3} - Dynamic Island Lyrics karaoke performance test"));
                }
                var benchmarkLyrics = new DynamicIsland.Models.SongLyrics
                {
                    TrackTitle = "Benchmark Song",
                    ArtistName = "Benchmark Artist",
                    Lines = lines
                };

                viewModel.CurrentTrack = new DynamicIsland.Models.MediaTrackInfo
                {
                    Title = "Benchmark Song",
                    Artist = "Benchmark Artist",
                    IsPlaying = true,
                    Duration = TimeSpan.FromMinutes(5)
                };
                viewModel.IsLyricsModeActive = true;
                viewModel.CurrentLyrics = benchmarkLyrics;
                mainWindow.SetExpandedForTesting(true);

                for (int i = 0; i < 25; i++)
                {
                    await Task.Delay(80);
                    viewModel.ActiveLyricIndex = i;
                }

                DynamicIsland.Helpers.MemoryHelper.TrimWorkingSet();
                await Task.Delay(400);
                DynamicIsland.Helpers.MemoryHelper.TrimWorkingSet();

                var p = System.Diagnostics.Process.GetCurrentProcess();
                double wsMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 2);
                double privMb = Math.Round(p.PrivateMemorySize64 / (1024.0 * 1024.0), 2);
                long gcHeap = GC.GetTotalMemory(false) / (1024 * 1024);

                File.WriteAllText("benchmark_result.txt", $"WS_MB={wsMb};Private_MB={privMb};GC_Heap_MB={gcHeap}");
                Shutdown(0);
                return;
            }

            if (Array.Exists(e.Args, a => a.Equals("--test-dual-capsule", StringComparison.OrdinalIgnoreCase)))
            {
                var testLog = new System.Text.StringBuilder();

                void Assert(bool condition, string message)
                {
                    if (!condition)
                    {
                        testLog.AppendLine($"FAILED: {message}");
                        throw new Exception($"Assertion failed: {message}");
                    }
                    testLog.AppendLine($"PASSED: {message}");
                }

                try
                {
                    settingsService.Settings.IsDualActivityEnabled = true;
                    settingsService.Save(settingsService.Settings);

                    Assert(!viewModel.IsDualActive, "Initial IsDualActive is false");
                    Assert(!viewModel.IsTimerActive, "Initial IsTimerActive is false");

                    // 1. Start Pomodoro
                    viewModel.StartFocusTimerCommand.Execute(25);
                    Assert(viewModel.IsTimerActive, "Timer active after StartFocusTimerCommand");
                    Assert(viewModel.IsDualActive, "IsDualActive is true when timer is active");
                    Assert(viewModel.TimerDisplayTime.Contains("25:00") || viewModel.TimerDisplayTime.Contains("24:59"), "TimerDisplayTime shows 25m");
                    // Ensure pure numbers without emoji or clock prefix
                    Assert(!viewModel.TimerDisplayTime.Contains("⏱"), "TimerDisplayTime has pure numbers without clock icon");

                    await Task.Delay(80);

                    // 2. Add 1 minute
                    viewModel.AddTimerMinuteCommand.Execute(null);
                    Assert(viewModel.TimerDisplayTime.Contains("26:00") || viewModel.TimerDisplayTime.Contains("25:59"), "TimerDisplayTime updated after +1m");

                    // 2b. Add 5 minutes and subtract 5 minutes
                    viewModel.AddTimerMinutesCommand.Execute(5);
                    Assert(viewModel.TimerDisplayTime.Contains("31:00") || viewModel.TimerDisplayTime.Contains("30:59"), "TimerDisplayTime updated after +5m");
                    viewModel.AddTimerMinutesCommand.Execute(-5);
                    Assert(viewModel.TimerDisplayTime.Contains("26:00") || viewModel.TimerDisplayTime.Contains("25:59"), "TimerDisplayTime updated after -5m");

                    // 2c. Custom duration presets (15m, 1m)
                    viewModel.SetCustomDurationCommand.Execute(15);
                    Assert(viewModel.TimerDisplayTime.Contains("15:00") || viewModel.TimerDisplayTime.Contains("14:59"), "TimerDisplayTime updated after 15m preset");
                    Assert(!viewModel.IsTimerRunning, "Timer does NOT auto-play after preset selection (ready state)");
                    Assert(viewModel.TimerRemainingFraction > 0.99, "TimerRemainingFraction is near 1.0 at start");
                    Assert(viewModel.TimerRingArcGeometry != null, "TimerRingArcGeometry is generated");

                    // 2d. 1 minute configuration test (circular progress ring starts 100% full)
                    viewModel.SetCustomDurationCommand.Execute(1);
                    Assert(viewModel.TimerDisplayTime.Contains("01:00") || viewModel.TimerDisplayTime.Contains("1:00"), "TimerDisplayTime updated after 1m preset");
                    Assert(viewModel.TimerRemainingFraction >= 0.99, "1 minute starts at 100% full circle");
                    Assert(viewModel.PomodoroCapsuleLabel == "Timer", "Capsule label is Timer before finish");

                    // 2e. Seconds adjustment & custom editor tests
                    viewModel.AddTimerSecondsCommand.Execute(15);
                    Assert(viewModel.TimerDisplayTime.Contains("01:15") || viewModel.TimerDisplayTime.Contains("1:15"), "TimerDisplayTime updated after +15s");
                    viewModel.AddTimerSecondsCommand.Execute(-15);
                    Assert(viewModel.TimerDisplayTime.Contains("01:00") || viewModel.TimerDisplayTime.Contains("1:00"), "TimerDisplayTime updated after -15s");

                    // 2f. 30s string preset test
                    viewModel.SetCustomDurationCommand.Execute("30s");
                    Assert(viewModel.TimerDisplayTime.Contains("00:30") || viewModel.TimerDisplayTime.Contains("0:30"), "TimerDisplayTime updated after 30s preset");
                    Assert(viewModel.TimerRemainingFraction >= 0.99, "30s preset starts at 100% full circle");

                    // 2g. Custom editor stepper test
                    viewModel.ToggleCustomTimeEditorCommand.Execute(null);
                    Assert(viewModel.IsCustomTimeEditorOpen, "IsCustomTimeEditorOpen is true");
                    viewModel.CustomTimeMinutes = 2;
                    viewModel.CustomTimeSeconds = 45;
                    viewModel.ApplyCustomDurationCommand.Execute(null);
                    Assert(!viewModel.IsCustomTimeEditorOpen, "IsCustomTimeEditorOpen closed after Apply");
                    Assert(viewModel.TimerDisplayTime.Contains("02:45") || viewModel.TimerDisplayTime.Contains("2:45"), "Custom duration 02:45 applied");
                    Assert(viewModel.TimerRemainingFraction >= 0.99, "02:45 custom starts at 100% full circle");

                    // 3. Play explicitly via Toggle
                    viewModel.ToggleTimerCommand.Execute(null);
                    Assert(viewModel.IsTimerRunning, "Timer running after explicit ToggleTimerCommand (Play)");

                    // 4. Pause
                    viewModel.ToggleTimerCommand.Execute(null);
                    Assert(!viewModel.IsTimerRunning, "Timer paused after ToggleTimerCommand");

                    // 4b. Resume
                    viewModel.ToggleTimerCommand.Execute(null);
                    Assert(viewModel.IsTimerRunning, "Timer resumed after second ToggleTimerCommand");

                    // 4c. Test Stopwatch Mode
                    viewModel.StartStopwatchCommand.Execute(null);
                    Assert(viewModel.IsStopwatchMode, "IsStopwatchMode is true after StartStopwatchCommand");
                    Assert(viewModel.TimerModeTitle == "Stopwatch", "TimerModeTitle is Stopwatch");
                    Assert(viewModel.TimerStatusText == "Stopwatch", "TimerStatusText is Stopwatch when running");
                    Assert(viewModel.IsTimerRunning, "Stopwatch is actively running");

                    // 5. In-App Settings toggle
                    settingsService.Settings.IsDualActivityEnabled = false;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(80);
                    Assert(!viewModel.IsDualActive, "IsDualActive is false when disabled in Settings");

                    settingsService.Settings.IsDualActivityEnabled = true;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(80);
                    Assert(viewModel.IsDualActive, "IsDualActive restored when enabled in Settings");

                    // 6. Test Activity Switcher & Launcher Tray
                    viewModel.ToggleLauncherTrayCommand.Execute(null);
                    Assert(viewModel.IsLauncherTrayActive, "IsLauncherTrayActive is true after ToggleLauncherTrayCommand");

                    viewModel.SwitchToPomodoroCommand.Execute(null);
                    Assert(viewModel.IsPomodoroViewActive, "IsPomodoroViewActive is true after SwitchToPomodoroCommand");

                    viewModel.SwitchToNowPlayingCommand.Execute(null);
                    Assert(viewModel.CurrentViewMode == DynamicIsland.ViewModels.ActiveViewMode.NowPlaying, "CurrentViewMode is NowPlaying after SwitchToNowPlayingCommand");

                    viewModel.ToggleLauncherTrayCommand.Execute(null);
                    Assert(viewModel.IsLauncherTrayActive, "IsLauncherTrayActive is true after second Toggle");
                    viewModel.ToggleLauncherTrayCommand.Execute(null);
                    Assert(viewModel.CurrentViewMode == DynamicIsland.ViewModels.ActiveViewMode.Auto, "CurrentViewMode returns to Auto");

                    viewModel.SwitchToIdleCommand.Execute(null);
                    Assert(viewModel.IsIdleViewModeActive, "IsIdleViewModeActive is true after SwitchToIdleCommand");
                    Assert(viewModel.CurrentViewMode == DynamicIsland.ViewModels.ActiveViewMode.Idle, "CurrentViewMode is Idle");

                    // 7. Dismiss
                    viewModel.DismissTimerCommand.Execute(null);
                    Assert(!viewModel.IsTimerActive, "Timer is inactive after Dismiss");
                    Assert(!viewModel.IsDualActive, "IsDualActive is false after Dismiss");

                    // 8. Phase 3: Custom Idle Widget Selector tests
                    settingsService.Settings.IdleWidget = DynamicIsland.Models.IdleWidgetType.DigitalClock;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);
                    Assert(viewModel.IsIdleWidgetClock, "Default Idle Widget is Clock");
                    Assert(!string.IsNullOrEmpty(viewModel.IdleTimeText), "IdleTimeText is populated");

                    settingsService.Settings.IdleWidget = DynamicIsland.Models.IdleWidgetType.SystemPerformance;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);
                    Assert(viewModel.IsIdleWidgetSystem, "Idle Widget switched to SystemPerformance");
                    Assert(!string.IsNullOrEmpty(viewModel.IdleCpuRamText), "IdleCpuRamText is populated with live stats");
                    Assert(viewModel.DualCapsuleWidgetText.StartsWith("⚡"), "DualCapsuleWidgetText uses CPU prefix for System widget");

                    settingsService.Settings.IdleWidget = DynamicIsland.Models.IdleWidgetType.Weather;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);
                    Assert(viewModel.IsIdleWidgetWeather, "Idle Widget switched to Weather");
                    Assert(!string.IsNullOrEmpty(viewModel.IdleWeatherText), "IdleWeatherText is populated with weather condition");

                    settingsService.Settings.IdleWidget = DynamicIsland.Models.IdleWidgetType.CalendarDate;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);
                    Assert(viewModel.IsIdleWidgetCalendar, "Idle Widget switched to CalendarDate");
                    Assert(!string.IsNullOrEmpty(viewModel.IdleCalendarDateText), "IdleCalendarDateText is populated with date");

                    // 9. Phase 3: Windows Notification Banner tests
                    settingsService.Settings.IsNotificationBannerEnabled = true;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);

                    Assert(!viewModel.IsNotificationActive, "Notification banner is initially inactive");
                    viewModel.TestNotificationCommand.Execute(null);
                    Assert(viewModel.IsNotificationActive, "Notification banner active after TestNotificationCommand");
                    Assert(viewModel.ActiveNotification != null, "ActiveNotification is not null");
                    Assert(viewModel.ActiveNotification?.AppName == "Discord", "Notification AppName is Discord");
                    Assert(viewModel.ActiveNotification?.FormattedHeader.Contains("Discord") ?? false, "FormattedHeader contains Discord");
                    Assert(viewModel.ActiveNotification?.FormattedHeader.Contains("Hanif") ?? false, "FormattedHeader contains sender");

                    viewModel.DismissNotificationCommand.Execute(null);
                    Assert(!viewModel.IsNotificationActive, "Notification banner inactive after DismissNotificationCommand");
                    Assert(viewModel.ActiveNotification == null, "ActiveNotification is null after dismiss");

                    // 10. Test Notification Banner disabled via settings
                    settingsService.Settings.IsNotificationBannerEnabled = false;
                    settingsService.Save(settingsService.Settings);
                    await Task.Delay(50);
                    viewModel.TestNotificationCommand.Execute(null);
                    Assert(!viewModel.IsNotificationActive, "Notification banner suppressed when disabled in settings");

                    // 11. Test Media Volume Slider & Mute Toggle
                    int savedVol = viewModel.VolumePercent;
                    bool savedMuted = viewModel.IsMuted;

                    viewModel.SetVolume(72);
                    Assert(viewModel.VolumePercent == 72, "VolumePercent updated to 72");
                    Assert(viewModel.VolumeTooltip.Contains("72%"), "VolumeTooltip reflects 72%");
                    Assert(viewModel.VolumeIconGeometry != null, "VolumeIconGeometry is present");

                    viewModel.ToggleMuteCommand.Execute(null);
                    Assert(viewModel.IsMuted, "IsMuted is true after ToggleMuteCommand");
                    Assert(viewModel.VolumeTooltip.Contains("Muted"), "VolumeTooltip reflects Muted state");

                    viewModel.ToggleMuteCommand.Execute(null);
                    Assert(!viewModel.IsMuted, "IsMuted is false after second ToggleMuteCommand");

                    // 11b. Test Per-App Media Volume (e.g. Spotify)
                    viewModel.CurrentTrack = new DynamicIsland.Models.MediaTrackInfo
                    {
                        Title = "Test Song",
                        Artist = "Test Artist",
                        AppDisplayName = "Spotify",
                        SourceApp = "Spotify.exe",
                        IsPlaying = true,
                        Duration = TimeSpan.FromMinutes(3)
                    };
                    Assert(viewModel.HasActiveTrack, "HasActiveTrack is true for media");
                    viewModel.SetVolume(85);
                    Assert(viewModel.VolumePercent == 85, "VolumePercent updated to 85 for Spotify");
                    Assert(viewModel.VolumeTooltip.Contains("Spotify Volume: 85%"), "VolumeTooltip includes app name Spotify");
                    viewModel.ToggleMuteCommand.Execute(null);
                    Assert(viewModel.IsMuted, "IsMuted is true after ToggleMuteCommand on app");
                    Assert(viewModel.VolumeTooltip.Contains("Spotify Volume: Muted (85%)"), "VolumeTooltip reflects Spotify muted state");
                    viewModel.ToggleMuteCommand.Execute(null);
                    Assert(!viewModel.IsMuted, "IsMuted is false after second ToggleMuteCommand on app");
                    viewModel.CurrentTrack = null;

                    // Restore initial volume
                    viewModel.SetVolume(savedVol);
                    if (savedMuted) viewModel.ToggleMuteCommand.Execute(null);

                    // 12. Test Locked Expand Toggle
                    Assert(!viewModel.IsExpandLocked, "Initial IsExpandLocked is false");
                    Assert(viewModel.LockExpandTooltip.Contains("Kunci Mode Expand"), "LockExpandTooltip suggests locking");
                    viewModel.ToggleLockExpandCommand.Execute(null);
                    Assert(viewModel.IsExpandLocked, "IsExpandLocked is true after ToggleLockExpandCommand");
                    Assert(settingsService.Settings.IsExpandLocked, "Settings.IsExpandLocked is true");
                    Assert(viewModel.LockExpandTooltip.Contains("Terkunci"), "LockExpandTooltip reflects locked state");
                    viewModel.ToggleLockExpandCommand.Execute(null);
                    Assert(!viewModel.IsExpandLocked, "IsExpandLocked is false after second toggle");
                    Assert(!settingsService.Settings.IsExpandLocked, "Settings.IsExpandLocked restored to false");

                    // Reset back to enabled & digital clock
                    settingsService.Settings.IsNotificationBannerEnabled = true;
                    settingsService.Settings.IdleWidget = DynamicIsland.Models.IdleWidgetType.DigitalClock;
                    settingsService.Save(settingsService.Settings);

                    testLog.AppendLine("ALL_DUAL_CAPSULE_TESTS_SUCCESSFUL");
                    File.WriteAllText("test_dual_result.txt", testLog.ToString());
                    Shutdown(0);
                    return;
                }
                catch (Exception ex)
                {
                    testLog.AppendLine($"EXCEPTION: {ex.Message}");
                    File.WriteAllText("test_dual_result.txt", testLog.ToString());
                    Shutdown(1);
                    return;
                }
            }

            await viewModel.InitializeAsync();

            DynamicIsland.Helpers.MemoryHelper.TrimMemoryAsync(1000);
        }
    }
}
