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

        public bool IsLowMemoryMode { get; set; } = false;

        public bool IsDualActivityEnabled { get; set; } = true;

        public ThemePreset Theme { get; set; } = ThemePreset.DarkObsidian;
    }
}
