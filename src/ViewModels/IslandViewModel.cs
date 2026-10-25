using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using DynamicIsland.Models;
using DynamicIsland.Services;

namespace DynamicIsland.ViewModels
{
    public class IslandViewModel : ViewModelBase
    {
        private readonly ISpotifyMediaService _mediaService;

        private MediaTrackInfo? _currentTrack;
        private bool _isPlaying;
        private IslandState _currentState = IslandState.Idle;
        private bool _hasActiveTrack;
        private bool _isSeeking;
        private double _seekProgress;

        public MediaTrackInfo? CurrentTrack
        {
            get => _currentTrack;
            private set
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

        public ICommand TogglePlayPauseCommand { get; }
        public ICommand NextCommand { get; }
        public ICommand PreviousCommand { get; }
        public ICommand ExpandCommand { get; }
        public ICommand CollapseCommand { get; }
        public ICommand CloseAppCommand { get; }

        public IslandViewModel(ISpotifyMediaService mediaService)
        {
            _mediaService = mediaService;

            TogglePlayPauseCommand = new RelayCommand(async () => await _mediaService.TogglePlayPauseAsync());
            NextCommand = new RelayCommand(async () => await _mediaService.NextAsync());
            PreviousCommand = new RelayCommand(async () => await _mediaService.PreviousAsync());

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
        }

        public async Task InitializeAsync()
        {
            await _mediaService.InitializeAsync();
        }

        public async Task SeekToPercentageAsync(double percentage)
        {
            if (CurrentTrack != null && CurrentTrack.Duration.TotalSeconds > 0)
            {
                double targetSeconds = CurrentTrack.Duration.TotalSeconds * (percentage / 100.0);
                var targetTime = TimeSpan.FromSeconds(targetSeconds);
                await _mediaService.SeekAsync(targetTime);
            }
        }

        private void OnTrackChanged(object? sender, MediaTrackInfo track)
        {
            RunOnUIThread(() =>
            {
                CurrentTrack = track;
                IsPlaying = track.IsPlaying;
                OnPropertyChanged(nameof(FormattedPosition));
                OnPropertyChanged(nameof(FormattedDuration));
                if (!_isSeeking)
                {
                    OnPropertyChanged(nameof(ProgressPercentage));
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
            });
        }

        private void OnPlaybackStateChanged(object? sender, bool isPlaying)
        {
            RunOnUIThread(() =>
            {
                IsPlaying = isPlaying;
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
