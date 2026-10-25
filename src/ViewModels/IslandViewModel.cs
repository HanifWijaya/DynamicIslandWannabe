using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;

namespace DynamicIsland.ViewModels
{
    public class IslandViewModel : ViewModelBase
    {
        private readonly ISpotifyMediaService _mediaService;
        private readonly ILyricsService _lyricsService;
        private readonly ISettingsService _settingsService;

        private MediaTrackInfo? _currentTrack;
        private bool _isPlaying;
        private IslandState _currentState = IslandState.Idle;
        private bool _hasActiveTrack;
        private bool _isSeeking;
        private double _seekProgress;
        private ShuffleMode _currentShuffleMode = ShuffleMode.Off;
        private bool _isLyricsModeActive;
        private SongLyrics? _currentLyrics;
        private int _activeLyricIndex = -1;
        private string _lyricsStatusText = "No lyrics available";
        private CancellationTokenSource? _lyricsCts;
        private readonly DispatcherTimer _clockTimer;
        private string _idleTimeText = DateTime.Now.ToString("HH:mm");
        private string _idleDateTooltip = DateTime.Now.ToString("dddd, dd MMMM yyyy");
        private string _idleShortDateText = DateTime.Now.ToString("dd MMM").ToUpperInvariant();

        public string IdleTimeText
        {
            get => _idleTimeText;
            private set => SetProperty(ref _idleTimeText, value);
        }

        public string IdleDateTooltip
        {
            get => _idleDateTooltip;
            private set => SetProperty(ref _idleDateTooltip, value);
        }

        public string IdleShortDateText
        {
            get => _idleShortDateText;
            private set => SetProperty(ref _idleShortDateText, value);
        }

        public MediaTrackInfo? CurrentTrack
        {
            get => _currentTrack;
            internal set
            {
                if (SetProperty(ref _currentTrack, value))
                {
                    HasActiveTrack = _currentTrack != null && !_currentTrack.IsEmpty;
                    OnPropertyChanged(nameof(FormattedPosition));
                    OnPropertyChanged(nameof(FormattedDuration));
                    if (!_isSeeking)
                    {
                        OnPropertyChanged(nameof(ProgressPercentage));
                    }
                }
            }
        }

        public bool IsPlaying
        {
            get => _isPlaying;
            private set => SetProperty(ref _isPlaying, value);
        }

        public IslandState CurrentState
        {
            get => _currentState;
            set
            {
                if (SetProperty(ref _currentState, value))
                {
                    OnPropertyChanged(nameof(IsIdle));
                    OnPropertyChanged(nameof(IsCompact));
                    OnPropertyChanged(nameof(IsExpanded));
                    OnPropertyChanged(nameof(IsLyricsExpanded));
                    UpdateClockTimerState();
                }
            }
        }

        public bool HasActiveTrack
        {
            get => _hasActiveTrack;
            private set
            {
                if (SetProperty(ref _hasActiveTrack, value))
                {
                    if (!_hasActiveTrack && CurrentState != IslandState.Idle)
                    {
                        CurrentState = IslandState.Idle;
                    }
                    else if (_hasActiveTrack && CurrentState == IslandState.Idle)
                    {
                        CurrentState = IslandState.Compact;
                    }
                }
            }
        }

        public bool IsIdle => CurrentState == IslandState.Idle;
        public bool IsCompact => CurrentState == IslandState.Compact;
        public bool IsExpanded => CurrentState == IslandState.Expanded;
        public bool IsLyricsExpanded => IsExpanded && IsLyricsModeActive;

        public bool IsLyricsModeActive
        {
            get => _isLyricsModeActive;
            set
            {
                if (SetProperty(ref _isLyricsModeActive, value))
                {
                    OnPropertyChanged(nameof(IsLyricsExpanded));
                    OnPropertyChanged(nameof(LyricsIconBrush));
                    if (_isLyricsModeActive)
                    {
                        LoadLyricsForCurrentTrack();
                    }
                }
            }
        }

        public SongLyrics? CurrentLyrics
        {
            get => _currentLyrics;
            internal set => SetProperty(ref _currentLyrics, value);
        }

        public int ActiveLyricIndex
        {
            get => _activeLyricIndex;
            set => SetProperty(ref _activeLyricIndex, value);
        }

