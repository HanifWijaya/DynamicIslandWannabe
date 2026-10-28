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

        // --- Step 3: Side Taskbar & Sticky Top Dock Settings ---

        /// <summary>
        /// When true, a custom side dock (vertical taskbar) is shown on the left edge of the screen,
        /// similar to Hyprland/i3 rice setups. Default: true.
        /// </summary>
        public bool IsSideTaskbarEnabled { get; set; } = true;

        /// <summary>
        /// When true, the Dynamic Island is anchored flush to the top bezel (Top = 0).
        /// Pull down beyond 35px threshold to detach into free-floating mode.
        /// </summary>
        public bool IsStickyTopDocked { get; set; } = true;

        /// <summary>
        /// When true, releasing the island within 40px of the top edge will magnetically
        /// snap it back to the bezel (Top = 0) with a spring animation.
        /// </summary>
        public bool AutoSnapToTop { get; set; } = true;

        /// <summary>
        /// When true, displays the Hyprland-style screen outer gaps (black space around monitor edges)
        /// and rounded white canvas frame border as seen in Gambar 2. Default: true.
        /// </summary>
        public bool IsDesktopCanvasFrameEnabled { get; set; } = true;
    }
}
