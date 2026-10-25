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
        event EventHandler<ShuffleMode>? ShuffleModeChanged;

        MediaTrackInfo? CurrentTrack { get; }
        bool IsPlaying { get; }
        ShuffleMode CurrentShuffleMode { get; }

        Task InitializeAsync();
        Task TogglePlayPauseAsync();
        Task NextAsync();
        Task PreviousAsync();
        Task SeekAsync(TimeSpan position);
        Task CycleShuffleModeAsync();
        Task SetShuffleModeAsync(ShuffleMode mode);
    }
}