        public string LyricsStatusText
        {
            get => _lyricsStatusText;
            set => SetProperty(ref _lyricsStatusText, value);
        }

        public string FormattedPosition
        {
            get
            {
                if (_isSeeking && CurrentTrack != null && CurrentTrack.Duration.TotalSeconds > 0)
                {
                    double scrubbedSeconds = CurrentTrack.Duration.TotalSeconds * (_seekProgress / 100.0);
                    return FormatTime(TimeSpan.FromSeconds(scrubbedSeconds));
                }
                return FormatTime(CurrentTrack?.Position ?? TimeSpan.Zero);
            }
        }

        public string FormattedDuration => FormatTime(CurrentTrack?.Duration ?? TimeSpan.Zero);

        public double ProgressPercentage
        {
            get
            {
                if (_isSeeking) return _seekProgress;

                if (CurrentTrack == null || CurrentTrack.Duration.TotalSeconds <= 0)
                    return 0;

                double pct = (CurrentTrack.Position.TotalSeconds / CurrentTrack.Duration.TotalSeconds) * 100.0;
                return Math.Clamp(pct, 0, 100);
            }
            set
            {
                _seekProgress = value;
                OnPropertyChanged();
                if (_isSeeking)
                {
                    OnPropertyChanged(nameof(FormattedPosition));
                }
            }
        }

        public bool IsSeeking
        {
            get => _isSeeking;
            set
            {
                if (value && !_isSeeking)
                {
                    _seekProgress = ProgressPercentage;
                }
                if (SetProperty(ref _isSeeking, value))
                {
                    if (!_isSeeking)
                    {
                        OnPropertyChanged(nameof(ProgressPercentage));
                        OnPropertyChanged(nameof(FormattedPosition));
                    }
                }
            }
        }

        public ShuffleMode CurrentShuffleMode
        {
            get => _currentShuffleMode;
            set
            {
                if (SetProperty(ref _currentShuffleMode, value))
                {
                    OnPropertyChanged(nameof(IsShuffleActive));
                    OnPropertyChanged(nameof(IsSmartShuffle));
                    OnPropertyChanged(nameof(ShuffleTooltip));
                    OnPropertyChanged(nameof(ShuffleIconBrush));
                }
            }
        }

        public bool IsShuffleActive => CurrentShuffleMode != ShuffleMode.Off;
        public bool IsSmartShuffle => CurrentShuffleMode == ShuffleMode.Smart;
        public string ShuffleTooltip => CurrentShuffleMode switch
        {
            ShuffleMode.Random => "Shuffle: Random",
            ShuffleMode.Smart => "Shuffle: Smart Shuffle ✨",
            _ => "Shuffle: Off"
        };

        public Brush ShuffleIconBrush
        {
            get
            {
                var app = Application.Current;
                if (app == null) return Brushes.White;

                return CurrentShuffleMode switch
                {
                    ShuffleMode.Random => (Brush)app.Resources["IslandAccentBrush"],
                    ShuffleMode.Smart => (Brush)app.Resources["IslandAccentBrush"],
                    _ => (Brush)app.Resources["IslandMutedTextBrush"]
                };
            }
        }

        public Brush LyricsIconBrush
        {
            get
            {
                var app = Application.Current;
                if (app == null) return Brushes.White;

                return IsLyricsModeActive
                    ? (Brush)app.Resources["IslandAccentBrush"]
                    : (Brush)app.Resources["IslandMutedTextBrush"];
            }
        }

        public ICommand TogglePlayPauseCommand { get; }
        public ICommand NextCommand { get; }
        public ICommand PreviousCommand { get; }
        public ICommand ToggleShuffleCommand { get; }
        public ICommand ToggleLyricsCommand { get; }
        public ICommand ExpandCommand { get; }
        public ICommand CollapseCommand { get; }
        public ICommand CloseAppCommand { get; }

