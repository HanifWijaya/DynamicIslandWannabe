using System;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Models
{
    public enum MediaSourceType
    {
        Unknown,
        Spotify,
        AppleMusic,
        YouTube,
        Browser,
        Vlc,
        MediaPlayer
    }

    public class MediaTrackInfo
    {
        public string Title { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string AlbumTitle { get; set; } = string.Empty;
        public BitmapSource? Thumbnail { get; set; }
        public bool IsPlaying { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration { get; set; }
        public string SourceApp { get; set; } = string.Empty;
        public MediaSourceType SourceType { get; set; } = MediaSourceType.Unknown;
        public string AppDisplayName { get; set; } = string.Empty;

        public bool IsEmpty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Artist);
    }
}
