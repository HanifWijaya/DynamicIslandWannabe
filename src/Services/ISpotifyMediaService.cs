using System;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface ISpotifyMediaService
    {
        event EventHandler<MediaTrackInfo>? TrackChanged;
        event EventHandler<bool>? PlaybackStateChanged;
        event EventHandler<TimeSpan>? PositionChanged;

        MediaTrackInfo? CurrentTrack { get; }
        bool IsPlaying { get; }

        Task InitializeAsync();
        Task TogglePlayPauseAsync();
        Task NextAsync();
        Task PreviousAsync();
        Task SeekAsync(TimeSpan position);
    }
}