        public IslandViewModel(ISpotifyMediaService mediaService, ILyricsService? lyricsService = null, ISettingsService? settingsService = null)
        {
            _mediaService = mediaService;
            _lyricsService = lyricsService ?? new LyricsService();
            _settingsService = settingsService ?? new SettingsService();
            _settingsService.SettingsChanged += (_, _) => RunOnUIThread(UpdateIdleClock);
            ThemeService.ThemeChanged += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(ShuffleIconBrush));
                OnPropertyChanged(nameof(LyricsIconBrush));
            });

            TogglePlayPauseCommand = new RelayCommand(async () => await _mediaService.TogglePlayPauseAsync());
            NextCommand = new RelayCommand(async () => await _mediaService.NextAsync());
            PreviousCommand = new RelayCommand(async () => await _mediaService.PreviousAsync());
            ToggleShuffleCommand = new RelayCommand(async () => await _mediaService.CycleShuffleModeAsync());
            ToggleLyricsCommand = new RelayCommand(() =>
            {
                IsLyricsModeActive = !IsLyricsModeActive;
            });

            ExpandCommand = new RelayCommand(() =>
            {
                if (HasActiveTrack)
                {
                    CurrentState = IslandState.Expanded;
                }
            });

            CollapseCommand = new RelayCommand(() =>
            {
                CurrentState = HasActiveTrack ? IslandState.Compact : IslandState.Idle;
            });

            CloseAppCommand = new RelayCommand(() =>
            {
                Application.Current.Shutdown();
            });

            _mediaService.TrackChanged += OnTrackChanged;
            _mediaService.PlaybackStateChanged += OnPlaybackStateChanged;
            _mediaService.PositionChanged += OnPositionChanged;
            _mediaService.ShuffleModeChanged += OnShuffleModeChanged;

            _clockTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _clockTimer.Tick += (_, _) => UpdateIdleClock();
            UpdateIdleClock();
            UpdateClockTimerState();
        }

        private void UpdateIdleClock()
        {
            var now = DateTime.Now;
            bool is24Hour = _settingsService?.Settings?.Use24HourClock ?? true;
            string timeStr = is24Hour ? now.ToString("HH:mm") : now.ToString("h:mm tt");
            if (_idleTimeText != timeStr)
            {
                IdleTimeText = timeStr;
            }

            string dateStr = now.ToString("dddd, dd MMMM yyyy");
            if (_idleDateTooltip != dateStr)
            {
                IdleDateTooltip = dateStr;
            }

            string shortDate = now.ToString("dd MMM").ToUpperInvariant();
            if (_idleShortDateText != shortDate)
            {
                IdleShortDateText = shortDate;
            }
        }

        private void UpdateClockTimerState()
        {
            if (_currentState == IslandState.Idle)
            {
                UpdateIdleClock();
                if (!_clockTimer.IsEnabled)
                {
                    _clockTimer.Start();
                }
            }
            else
            {
                if (_clockTimer.IsEnabled)
                {
                    _clockTimer.Stop();
                }
            }
        }

        public async Task InitializeAsync()
        {
            await _mediaService.InitializeAsync();
            CurrentShuffleMode = _mediaService.CurrentShuffleMode;
        }

        public async Task SeekToPercentageAsync(double percentage)
        {
            if (CurrentTrack != null && CurrentTrack.Duration.TotalSeconds > 0)
            {
                double targetSeconds = CurrentTrack.Duration.TotalSeconds * (percentage / 100.0);
                var targetTime = TimeSpan.FromSeconds(targetSeconds);
                CurrentTrack.Position = targetTime;
                _seekProgress = percentage;
                OnPropertyChanged(nameof(FormattedPosition));
                await _mediaService.SeekAsync(targetTime);
            }
        }

        public async Task SeekToTimestampAsync(TimeSpan timestamp)
        {
            if (CurrentTrack != null)
            {
                await _mediaService.SeekAsync(timestamp);
            }
        }

        private string? _lastTrackTitle;
        private void OnTrackChanged(object? sender, MediaTrackInfo track)
        {
            RunOnUIThread(() =>
            {
                bool isNewSong = !string.Equals(_lastTrackTitle, track.Title, StringComparison.OrdinalIgnoreCase);
                _lastTrackTitle = track.Title;

                if (isNewSong)
                {
                    if (_currentLyrics != null && _activeLyricIndex >= 0 && _activeLyricIndex < _currentLyrics.Lines.Count)
                    {
                        _currentLyrics.Lines[_activeLyricIndex].IsActive = false;
                    }
                    _activeLyricIndex = -1;
                    CurrentLyrics = null;
                    OnPropertyChanged(nameof(ActiveLyricIndex));
                }

                CurrentTrack = track;
                IsPlaying = track.IsPlaying;
                OnPropertyChanged(nameof(FormattedPosition));
                OnPropertyChanged(nameof(FormattedDuration));
                if (!_isSeeking)
                {
                    OnPropertyChanged(nameof(ProgressPercentage));
                }
                if (_isLyricsModeActive || isNewSong)
                {
                    LoadLyricsForCurrentTrack();
                }
            });
        }

        private void OnPositionChanged(object? sender, TimeSpan position)
        {
            RunOnUIThread(() =>
            {
                if (CurrentTrack != null)
                {
                    CurrentTrack.Position = position;
                }
                OnPropertyChanged(nameof(FormattedPosition));
                if (!_isSeeking)
                {
                    OnPropertyChanged(nameof(ProgressPercentage));
                }
                UpdateActiveLyric(position);
            });
        }

        private void UpdateActiveLyric(TimeSpan position)
        {
            if (_currentLyrics == null || _currentLyrics.Lines.Count == 0) return;

            var lines = _currentLyrics.Lines;
            int matchedIndex = -1;

            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].Timestamp <= position)
                {
                    matchedIndex = i;
                }
                else
                {
                    break;
                }
            }

            if (matchedIndex != _activeLyricIndex)
            {
                if (_activeLyricIndex >= 0 && _activeLyricIndex < lines.Count)
                {
                    lines[_activeLyricIndex].IsActive = false;
                }

                _activeLyricIndex = matchedIndex;
                OnPropertyChanged(nameof(ActiveLyricIndex));

                if (_activeLyricIndex >= 0 && _activeLyricIndex < lines.Count)
                {
                    lines[_activeLyricIndex].IsActive = true;
                }
            }
        }

        private void LoadLyricsForCurrentTrack()
        {
            _lyricsCts?.Cancel();
            _lyricsCts = new CancellationTokenSource();
            var token = _lyricsCts.Token;

            if (_currentLyrics != null && _activeLyricIndex >= 0 && _activeLyricIndex < _currentLyrics.Lines.Count)
            {
                _currentLyrics.Lines[_activeLyricIndex].IsActive = false;
            }

            _activeLyricIndex = -1;
            CurrentLyrics = null;
            OnPropertyChanged(nameof(ActiveLyricIndex));

            if (CurrentTrack == null || CurrentTrack.IsEmpty)
            {
                LyricsStatusText = "No media playing";
                return;
            }

            LyricsStatusText = "Loading lyrics...";

            string title = CurrentTrack.Title;
            string artist = CurrentTrack.Artist;
            TimeSpan duration = CurrentTrack.Duration;

            Task.Run(async () =>
            {
                var lyrics = await _lyricsService.GetLyricsAsync(title, artist, duration, token);
                if (token.IsCancellationRequested) return;

                RunOnUIThread(() =>
                {
                    if (lyrics != null && lyrics.HasLyrics)
                    {
                        CurrentLyrics = lyrics;
                        LyricsStatusText = string.Empty;
                        UpdateActiveLyric(CurrentTrack?.Position ?? TimeSpan.Zero);
                    }
                    else if (lyrics != null && lyrics.IsInstrumental)
                    {
                        CurrentLyrics = lyrics;
                        LyricsStatusText = "Instrumental Track 🎵";
                    }
                    else
                    {
                        CurrentLyrics = null;
                        LyricsStatusText = "No lyrics found";
                    }
                    MemoryHelper.TrimMemoryAsync(300);
                });
            }, token);
        }

        private void OnPlaybackStateChanged(object? sender, bool isPlaying)
        {
            RunOnUIThread(() =>
            {
                IsPlaying = isPlaying;
            });
        }

        private void OnShuffleModeChanged(object? sender, ShuffleMode mode)
        {
            RunOnUIThread(() =>
            {
                CurrentShuffleMode = mode;
            });
        }

        private static void RunOnUIThread(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.InvokeAsync(action);
            }
            else
            {
                action();
            }
        }

        private static string FormatTime(TimeSpan time)
        {
            return time.Hours > 0
                ? time.ToString(@"h\:mm\:ss")
                : time.ToString(@"m\:ss");
        }
    }
}
