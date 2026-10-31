namespace DynamicIsland.Models
{
    public enum IslandState
    {
        Idle,               // No media playing or Spotify inactive
        Compact,            // Playing media, compact pill view
        Expanded,           // Hovered/clicked, large interactive controller
        Pomodoro,           // Dedicated Pomodoro countdown compact capsule (from pomodorexample.png)
        PomodoroExpanded,   // Dedicated interactive Pomodoro full card with custom time settings
        LauncherTray,       // App switcher tray (from example.png)
        FileTray,           // Drag-and-drop staging shelf (Milestone 2.1)
        Schedule            // Interactive Calendar & Daily Schedule Card (Milestone 2.6)
    }
}
