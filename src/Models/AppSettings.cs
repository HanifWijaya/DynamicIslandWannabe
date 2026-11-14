using System;
using System.Collections.Generic;

namespace DynamicIsland.Models
{
    public enum OverlayMode
    {
        AllApps = 0,
        Whitelist = 1,
        Blacklist = 2
    }

    public enum IdleWidgetType
    {
        DigitalClock = 0,
        SystemPerformance = 1,
        Weather = 2,
        CalendarDate = 3
    }

    public class AppSettings
    {
        public OverlayMode Mode { get; set; } = OverlayMode.AllApps;

        /// <summary>
        /// List of target process names without .exe extension (e.g., "chrome", "discord", "code").
        /// </summary>
        public List<string> TargetProcesses { get; set; } = new()
        {
            "chrome",
            "msedge",
            "spotify",
            "code",
            "discord"
        };

        public bool AutoFadeFullscreen { get; set; } = true;

        public bool Use24HourClock { get; set; } = true;

        public bool IsPositionLocked { get; set; } = false;

        public bool IsExpandLocked { get; set; } = false;

        public bool IsLowMemoryMode { get; set; } = false;

        public bool IsDualActivityEnabled { get; set; } = true;

        /// <summary>
        /// Timeout in seconds before File Tray auto-closes to Standby when idle (0 = Never / Disabled).
        /// </summary>
        public int FileTrayAutoCloseSeconds { get; set; } = 30;

        /// <summary>
        /// Whether File Tray preserves staged items across app restarts and Windows reboots.
        /// </summary>
        public bool PersistFileTrayItems { get; set; } = true;

        /// <summary>
        /// Whether Split-Island Lyrics Pill is enabled when playing tracks with synced lyrics (Milestone 2.3).
        /// </summary>
        public bool IsSplitLyricsEnabled { get; set; } = true;

        public IdleWidgetType IdleWidget { get; set; } = IdleWidgetType.DigitalClock;

        public bool IsNotificationBannerEnabled { get; set; } = true;

        public ThemePreset Theme { get; set; } = ThemePreset.DarkObsidian;

        public string SelectedFontFamily { get; set; } = "Coolvetica";

        public bool UseSystemFont { get; set; } = false;

        public string ICalFeedUrl { get; set; } = string.Empty;

        public int CalendarReminderMinutesBefore { get; set; } = 5;

        public int CalendarSyncIntervalMinutes { get; set; } = 30;

        public bool AutoSyncCalendarOnStartup { get; set; } = true;

        // Google Calendar Two-Way Sync (OAuth 2.0 REST API v3)
        public bool IsGoogleCalendarEnabled { get; set; } = false;
        public string GoogleClientId { get; set; } = string.Empty;
        public string GoogleClientSecret { get; set; } = string.Empty;
        public string GoogleRefreshTokenEncrypted { get; set; } = string.Empty;
        public string GoogleConnectedEmail { get; set; } = string.Empty;
        public string GoogleCalendarId { get; set; } = "primary";
        public int GoogleCalendarSyncIntervalMinutes { get; set; } = 15;
        public bool AutoPushNewEventsToGoogle { get; set; } = true;
    }
}
