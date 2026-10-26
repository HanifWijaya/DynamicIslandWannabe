namespace DynamicIsland.Models
{
    public enum IslandState
    {
        Idle,               // No media playing or Spotify inactive
        Compact,            // Playing media, compact pill view
        Expanded,           // Hovered/clicked, large interactive controller
        Pomodoro,           // Dedicated Pomodoro countdown compact capsule (from pomodorexample.png)
        PomodoroExpanded,   // Dedicated interactive Pomodoro full card with custom time settings
        LauncherTray        // App switcher tray (from example.png)
    }
}
