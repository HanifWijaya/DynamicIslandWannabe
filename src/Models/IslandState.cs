namespace DynamicIsland.Models
{
    public enum IslandState
    {
        Idle,       // No media playing or Spotify inactive
        Compact,    // Playing media, compact pill view
        Expanded    // Hovered/clicked, large interactive controller
    }
}
