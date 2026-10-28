using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class SpotifyMediaService : ISpotifyMediaService, IMediaService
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

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_RESTORE = 9;

        public SpotifyMediaService()
        {
            _timelineTimer = new System.Timers.Timer(500);
            _timelineTimer.Elapsed += TimelineTimer_Elapsed;
            _timelineTimer.AutoReset = true;

            // Universal session scanner: detects switches between Spotify, YouTube/Browser, Apple Music, VLC, etc.
            _reconnectTimer = new System.Timers.Timer(2000);
            _reconnectTimer.Elapsed += async (_, _) =>
            {
                if (_sessionManager != null)
                {
                    await CheckForActivePlayingSessionAsync();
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Init Error: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] TimelineTimer Error: {ex.Message}");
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

        private async Task CheckForActivePlayingSessionAsync()
        {
            if (_sessionManager == null) return;

            try
            {
                var sessions = _sessionManager.GetSessions();
                var best = PickBestSession(sessions);
                if (best != _activeSession)
                {
                    await UpdateActiveSessionAsync();
                }
            }
            catch { }
        }

        private GlobalSystemMediaTransportControlsSession? PickBestSession(IReadOnlyList<GlobalSystemMediaTransportControlsSession>? sessions)
        {
            if (sessions == null || sessions.Count == 0) return null;

            // 1. If currently attached session is still actively playing, stick with it
            if (_activeSession != null && sessions.Contains(_activeSession))
            {
                try
                {
                    var pb = _activeSession.GetPlaybackInfo();
                    if (pb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return _activeSession;
                    }
                }
                catch { }
            }

            // 2. Check if Windows' system CurrentSession is Playing
            try
            {
                var current = _sessionManager?.GetCurrentSession();
                if (current != null)
                {
                    var curPb = current.GetPlaybackInfo();
                    if (curPb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return current;
                    }
                }
            }
            catch { }

            // 3. Find any other session across Windows that is actively Playing (e.g. YouTube in Chrome/Edge, Apple Music, VLC)
            foreach (var session in sessions)
            {
                try
                {
                    var pb = session.GetPlaybackInfo();
                    if (pb?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return session;
                    }
                }
                catch { }
            }

            // 4. If no session is currently playing:
            // Keep the current attached session alive so paused playback info stays visible
            if (_activeSession != null && sessions.Contains(_activeSession))
            {
                return _activeSession;
            }

            // 5. Fallback to Windows' current session
            try
            {
                var current = _sessionManager?.GetCurrentSession();
                if (current != null) return current;
            }
            catch { }

            // 6. Fallback to first session
            return sessions.FirstOrDefault();
        }

        private async Task UpdateActiveSessionAsync()
        {
            if (_sessionManager == null) return;

            try
            {
                var sessions = _sessionManager.GetSessions();
                var targetSession = PickBestSession(sessions);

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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Update Session Error: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Attach Error: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Detach Error: {ex.Message}");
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
                // Dispose old thumbnail to free GC heap when there's no active session
                if (CurrentTrack?.Thumbnail != null)
                {
                    CurrentTrack = null;
                    DynamicIsland.Helpers.MemoryHelper.TrimWorkingSet();
                }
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
                string rawTitle = mediaProps?.Title ?? string.Empty;
                string rawArtist = mediaProps?.Artist ?? string.Empty;
                string sourceApp = _activeSession.SourceAppUserModelId ?? string.Empty;

                var (sourceType, appDisplayName, cleanTitle, cleanArtist) = ParseMediaMetadata(sourceApp, rawTitle, rawArtist);

                bool isNewTrack = CurrentTrack != null && !string.Equals(CurrentTrack.Title, cleanTitle, StringComparison.OrdinalIgnoreCase);

                var pos = isNewTrack ? TimeSpan.Zero : (timeline?.Position ?? TimeSpan.Zero);
                if (!isNewTrack && isPlaying && timeline != null && timeline.LastUpdatedTime != default)
                {
                    var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                    if (elapsed >= TimeSpan.Zero) pos += elapsed;
                    if (timeline.EndTime > TimeSpan.Zero && pos > timeline.EndTime) pos = timeline.EndTime;
                }

                var trackInfo = new MediaTrackInfo
                {
                    Title = cleanTitle,
                    Artist = cleanArtist,
                    AlbumTitle = mediaProps?.AlbumTitle ?? string.Empty,
                    SourceApp = sourceApp,
                    SourceType = sourceType,
                    AppDisplayName = appDisplayName,
                    Duration = timeline?.EndTime ?? TimeSpan.Zero,
                    Position = pos,
                    IsPlaying = isPlaying
                };

                IsPlaying = isPlaying;
                if (IsPlaying) _timelineTimer.Start();
                else
                {
                    _timelineTimer.Stop();
                    // Trim working set when music pauses/stops to free GPU/GDI memory
                    DynamicIsland.Helpers.MemoryHelper.TrimMemoryAsync(500);
                }

                if (mediaProps?.Thumbnail != null)
                {
                    // Null out old thumbnail first to allow GC to collect the old bitmap before loading new one
                    if (isNewTrack && CurrentTrack?.Thumbnail != null)
                    {
                        CurrentTrack.Thumbnail = null;
                    }
                    trackInfo.Thumbnail = await LoadThumbnailAsync(mediaProps.Thumbnail);
                }
                else if (isNewTrack)
                {
                    // New track has no thumbnail - ensure old bitmap reference is dropped
                    if (CurrentTrack?.Thumbnail != null) CurrentTrack.Thumbnail = null;
                }

                UpdateShuffleStateFromPlaybackInfo(playbackInfo);

                CurrentTrack = trackInfo;
                TrackChanged?.Invoke(this, trackInfo);
                PositionChanged?.Invoke(this, trackInfo.Position);
                PlaybackStateChanged?.Invoke(this, IsPlaying);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Refresh Error: {ex.Message}");
            }
        }

        private static (MediaSourceType sourceType, string appDisplayName, string cleanTitle, string cleanArtist)
            ParseMediaMetadata(string sourceApp, string rawTitle, string rawArtist)
        {
            string lowerApp = (sourceApp ?? "").ToLowerInvariant();
            MediaSourceType sourceType = MediaSourceType.Unknown;
            string appDisplayName = "Media Player";

            if (lowerApp.Contains("spotify"))
            {
                sourceType = MediaSourceType.Spotify;
                appDisplayName = "Spotify";
            }
            else if (lowerApp.Contains("applemusic") || lowerApp.Contains("apple music") || lowerApp.Contains("appleinc.applemusic"))
            {
                sourceType = MediaSourceType.AppleMusic;
                appDisplayName = "Apple Music";
            }
            else if (lowerApp.Contains("chrome"))
            {
                sourceType = MediaSourceType.Browser;
                appDisplayName = "Google Chrome";
            }
            else if (lowerApp.Contains("msedge") || lowerApp.Contains("edge"))
            {
                sourceType = MediaSourceType.Browser;
                appDisplayName = "Microsoft Edge";
            }
            else if (lowerApp.Contains("firefox"))
            {
                sourceType = MediaSourceType.Browser;
                appDisplayName = "Mozilla Firefox";
            }
            else if (lowerApp.Contains("brave"))
            {
                sourceType = MediaSourceType.Browser;
                appDisplayName = "Brave";
            }
            else if (lowerApp.Contains("vlc"))
            {
                sourceType = MediaSourceType.Vlc;
                appDisplayName = "VLC Media Player";
            }
            else if (lowerApp.Contains("tidal"))
            {
                sourceType = MediaSourceType.Spotify;
                appDisplayName = "TIDAL";
            }
            else if (lowerApp.Contains("zunemusic") || lowerApp.Contains("windows.media.player") || lowerApp.Contains("mediaplayer"))
            {
                sourceType = MediaSourceType.MediaPlayer;
                appDisplayName = "Windows Media Player";
            }
            else if (!string.IsNullOrWhiteSpace(sourceApp))
            {
                try
                {
                    appDisplayName = Path.GetFileNameWithoutExtension(sourceApp);
                }
                catch
                {
                    appDisplayName = sourceApp;
                }
            }

            string title = rawTitle.Trim();
            string artist = rawArtist.Trim();

            // Detect YouTube in browsers
            bool isBrowser = sourceType == MediaSourceType.Browser;
            bool isYouTube = isBrowser && (artist.Equals("YouTube", StringComparison.OrdinalIgnoreCase) ||
                                          title.EndsWith("- YouTube", StringComparison.OrdinalIgnoreCase) ||
                                          title.EndsWith(" - YouTube", StringComparison.OrdinalIgnoreCase) ||
                                          title.EndsWith(" | YouTube", StringComparison.OrdinalIgnoreCase));

            if (isYouTube)
            {
                sourceType = MediaSourceType.YouTube;
                appDisplayName = "YouTube";

                // Clean trailing " - YouTube" or " | YouTube"
                if (title.EndsWith(" - YouTube", StringComparison.OrdinalIgnoreCase))
                    title = title[..^10].Trim();
                else if (title.EndsWith("- YouTube", StringComparison.OrdinalIgnoreCase))
                    title = title[..^9].Trim();
                else if (title.EndsWith(" | YouTube", StringComparison.OrdinalIgnoreCase))
                    title = title[..^10].Trim();

                // If artist is "YouTube" or empty, try extracting "Artist - Title" from video title
                if ((string.IsNullOrWhiteSpace(artist) || artist.Equals("YouTube", StringComparison.OrdinalIgnoreCase)) && title.Contains(" - "))
                {
                    var parts = title.Split(new[] { " - " }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2)
                    {
                        artist = parts[0].Trim();
                        title = parts[1].Trim();
                    }
                }
            }

            // Clean noise like "(Official Music Video)", "[Official Video]", etc.
            title = Regex.Replace(title, @"\s*[\(\[](Official\s*(Music)?\s*Video|Lyric\s*Video|Official\s*Audio|Audio|Video)[\)\]]", "", RegexOptions.IgnoreCase).Trim();

            return (sourceType, appDisplayName, title, artist);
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
                            CurrentTrack.Duration = timeline.EndTime;
                            PositionChanged?.Invoke(this, pos);
                        }
                    }

                    UpdateShuffleStateFromPlaybackInfo(playbackInfo);
                    PlaybackStateChanged?.Invoke(this, IsPlaying);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Playback Error: {ex.Message}");
            }
        }

        private void UpdateShuffleStateFromPlaybackInfo(GlobalSystemMediaTransportControlsSessionPlaybackInfo? playbackInfo)
        {
            if (playbackInfo?.IsShuffleActive == true)
            {
                if (_currentShuffleMode == ShuffleMode.Off)
                {
                    _currentShuffleMode = ShuffleMode.Random;
                    ShuffleModeChanged?.Invoke(this, _currentShuffleMode);
                }
            }
            else if (playbackInfo?.IsShuffleActive == false)
            {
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Timeline Error: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Thumbnail Load Error: {ex.Message}");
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
                    System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Toggle Error: {ex.Message}");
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
                    System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] SkipNext Error: {ex.Message}");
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
                    System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] SkipPrev Error: {ex.Message}");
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
                    System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] Seek Error: {ex.Message}");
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
                    System.Diagnostics.Debug.WriteLine($"[UniversalMediaService] SetShuffle Error: {ex.Message}");
                }
            }
        }

        public async Task OpenActiveMediaAppAsync()
        {
            await Task.Run(() =>
            {
                try
                {
                    if (_activeSession != null && !string.IsNullOrWhiteSpace(_activeSession.SourceAppUserModelId))
                    {
                        string sourceApp = _activeSession.SourceAppUserModelId;
                        string lower = sourceApp.ToLowerInvariant();

                        if (lower.Contains("spotify"))
                        {
                            Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
                            return;
                        }
                        if (lower.Contains("applemusic") || lower.Contains("apple music"))
                        {
                            Process.Start(new ProcessStartInfo("applemusic:") { UseShellExecute = true });
                            return;
                        }

                        string procName = "";
                        if (lower.Contains("chrome")) procName = "chrome";
                        else if (lower.Contains("msedge") || lower.Contains("edge")) procName = "msedge";
                        else if (lower.Contains("firefox")) procName = "firefox";
                        else if (lower.Contains("brave")) procName = "brave";
                        else if (lower.Contains("vlc")) procName = "vlc";
                        else
                        {
                            try { procName = Path.GetFileNameWithoutExtension(sourceApp); } catch { }
                        }

                        if (!string.IsNullOrWhiteSpace(procName))
                        {
                            var processes = Process.GetProcessesByName(procName);
                            foreach (var p in processes)
                            {
                                if (p.MainWindowHandle != IntPtr.Zero)
                                {
                                    ShowWindow(p.MainWindowHandle, SW_RESTORE);
                                    SetForegroundWindow(p.MainWindowHandle);
                                    return;
                                }
                            }
                        }
                    }

                    // Fallback to spotify: protocol or default media
                    Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[UniversalMediaService] Open app error: {ex.Message}");
                }
            });
        }
    }
}
