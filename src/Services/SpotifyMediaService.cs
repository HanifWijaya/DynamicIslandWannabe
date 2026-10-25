using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class SpotifyMediaService : ISpotifyMediaService
    {
        private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
        private GlobalSystemMediaTransportControlsSession? _activeSession;
        private readonly System.Timers.Timer _timelineTimer;
        private readonly System.Timers.Timer _reconnectTimer;
        private ShuffleMode _currentShuffleMode = ShuffleMode.Off;

        public event EventHandler<MediaTrackInfo>? TrackChanged;
        public event EventHandler<bool>? PlaybackStateChanged;
        public event EventHandler<TimeSpan>? PositionChanged;
        public event EventHandler<ShuffleMode>? ShuffleModeChanged;

        public MediaTrackInfo? CurrentTrack { get; private set; }
        public bool IsPlaying { get; private set; }
        public ShuffleMode CurrentShuffleMode => _currentShuffleMode;

        public SpotifyMediaService()
        {
            _timelineTimer = new System.Timers.Timer(500);
            _timelineTimer.Elapsed += TimelineTimer_Elapsed;
            _timelineTimer.AutoReset = true;

            _reconnectTimer = new System.Timers.Timer(4000);
            _reconnectTimer.Elapsed += async (_, _) =>
            {
                if (_activeSession == null && _sessionManager != null)
                {
                    await UpdateActiveSessionAsync();
                }
            };
            _reconnectTimer.AutoReset = true;
            _reconnectTimer.Start();
        }

        public async Task InitializeAsync()
        {
            try
            {
                _sessionManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                if (_sessionManager != null)
                {
                    _sessionManager.CurrentSessionChanged += OnCurrentSessionChanged;
                    _sessionManager.SessionsChanged += OnSessionsChanged;
                    await UpdateActiveSessionAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Init Error: {ex.Message}");
            }
        }

        private void TimelineTimer_Elapsed(object? sender, ElapsedEventArgs e)
        {
            if (!IsPlaying || CurrentTrack == null || CurrentTrack.Duration <= TimeSpan.Zero) return;

            try
            {
                TimeSpan currentPos = CurrentTrack.Position + TimeSpan.FromMilliseconds(500);

                if (_activeSession != null)
                {
                    var timeline = _activeSession.GetTimelineProperties();
                    if (timeline != null && timeline.LastUpdatedTime != default)
                    {
                        var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                        if (elapsed >= TimeSpan.Zero)
                        {
                            currentPos = timeline.Position + elapsed;
                        }
                    }
                }

                if (currentPos > CurrentTrack.Duration)
                    currentPos = CurrentTrack.Duration;
                if (currentPos < TimeSpan.Zero)
                    currentPos = TimeSpan.Zero;

                CurrentTrack.Position = currentPos;
                PositionChanged?.Invoke(this, currentPos);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] TimelineTimer Error: {ex.Message}");
            }
        }

        private async void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        {
            await UpdateActiveSessionAsync();
        }

        private async void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
        {
            await UpdateActiveSessionAsync();
        }

        private async Task UpdateActiveSessionAsync()
        {
            if (_sessionManager == null) return;

            try
            {
                var sessions = _sessionManager.GetSessions();
                
                // Prioritize Spotify session if available, else use current active session
                var spotifySession = sessions.FirstOrDefault(s =>
                    s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0);

                var targetSession = spotifySession ?? _sessionManager.GetCurrentSession();

                if (_activeSession != targetSession)
                {
                    DetachCurrentSession();
                    _activeSession = targetSession;
                    AttachCurrentSession();
                }

                await RefreshMediaInfoAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Update Session Error: {ex.Message}");
            }
        }

        private void AttachCurrentSession()
        {
            if (_activeSession == null) return;

            try
            {
                _activeSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Attach Error: {ex.Message}");
            }
        }

        private void DetachCurrentSession()
        {
            if (_activeSession == null) return;

            try
            {
                _activeSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _activeSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _activeSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Detach Error: {ex.Message}");
            }
            finally
            {
                _activeSession = null;
            }
        }

        private async void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
        {
            await RefreshMediaInfoAsync();
        }

        private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
        {
            UpdatePlaybackState();
        }

        private void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
        {
            UpdateTimeline();
        }

        private async Task RefreshMediaInfoAsync()
        {
            if (_activeSession == null)
            {
                CurrentTrack = null;
                IsPlaying = false;
                _timelineTimer.Stop();
                TrackChanged?.Invoke(this, new MediaTrackInfo());
                PlaybackStateChanged?.Invoke(this, false);
                return;
            }

            try
            {
                var mediaProps = await _activeSession.TryGetMediaPropertiesAsync();
                var playbackInfo = _activeSession.GetPlaybackInfo();
                var timeline = _activeSession.GetTimelineProperties();

                bool isPlaying = playbackInfo?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                string newTitle = mediaProps?.Title ?? string.Empty;
                bool isNewTrack = CurrentTrack != null && !string.Equals(CurrentTrack.Title, newTitle, StringComparison.OrdinalIgnoreCase);

                var pos = isNewTrack ? TimeSpan.Zero : (timeline?.Position ?? TimeSpan.Zero);
                if (!isNewTrack && isPlaying && timeline != null && timeline.LastUpdatedTime != default)
                {
                    var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                    if (elapsed >= TimeSpan.Zero) pos += elapsed;
                    if (timeline.EndTime > TimeSpan.Zero && pos > timeline.EndTime) pos = timeline.EndTime;
                }

                var trackInfo = new MediaTrackInfo
                {
                    Title = newTitle,
                    Artist = mediaProps?.Artist ?? string.Empty,
                    AlbumTitle = mediaProps?.AlbumTitle ?? string.Empty,
                    SourceApp = _activeSession.SourceAppUserModelId,
                    Duration = timeline?.EndTime ?? TimeSpan.Zero,
                    Position = pos,
                    IsPlaying = isPlaying
                };

                IsPlaying = isPlaying;
                if (IsPlaying) _timelineTimer.Start();
                else _timelineTimer.Stop();

                if (mediaProps?.Thumbnail != null)
                {
                    trackInfo.Thumbnail = await LoadThumbnailAsync(mediaProps.Thumbnail);
                }

                UpdateShuffleStateFromPlaybackInfo(playbackInfo);

                CurrentTrack = trackInfo;
                TrackChanged?.Invoke(this, trackInfo);
                PositionChanged?.Invoke(this, trackInfo.Position);
                PlaybackStateChanged?.Invoke(this, IsPlaying);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Refresh Error: {ex.Message}");
            }
        }

        private void UpdatePlaybackState()
        {
            if (_activeSession == null) return;

            try
            {
                var playbackInfo = _activeSession.GetPlaybackInfo();
                if (playbackInfo != null)
                {
                    bool newIsPlaying = playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    if (CurrentTrack != null)
                    {
                        CurrentTrack.IsPlaying = newIsPlaying;
                    }
                    IsPlaying = newIsPlaying;
                    if (IsPlaying) _timelineTimer.Start();
                    else _timelineTimer.Stop();

                    if (CurrentTrack != null)
                    {
                        var timeline = _activeSession.GetTimelineProperties();
                        if (timeline != null)
                        {
                            var pos = timeline.Position;
                            if (newIsPlaying && timeline.LastUpdatedTime != default)
                            {
                                var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                                if (elapsed >= TimeSpan.Zero) pos += elapsed;
                            }
                            if (timeline.EndTime > TimeSpan.Zero && pos > timeline.EndTime) pos = timeline.EndTime;
                            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;

                            CurrentTrack.Position = pos;
                            PositionChanged?.Invoke(this, pos);
                        }
                    }

                    UpdateShuffleStateFromPlaybackInfo(playbackInfo);

                    PlaybackStateChanged?.Invoke(this, IsPlaying);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Playback Error: {ex.Message}");
            }
        }

        private void UpdateShuffleStateFromPlaybackInfo(GlobalSystemMediaTransportControlsSessionPlaybackInfo? playbackInfo)
        {
            if (playbackInfo?.IsShuffleActive == true)
            {
                // If GSMTC reports shuffle active and we are currently Off, sync to Random
                if (_currentShuffleMode == ShuffleMode.Off)
                {
                    _currentShuffleMode = ShuffleMode.Random;
                    ShuffleModeChanged?.Invoke(this, _currentShuffleMode);
                }
            }
            else if (playbackInfo?.IsShuffleActive == false)
            {
                // If GSMTC reports shuffle inactive, sync to Off
                if (_currentShuffleMode != ShuffleMode.Off)
                {
                    _currentShuffleMode = ShuffleMode.Off;
                    ShuffleModeChanged?.Invoke(this, _currentShuffleMode);
                }
            }
        }

        private void UpdateTimeline()
        {
            if (_activeSession == null || CurrentTrack == null) return;

            try
            {
                var timeline = _activeSession.GetTimelineProperties();
                if (timeline != null)
                {
                    var pos = timeline.Position;
                    if (IsPlaying && timeline.LastUpdatedTime != default)
                    {
                        var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                        if (elapsed >= TimeSpan.Zero) pos += elapsed;
                    }
                    if (timeline.EndTime > TimeSpan.Zero && pos > timeline.EndTime) pos = timeline.EndTime;
                    if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;

                    CurrentTrack.Position = pos;
                    CurrentTrack.Duration = timeline.EndTime;
                    PositionChanged?.Invoke(this, pos);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Timeline Error: {ex.Message}");
            }
        }

        private async Task<BitmapSource?> LoadThumbnailAsync(IRandomAccessStreamReference thumbnailRef)
        {
            try
            {
                using var stream = await thumbnailRef.OpenReadAsync();
                using var netStream = stream.AsStreamForRead();

                using var memoryStream = new MemoryStream();
                await netStream.CopyToAsync(memoryStream);
                byte[] bytes = memoryStream.ToArray();

                if (bytes.Length == 0) return null;

                if (Application.Current != null)
                {
                    return await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        using var ms = new MemoryStream(bytes);
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.DecodePixelWidth = 96;
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.StreamSource = ms;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        return (BitmapSource)bitmap;
                    });
                }
                else
                {
                    using var ms = new MemoryStream(bytes);
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.DecodePixelWidth = 96;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = ms;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Thumbnail Load Error: {ex.Message}");
                return null;
            }
        }

        public async Task TogglePlayPauseAsync()
        {
            if (_activeSession != null)
            {
                try
                {
                    await _activeSession.TryTogglePlayPauseAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Toggle Error: {ex.Message}");
                }
            }
        }

        public async Task NextAsync()
        {
            if (_activeSession != null)
            {
                try
                {
                    await _activeSession.TrySkipNextAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] SkipNext Error: {ex.Message}");
                }
            }
        }

        public async Task PreviousAsync()
        {
            if (_activeSession != null)
            {
                try
                {
                    await _activeSession.TrySkipPreviousAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] SkipPrev Error: {ex.Message}");
                }
            }
        }

        public async Task SeekAsync(TimeSpan position)
        {
            if (_activeSession != null)
            {
                try
                {
                    await _activeSession.TryChangePlaybackPositionAsync(position.Ticks);
                    if (CurrentTrack != null)
                    {
                        CurrentTrack.Position = position;
                        PositionChanged?.Invoke(this, position);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] Seek Error: {ex.Message}");
                }
            }
        }

        public async Task CycleShuffleModeAsync()
        {
            var nextMode = _currentShuffleMode switch
            {
                ShuffleMode.Off => ShuffleMode.Random,
                ShuffleMode.Random => ShuffleMode.Smart,
                ShuffleMode.Smart => ShuffleMode.Off,
                _ => ShuffleMode.Off
            };

            await SetShuffleModeAsync(nextMode);
        }

        public async Task SetShuffleModeAsync(ShuffleMode mode)
        {
            _currentShuffleMode = mode;
            ShuffleModeChanged?.Invoke(this, _currentShuffleMode);

            if (_activeSession != null)
            {
                try
                {
                    bool requestActive = mode != ShuffleMode.Off;
                    await _activeSession.TryChangeShuffleActiveAsync(requestActive);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SpotifyMediaService] SetShuffle Error: {ex.Message}");
                }
            }
        }
    }
}
