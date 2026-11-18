using System;
using System.Collections.ObjectModel;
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
    public enum ActiveViewMode
    {
        Auto = 0,
        NowPlaying = 1,
        Pomodoro = 2,
        LauncherTray = 3,
        Idle = 4,
        FileTray = 5,
        Schedule = 6
    }

    public enum ScheduleFilterType
    {
        All = 0,
        Events = 1,
        Tasks = 2,
        Cloud = 3
    }

    public class IslandViewModel : ViewModelBase, IDisposable
    {
        private readonly ISpotifyMediaService _mediaService;
        private readonly ILyricsService _lyricsService;
        private readonly ISettingsService? _settingsService;
        private readonly IFocusTimerService _timerService;
        private readonly ISystemMonitorService _systemMonitorService;
        private readonly IWeatherService _weatherService;
        private readonly IWindowsNotificationService _notificationService;
        private readonly IFileTrayService _fileTrayService;
        private readonly IClipboardWatcherService _clipboardWatcherService;
        private readonly IScheduleService _scheduleService;
        private readonly AudioEndpointService _audioService;
        private readonly IGoogleCalendarAuthService _googleAuthService;
        private readonly IGoogleCalendarApiService _googleApiService;
        private readonly IDownloadMonitorService _downloadMonitorService;

        private DownloadItem? _activeDownload;
        private bool _isDownloadCompleted;
        private DispatcherTimer? _downloadDismissTimer;

        private ScheduleFilterType _activeScheduleFilter = ScheduleFilterType.All;
        private readonly ObservableCollection<ScheduleItem> _filteredTodayScheduleItems = new();

        private DateTime _selectedCalendarDate = DateTime.Today;
        private DateTime _displayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        private readonly ObservableCollection<CalendarDayModel> _calendarDays = new();
        private readonly ObservableCollection<ScheduleItem> _selectedDateItems = new();

        private string _newEventTitle = string.Empty;
        private string _newEventTimeString = string.Empty;
        private string _newEventCategory = "General";

        private int _volumePercent = 50;
        private bool _isMuted;
        private bool _isDraggingVolume;

        private WindowsNotification? _activeNotification;

        private MediaTrackInfo? _currentTrack;
        private bool _isPlaying;
        private IslandState _currentState = IslandState.Idle;
        private bool _hasActiveTrack;
        private bool _isSeeking;
        private double _seekProgress;
        private ShuffleMode _currentShuffleMode = ShuffleMode.Off;
        private bool _isLyricsModeActive;
        private bool _isSplitLyricsExpanded;
        private SongLyrics? _currentLyrics;
        private int _activeLyricIndex = -1;
        private string _lyricsStatusText = "No lyrics available";
        private CancellationTokenSource? _lyricsCts;
        private readonly DispatcherTimer _clockTimer;
        private string _idleTimeText = DateTime.Now.ToString("HH:mm");
        private string _idleDateTooltip = DateTime.Now.ToString("dddd, dd MMMM yyyy");
        private string _idleShortDateText = DateTime.Now.ToString("dd MMM").ToUpperInvariant();
        private bool _lastDualActive;
        private bool _lastPomodoroViewActive;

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
            private set
            {
                if (SetProperty(ref _isPlaying, value))
                {
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                }
            }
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
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                    if (value == IslandState.Expanded)
                    {
                        RefreshVolumeForCurrentTrack();
                    }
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
                        // Fix for: "sama pas standby mode kadang suka megar sendiri pas ngeplay spotify atau media lain padahal gak lagi di now playing"
                        // Strictly preserve Standby/Idle state if user has chosen ActiveViewMode.Idle
                        if (CurrentViewMode != ActiveViewMode.Idle)
                        {
                            CurrentState = IslandState.Compact;
                        }
                    }
                    OnPropertyChanged(nameof(IsDualActive));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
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
                    OnPropertyChanged(nameof(IsSplitLyricsExpanded));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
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
            internal set
            {
                if (SetProperty(ref _currentLyrics, value))
                {
                    OnPropertyChanged(nameof(HasSyncedLyrics));
                    OnPropertyChanged(nameof(CurrentLyricLineText));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                }
            }
        }

        public bool IsSplitLyricsExpanded
        {
            get => _isSplitLyricsExpanded || (CurrentState == IslandState.Expanded && IsLyricsModeActive);
            set
            {
                if (SetProperty(ref _isSplitLyricsExpanded, value))
                {
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                }
            }
        }

        public bool IsSplitLyricsEnabled => _settingsService?.Settings?.IsSplitLyricsEnabled ?? true;

        public bool IsInternalLyricsVisible => !IsSplitLyricsEnabled && IsLyricsModeActive && (CurrentState == IslandState.Expanded || _currentViewMode == ActiveViewMode.NowPlaying);

        public bool HasSyncedLyrics => CurrentLyrics?.HasLyrics == true && CurrentLyrics.Lines.Count > 0;

        public string CurrentLyricLineText
        {
            get
            {
                if (CurrentLyrics != null && _activeLyricIndex >= 0 && _activeLyricIndex < CurrentLyrics.Lines.Count)
                {
                    var text = CurrentLyrics.Lines[_activeLyricIndex].Text;
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
                return HasSyncedLyrics ? (CurrentTrack?.Title ?? "Lyrics") : string.Empty;
            }
        }

        public bool IsSplitLyricsActive =>
            IsSplitLyricsEnabled &&
            HasActiveTrack &&
            HasSyncedLyrics &&
            (
                (CurrentState == IslandState.Compact && (IsPlaying || IsSplitLyricsExpanded)) ||
                (CurrentState == IslandState.Expanded && (IsLyricsModeActive || IsSplitLyricsExpanded)) ||
                IsSplitLyricsExpanded
            );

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
                    return FormatMediaTime(TimeSpan.FromSeconds(scrubbedSeconds));
                }
                return FormatMediaTime(CurrentTrack?.Position ?? TimeSpan.Zero);
            }
        }

        public string FormattedDuration => FormatMediaTime(CurrentTrack?.Duration ?? TimeSpan.Zero);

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
        public ICommand ToggleSplitLyricsExpandCommand { get; }
        public ICommand CloseSplitLyricsExpandCommand { get; }
        public ICommand ExpandCommand { get; }
        public ICommand CollapseCommand { get; }
        public ICommand CloseAppCommand { get; }
        public ICommand OpenActiveMediaAppCommand { get; }

        public ICommand StartFocusTimerCommand { get; }
        public ICommand StartStopwatchCommand { get; }
        public ICommand ToggleTimerCommand { get; }
        public ICommand AddTimerMinuteCommand { get; }
        public ICommand AddTimerMinutesCommand { get; }
        public ICommand AddTimerSecondsCommand { get; }
        public ICommand SetCustomDurationCommand { get; }
        public ICommand ToggleCustomTimeEditorCommand { get; }
        public ICommand StepCustomMinutesCommand { get; }
        public ICommand StepCustomSecondsCommand { get; }
        public ICommand ApplyCustomDurationCommand { get; }
        public ICommand ResetTimerCommand { get; }
        public ICommand DismissTimerCommand { get; }
        public ICommand DismissNotificationCommand { get; }
        public ICommand TestNotificationCommand { get; }

        public ICommand OpenDownloadedFileCommand { get; }
        public ICommand DismissDownloadCommand { get; }

        public ICommand SwitchToNowPlayingCommand { get; }
        public ICommand SwitchToPomodoroCommand { get; }
        public ICommand SwitchToLauncherTrayCommand { get; }
        public ICommand ToggleLauncherTrayCommand { get; }
        public ICommand SwitchToIdleCommand { get; }
        public ICommand SwitchToFileTrayCommand { get; }
        public ICommand CloseFileTrayCommand { get; }
        public ICommand ClearFileTrayCommand { get; }
        public ICommand PasteToFileTrayCommand { get; }
        public ICommand RemoveFileTrayItemCommand { get; }
        public ICommand OpenFileTrayItemCommand { get; }
        public ICommand ExploreFileTrayItemCommand { get; }
        public ICommand CopyFileTrayItemToClipboardCommand { get; }
        public ICommand CompressFileTrayItemToZipCommand { get; }
        public ICommand SwitchToScheduleCommand { get; }
        public ICommand CloseScheduleCommand { get; }
        public ICommand AddScheduleItemCommand { get; }
        public ICommand RemoveScheduleItemCommand { get; }
        public ICommand ToggleScheduleCompleteCommand { get; }
        public ICommand ClearCompletedScheduleCommand { get; }
        public ICommand SyncICalCommand { get; }
        public ICommand SetScheduleFilterCommand { get; }
        public ICommand OpenMeetingLinkCommand { get; }
        public ICommand StartFocusForScheduleCommand { get; }
        public ICommand SnoozeScheduleItemCommand { get; }
        public ICommand OpenNotificationActionCommand { get; }
        public ICommand SelectCalendarDayCommand { get; }
        public ICommand PrevMonthCommand { get; }
        public ICommand NextMonthCommand { get; }
        public ICommand TodayCalendarCommand { get; }
        public ICommand AdjustNewEventTimeCommand { get; }
        public ICommand ToggleMuteCommand { get; }
        public ICommand ToggleLockExpandCommand { get; }

        public bool IsExpandLocked => _settingsService?.Settings?.IsExpandLocked ?? false;
        public string LockExpandTooltip => IsExpandLocked 
            ? "Mode Expand Terkunci (Klik untuk Buka Kunci)" 
            : "Kunci Mode Expand (Tetap Terbuka Saat Mouse Keluar)";

        public Brush LockExpandIconBrush
        {
            get
            {
                var app = Application.Current;
                if (app == null) return Brushes.White;
                return IsExpandLocked
                    ? (Brush)app.Resources["IslandAccentBrush"]
                    : (Brush)app.Resources["IslandSecondaryTextBrush"];
            }
        }

        public AudioEndpointService AudioService => _audioService;

        private long _lastVolumeDragReleaseTick;

        public int VolumePercent
        {
            get => _volumePercent;
            set
            {
                int clamped = Math.Clamp(value, 0, 100);
                if (SetProperty(ref _volumePercent, clamped))
                {
                    // Immediately dismiss any active notification banner so it doesn't overlap or pile up with volume adjustments
                    if (_activeNotification != null)
                    {
                        DismissNotification();
                    }

                    _audioService.SetVolume(clamped);
                    if (_isMuted && clamped > 0)
                    {
                        _isMuted = false;
                        _audioService.SetMute(false);
                        OnPropertyChanged(nameof(IsMuted));
                    }
                    OnPropertyChanged(nameof(VolumeTooltip));
                    OnPropertyChanged(nameof(VolumeIconGeometry));
                }
            }
        }

        public bool IsMuted
        {
            get => _isMuted;
            private set
            {
                if (SetProperty(ref _isMuted, value))
                {
                    OnPropertyChanged(nameof(VolumeTooltip));
                    OnPropertyChanged(nameof(VolumeIconGeometry));
                }
            }
        }

        public bool IsDraggingVolume
        {
            get => _isDraggingVolume;
            set
            {
                if (_isDraggingVolume && !value)
                {
                    _lastVolumeDragReleaseTick = Environment.TickCount64;
                }
                _isDraggingVolume = value;
                if (_isDraggingVolume && _activeNotification != null)
                {
                    DismissNotification();
                }
            }
        }

        public string VolumeTooltip => IsMuted ? $"Volume: Muted ({VolumePercent}%)" : $"Volume: {VolumePercent}%";

        public Geometry VolumeIconGeometry
        {
            get
            {
                var app = Application.Current;
                if (app == null) return Geometry.Empty;

                string key = (IsMuted || VolumePercent == 0)
                    ? "SpeakerMuteIconGeometry"
                    : VolumePercent <= 33
                        ? "SpeakerLowIconGeometry"
                        : VolumePercent <= 66
                            ? "SpeakerMediumIconGeometry"
                            : "SpeakerHighIconGeometry";

                return app.Resources.Contains(key) ? (Geometry)app.Resources[key] : Geometry.Empty;
            }
        }

        public void SetVolume(int percent)
        {
            VolumePercent = percent;
        }

        public ISystemMonitorService SystemMonitorService => _systemMonitorService;
        public IWeatherService WeatherService => _weatherService;
        public IWindowsNotificationService NotificationService => _notificationService;

        public WindowsNotification? ActiveNotification
        {
            get => _activeNotification;
            set
            {
                if (SetProperty(ref _activeNotification, value))
                {
                    OnPropertyChanged(nameof(IsNotificationActive));
                }
            }
        }

        public bool IsNotificationActive => ActiveNotification != null && (_settingsService?.Settings?.IsNotificationBannerEnabled ?? true);

        public void DismissNotification()
        {
            ActiveNotification = null;
        }

        public IdleWidgetType CurrentIdleWidget => _settingsService?.Settings?.IdleWidget ?? IdleWidgetType.DigitalClock;
        public bool IsIdleWidgetClock => CurrentIdleWidget == IdleWidgetType.DigitalClock;
        public bool IsIdleWidgetSystem => CurrentIdleWidget == IdleWidgetType.SystemPerformance;
        public bool IsIdleWidgetWeather => CurrentIdleWidget == IdleWidgetType.Weather;
        public bool IsIdleWidgetCalendar => CurrentIdleWidget == IdleWidgetType.CalendarDate;
        public bool IsIdleWidgetDownload => CurrentIdleWidget == IdleWidgetType.DownloadTracker;

        public string IdleCpuRamText => _systemMonitorService.SummaryText;
        public string IdleWeatherText => _weatherService.WeatherSummary;
        public string IdleWeatherLocation => _weatherService.LocationName;
        public string IdleCalendarDateText => _scheduleService.CurrentOngoingItem != null
            ? $"🔴 {_scheduleService.CurrentOngoingItem.Title}"
            : DateTime.Now.ToString("ddd, dd MMM");

        public string IdleDownloadSummaryText => _activeDownload != null
            ? $"{_activeDownload.SpeedText} ({_activeDownload.ProgressPercentage:F0}%)"
            : "0 KB/s";

        public string IdleDownloadTooltip => _activeDownload != null
            ? $"{_activeDownload.SourceApp} - {_activeDownload.FileName} • {_activeDownload.FormattedSizeProgress} ({_activeDownload.SpeedText})"
            : "Monitor Unduhan & Jaringan: Tidak ada proses unduhan aktif";

        public string DualCapsuleWidgetText => CurrentIdleWidget switch
        {
            IdleWidgetType.SystemPerformance => $"⚡ {_systemMonitorService.CpuPercent}%",
            IdleWidgetType.Weather => _weatherService.WeatherSummary,
            IdleWidgetType.CalendarDate => _scheduleService.CurrentOngoingItem != null
                ? $"🔴 {_scheduleService.CurrentOngoingItem.Title}"
                : (_scheduleService.NextUpcomingItem != null 
                    ? $"📅 {FormatScheduleTime(_scheduleService.NextUpcomingItem.StartTime)}" 
                    : DateTime.Now.ToString("dd MMM")),
            IdleWidgetType.DownloadTracker => _activeDownload != null
                ? (_activeDownload.IsIndeterminate
                    ? $"📥 {_activeDownload.SourceApp}: {DownloadItem.FormatBytes(_activeDownload.BytesReceived)} ({_activeDownload.SpeedText})"
                    : $"📥 {_activeDownload.SourceApp}: {_activeDownload.ProgressPercentage:F0}% ({_activeDownload.SpeedText})")
                : "📥 Siap",
            _ => IdleTimeText
        };

        public bool IsDualActive => (_settingsService?.Settings?.IsDualActivityEnabled ?? true) && _timerService.IsActive;
        public bool IsTimerActive => _timerService.IsActive;
        public bool IsTimerRunning => _timerService.IsRunning;
        public bool IsTimerFinished => _timerService.IsFinished;
        public string TimerDisplayTime => IsTimerFinished ? "Time's up!" : _timerService.FormattedTime;
        public string PomodoroCapsuleLabel => IsTimerFinished ? "Time's up!" : "Timer";
        public double TimerProgress => _timerService.Progress;
        public double TimerRemainingFraction => _timerService.RemainingFraction;
        public Geometry TimerRingArcGeometry => GetProgressArcGeometry(_timerService.RemainingFraction, 20.0, 2.5);
        public IFocusTimerService TimerService => _timerService;

        // Milestone 2.4: Live Activities & Download Progress Tracker Properties
        public DownloadItem? ActiveDownload => _activeDownload;
        public ImageSource? DownloadBannerImage => _activeDownload?.BannerImage;
        public bool IsDownloadActive => (_settingsService?.Settings?.IsDownloadTrackerEnabled ?? true) && _activeDownload != null;
        public bool IsDownloadCompleted => _isDownloadCompleted;
        public string DownloadDisplayName => _activeDownload != null 
            ? (!string.IsNullOrWhiteSpace(_activeDownload.FileName) ? _activeDownload.FileName : "Mengunduh...")
            : string.Empty;
        public string DownloadDisplayTitle => _activeDownload != null
            ? (!string.IsNullOrWhiteSpace(_activeDownload.FileName) ? _activeDownload.FileName : "Mengunduh file...")
            : "Download & Jaringan";
        public string DownloadDisplaySubtitle
        {
            get
            {
                if (_activeDownload == null)
                {
                    return "Tidak ada proses unduhan aktif";
                }
                string source = !string.IsNullOrEmpty(_activeDownload.SourceApp) ? _activeDownload.SourceApp : "Browser";
                string speed = !string.IsNullOrEmpty(_activeDownload.SpeedText) ? _activeDownload.SpeedText : "0 KB/s";
                if (_activeDownload.IsIndeterminate)
                {
                    string received = DownloadItem.FormatBytes(_activeDownload.BytesReceived);
                    return $"{source} • {received} • {speed}";
                }
                string sizeProg = _activeDownload.FormattedSizeProgress;
                return $"{source} • {sizeProg} • {speed}";
            }
        }
        public Geometry DownloadProgressArcGeometry
        {
            get
            {
                if (_activeDownload == null)
                {
                    return GetProgressArcGeometry(0.0, 26.0, 2.0);
                }
                if (_activeDownload.IsIndeterminate)
                {
                    double phase = ((DateTime.Now.Millisecond / 1000.0) + DateTime.Now.Second) % 2.0 / 2.0;
                    return GetIndeterminateArcGeometry(phase, 0.28, 26.0, 2.0);
                }
                double frac = Math.Clamp(_activeDownload.ProgressPercentage / 100.0, 0.0, 1.0);
                return GetProgressArcGeometry(frac, 26.0, 2.0);
            }
        }
        public string DownloadPercentSimpleText
        {
            get
            {
                if (_activeDownload == null)
                {
                    return "0%";
                }
                if (_activeDownload.IsCompleted || _activeDownload.ProgressPercentage >= 99.5)
                {
                    return "✓";
                }
                if (_activeDownload.IsIndeterminate)
                {
                    if (_activeDownload.BytesReceived > 0)
                    {
                        if (_activeDownload.BytesReceived < 1024 * 1024)
                            return $"{_activeDownload.BytesReceived / 1024}K";
                        if (_activeDownload.BytesReceived < 1024L * 1024 * 1024)
                            return $"{_activeDownload.BytesReceived / (1024.0 * 1024.0):F0}M";
                        return $"{_activeDownload.BytesReceived / (1024.0 * 1024.0 * 1024.0):F1}G";
                    }
                    return "•••";
                }
                return $"{_activeDownload.ProgressPercentage:F0}%";
            }
        }

        private static readonly Brush DownloadBrushDefault = CreateFrozenBrush("#0A84FF");
        private static readonly Brush DownloadBrushCompleted = CreateFrozenBrush("#30D158");
        private static readonly Brush DownloadBrushPaused = CreateFrozenBrush("#FF9F0A");
        private static readonly Brush DownloadBrushSteam = CreateFrozenBrush("#66C0F4");
        private static readonly Brush DownloadBrushChromeEdge = CreateFrozenBrush("#4FACFE");
        private static readonly Brush DownloadBrushFirefox = CreateFrozenBrush("#FF7139");

        private static readonly Brush BadgeBgDefault = CreateFrozenBrush("#18181C");
        private static readonly Brush BadgeBgSteam = CreateFrozenBrush("#171D25");
        private static readonly Brush BadgeBgChrome = CreateFrozenBrush("#0F2744");
        private static readonly Brush BadgeBgEdge = CreateFrozenBrush("#0A2B3B");
        private static readonly Brush BadgeBgFirefox = CreateFrozenBrush("#3E1B10");

        private static Brush CreateFrozenBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public Brush DownloadProgressStrokeBrush
        {
            get
            {
                if (_activeDownload == null)
                {
                    return DownloadBrushDefault;
                }
                if (_activeDownload.IsCompleted || _activeDownload.ProgressPercentage >= 99.5)
                {
                    return DownloadBrushCompleted;
                }
                string speed = _activeDownload.SpeedText.ToLowerInvariant();
                if (speed.Contains("dijeda") || speed.Contains("paused"))
                {
                    return DownloadBrushPaused;
                }
                string src = _activeDownload.SourceApp.ToLowerInvariant();
                if (src.Contains("steam"))
                {
                    return DownloadBrushSteam;
                }
                if (src.Contains("chrome") || src.Contains("edge"))
                {
                    return DownloadBrushChromeEdge;
                }
                if (src.Contains("firefox"))
                {
                    return DownloadBrushFirefox;
                }
                return DownloadBrushCompleted;
            }
        }
        public Brush DownloadSourceBadgeBackground
        {
            get
            {
                if (_activeDownload == null)
                {
                    return BadgeBgDefault;
                }
                string src = _activeDownload.SourceApp.ToLowerInvariant();
                if (src.Contains("steam"))
                {
                    return BadgeBgSteam;
                }
                if (src.Contains("chrome"))
                {
                    return BadgeBgChrome;
                }
                if (src.Contains("edge"))
                {
                    return BadgeBgEdge;
                }
                if (src.Contains("firefox"))
                {
                    return BadgeBgFirefox;
                }
                return BadgeBgDefault;
            }
        }
        public Brush DownloadSourceBadgeBrush
        {
            get
            {
                if (_activeDownload == null)
                {
                    return DownloadBrushDefault;
                }
                string src = _activeDownload.SourceApp.ToLowerInvariant();
                if (src.Contains("steam"))
                {
                    return DownloadBrushSteam;
                }
                if (src.Contains("chrome") || src.Contains("edge"))
                {
                    return DownloadBrushChromeEdge;
                }
                if (src.Contains("firefox"))
                {
                    return DownloadBrushFirefox;
                }
                return DownloadBrushCompleted;
            }
        }
        public Geometry? DownloadSourceBadgeGeometry
        {
            get
            {
                if (_activeDownload == null)
                {
                    return Application.Current?.TryFindResource("DownloadIconGeometry") as Geometry;
                }
                string src = _activeDownload.SourceApp.ToLowerInvariant();
                if (src.Contains("steam"))
                {
                    return Application.Current?.TryFindResource("SteamIconGeometry") as Geometry;
                }
                if (src.Contains("chrome") || src.Contains("edge") || src.Contains("browser"))
                {
                    return Application.Current?.TryFindResource("GlobeBrowserIconGeometry") as Geometry;
                }
                return Application.Current?.TryFindResource("DownloadIconGeometry") as Geometry;
            }
        }
        public string DownloadSpeedText => _activeDownload?.SpeedText ?? "0 KB/s";
        public double DownloadProgress
        {
            get => _activeDownload?.ProgressPercentage ?? 0;
            set
            {
                if (_activeDownload != null)
                {
                    _activeDownload.ProgressPercentage = value;
                }
                OnPropertyChanged(nameof(DownloadProgress));
            }
        }
        public bool IsDownloadIndeterminate => _activeDownload?.IsIndeterminate ?? true;
        public string DownloadSourceApp => _activeDownload?.SourceApp ?? "Browser";
        public string DownloadCompletionStatusText => $"✅ Selesai: {DownloadDisplayName}";
        public IDownloadMonitorService DownloadMonitorService => _downloadMonitorService;

        private int _customTimeMinutes = 25;
        public int CustomTimeMinutes
        {
            get => _customTimeMinutes;
            set
            {
                if (_customTimeMinutes != value)
                {
                    _customTimeMinutes = Math.Clamp(value, 0, 99);
                    OnPropertyChanged(nameof(CustomTimeMinutes));
                }
            }
        }

        private int _customTimeSeconds = 0;
        public int CustomTimeSeconds
        {
            get => _customTimeSeconds;
            set
            {
                if (_customTimeSeconds != value)
                {
                    _customTimeSeconds = Math.Clamp(value, 0, 59);
                    OnPropertyChanged(nameof(CustomTimeSeconds));
                }
            }
        }

        private bool _isCustomTimeEditorOpen;
        public bool IsCustomTimeEditorOpen
        {
            get => _isCustomTimeEditorOpen;
            set
            {
                if (_isCustomTimeEditorOpen != value)
                {
                    _isCustomTimeEditorOpen = value;
                    OnPropertyChanged(nameof(IsCustomTimeEditorOpen));
                }
            }
        }

        public static Geometry GetProgressArcGeometry(double fraction, double size = 20.0, double thickness = 2.4)
        {
            if (fraction <= 0.005)
            {
                var emptyGeom = new PathGeometry();
                var a1 = new PathFigure { StartPoint = new Point(0, 0), IsClosed = false };
                a1.Segments.Add(new LineSegment(new Point(0, 0), false));
                var a2 = new PathFigure { StartPoint = new Point(size, size), IsClosed = false };
                a2.Segments.Add(new LineSegment(new Point(size, size), false));
                emptyGeom.Figures.Add(a1);
                emptyGeom.Figures.Add(a2);
                emptyGeom.Freeze();
                return emptyGeom;
            }

            double cx = size / 2.0;
            double cy = size / 2.0;
            double r = (size - thickness) / 2.0;

            if (fraction >= 0.999)
            {
                var full = new EllipseGeometry(new Point(cx, cy), r, r);
                full.Freeze();
                return full;
            }

            double angleDeg = Math.Clamp(fraction * 360.0, 0.5, 359.5);
            double startAngleRad = -Math.PI / 2.0; // 12 o'clock (-90 degrees)
            double endAngleRad = startAngleRad + (angleDeg * Math.PI / 180.0);

            Point startPoint = new Point(cx + r * Math.Cos(startAngleRad), cy + r * Math.Sin(startAngleRad));
            Point endPoint = new Point(cx + r * Math.Cos(endAngleRad), cy + r * Math.Sin(endAngleRad));

            bool isLargeArc = angleDeg > 180.0;

            var figure = new PathFigure
            {
                StartPoint = startPoint,
                IsClosed = false
            };
            figure.Segments.Add(new ArcSegment(endPoint, new Size(r, r), 0, isLargeArc, SweepDirection.Clockwise, true));

            var geometry = new PathGeometry();
            // Invisible anchor points at (0, 0) and (size, size) lock the bounding box so the arc never shifts!
            var anchor1 = new PathFigure { StartPoint = new Point(0, 0), IsClosed = false };
            anchor1.Segments.Add(new LineSegment(new Point(0, 0), false));
            var anchor2 = new PathFigure { StartPoint = new Point(size, size), IsClosed = false };
            anchor2.Segments.Add(new LineSegment(new Point(size, size), false));
            geometry.Figures.Add(anchor1);
            geometry.Figures.Add(anchor2);
            geometry.Figures.Add(figure);

            geometry.Freeze();
            return geometry;
        }

        public static Geometry GetIndeterminateArcGeometry(double startFraction, double sweepFraction, double size = 26.0, double thickness = 2.0)
        {
            double cx = size / 2.0;
            double cy = size / 2.0;
            double r = (size - thickness) / 2.0;

            double startAngleRad = -Math.PI / 2.0 + (startFraction * 2.0 * Math.PI);
            double sweepAngleRad = sweepFraction * 2.0 * Math.PI;
            double endAngleRad = startAngleRad + sweepAngleRad;

            Point startPoint = new Point(cx + r * Math.Cos(startAngleRad), cy + r * Math.Sin(startAngleRad));
            Point endPoint = new Point(cx + r * Math.Cos(endAngleRad), cy + r * Math.Sin(endAngleRad));

            bool isLargeArc = sweepFraction > 0.5;

            var figure = new PathFigure
            {
                StartPoint = startPoint,
                IsClosed = false
            };
            figure.Segments.Add(new ArcSegment(endPoint, new Size(r, r), 0, isLargeArc, SweepDirection.Clockwise, true));

            var geometry = new PathGeometry();
            var anchor1 = new PathFigure { StartPoint = new Point(0, 0), IsClosed = false };
            anchor1.Segments.Add(new LineSegment(new Point(0, 0), false));
            var anchor2 = new PathFigure { StartPoint = new Point(size, size), IsClosed = false };
            anchor2.Segments.Add(new LineSegment(new Point(size, size), false));
            geometry.Figures.Add(anchor1);
            geometry.Figures.Add(anchor2);
            geometry.Figures.Add(figure);

            geometry.Freeze();
            return geometry;
        }

        public int CustomTimerMinutes
        {
            get => _timerService.CustomDurationMinutes;
            set
            {
                _timerService.CustomDurationMinutes = value;
                OnPropertyChanged();
            }
        }

        public bool IsStopwatchMode => _timerService.Mode == TimerMode.Stopwatch;
        public string TimerModeTitle => IsStopwatchMode ? "Stopwatch" : "Focus Timer";

        public string TimerStatusText
        {
            get
            {
                if (_timerService.Mode == TimerMode.Stopwatch)
                {
                    return _timerService.IsRunning ? "Stopwatch" : "Paused";
                }
                if (_timerService.IsFinished) return "Time's Up!";
                if (_timerService.IsRunning) return "Focusing";
                if (_timerService.IsActive)
                {
                    return _timerService.Remaining < _timerService.TotalDuration ? "Paused" : "Ready";
                }
                return "Ready";
            }
        }

        private ActiveViewMode _currentViewMode = ActiveViewMode.Auto;
        public ActiveViewMode CurrentViewMode
        {
            get => _currentViewMode;
            set
            {
                if (SetProperty(ref _currentViewMode, value))
                {
                    OnPropertyChanged(nameof(IsLauncherTrayActive));
                    OnPropertyChanged(nameof(IsPomodoroViewActive));
                    OnPropertyChanged(nameof(IsNowPlayingViewActive));
                    OnPropertyChanged(nameof(IsIdleViewModeActive));
                    OnPropertyChanged(nameof(IsFileTrayActive));
                    OnPropertyChanged(nameof(IsScheduleActive));
                }
            }
        }

        public bool IsLauncherTrayActive => _currentViewMode == ActiveViewMode.LauncherTray || (_currentViewMode == ActiveViewMode.Auto && _currentState == IslandState.LauncherTray);
        public bool IsIdleViewModeActive => _currentViewMode == ActiveViewMode.Idle || (_currentViewMode == ActiveViewMode.Auto && _currentState == IslandState.Idle);
        public bool IsFileTrayActive => _currentViewMode == ActiveViewMode.FileTray || (_currentViewMode == ActiveViewMode.Auto && _currentState == IslandState.FileTray);
        public bool IsScheduleActive => _currentViewMode == ActiveViewMode.Schedule || (_currentViewMode == ActiveViewMode.Auto && _currentState == IslandState.Schedule);

        public IScheduleService ScheduleService => _scheduleService;
        public IGoogleCalendarAuthService GoogleAuthService => _googleAuthService;
        public IGoogleCalendarApiService GoogleApiService => _googleApiService;
        public ObservableCollection<ScheduleItem> TodayScheduleItems => _scheduleService.TodayItems;
        public ObservableCollection<ScheduleItem> FilteredTodayScheduleItems => _filteredTodayScheduleItems;
        public bool HasTodayScheduleItems => _scheduleService.TodayItems.Count > 0;
        public bool HasFilteredScheduleItems => _filteredTodayScheduleItems.Count > 0;
        public int TodayScheduleCount => _scheduleService.TodayItems.Count;
        public int TodayEventsCount => _scheduleService.TodayItems.Count(i => i.EndTime.HasValue || i.Category == "Meeting" || i.HasMeetingUrl);
        public int TodayTasksCount => _scheduleService.TodayItems.Count(i => !i.EndTime.HasValue && i.Category != "Meeting" && !i.HasMeetingUrl);
        public int TodayCloudCount => _scheduleService.TodayItems.Count(i => i.IsExternal);
        public int TodayCompletedCount => _scheduleService.TodayItems.Count(i => i.IsCompleted);
        public int TodayPendingCount => _scheduleService.TodayItems.Count(i => !i.IsCompleted);
        public string TodayScheduleSummaryText => $"{TodayCompletedCount} selesai • {TodayPendingCount} tersisa";

        public ScheduleFilterType ActiveScheduleFilter
        {
            get => _activeScheduleFilter;
            set
            {
                if (SetProperty(ref _activeScheduleFilter, value))
                {
                    ApplyScheduleFilter();
            RefreshSelectedDateItems();
            RebuildCalendarGrid();
                    OnPropertyChanged(nameof(IsFilterAll));
                    OnPropertyChanged(nameof(IsFilterEvents));
                    OnPropertyChanged(nameof(IsFilterTasks));
                    OnPropertyChanged(nameof(IsFilterCloud));
                }
            }
        }

        public bool IsFilterAll => _activeScheduleFilter == ScheduleFilterType.All;
        public bool IsFilterEvents => _activeScheduleFilter == ScheduleFilterType.Events;
        public bool IsFilterTasks => _activeScheduleFilter == ScheduleFilterType.Tasks;
        public bool IsFilterCloud => _activeScheduleFilter == ScheduleFilterType.Cloud;

        public bool HasOngoingSchedule => _scheduleService.CurrentOngoingItem != null;
        public string OngoingScheduleText => _scheduleService.CurrentOngoingItem != null ? $"🔴 {_scheduleService.CurrentOngoingItem.Title}" : string.Empty;

        public string ScheduleCountBadge => _scheduleService.TodayItems.Count > 0 ? _scheduleService.TodayItems.Count.ToString() : "";
        public bool IsSyncingSchedule => _scheduleService.IsSyncing;
        public string ScheduleSyncStatusText => _scheduleService.LastSyncStatus ?? "Sinkronkan Kalender Eksternal";
        public string NextUpcomingEventText => _scheduleService.NextUpcomingItem != null
            ? $"{_scheduleService.NextUpcomingItem.FormattedTimeRange} {_scheduleService.NextUpcomingItem.Title}"
            : "Tidak ada jadwal lagi";

        public void ApplyScheduleFilter()
        {
            RunOnUIThread(() =>
            {
                _filteredTodayScheduleItems.Clear();
                IEnumerable<ScheduleItem> query = _scheduleService.TodayItems;
                switch (_activeScheduleFilter)
                {
                    case ScheduleFilterType.Events:
                        query = query.Where(i => i.EndTime.HasValue || i.Category == "Meeting" || i.HasMeetingUrl);
                        break;
                    case ScheduleFilterType.Tasks:
                        query = query.Where(i => !i.EndTime.HasValue && i.Category != "Meeting" && !i.HasMeetingUrl);
                        break;
                    case ScheduleFilterType.Cloud:
                        query = query.Where(i => i.IsExternal);
                        break;
                }
                foreach (var item in query)
                {
                    _filteredTodayScheduleItems.Add(item);
                }
                OnPropertyChanged(nameof(FilteredTodayScheduleItems));
                OnPropertyChanged(nameof(HasFilteredScheduleItems));
            });
        }

        public DateTime SelectedCalendarDate
        {
            get => _selectedCalendarDate;
            set
            {
                if (SetProperty(ref _selectedCalendarDate, value))
                {
                    OnPropertyChanged(nameof(SelectedDayName));
                    OnPropertyChanged(nameof(SelectedDayNumber));
                    OnPropertyChanged(nameof(SelectedDateFormatted));
                    RefreshSelectedDateItems();
                    UpdateCalendarSelection();
                }
            }
        }

        public DateTime DisplayMonth
        {
            get => _displayMonth;
            set
            {
                if (SetProperty(ref _displayMonth, value))
                {
                    OnPropertyChanged(nameof(DisplayMonthName));
                    OnPropertyChanged(nameof(DisplayYear));
                    RebuildCalendarGrid();
                }
            }
        }

        public string SelectedDayName => SelectedCalendarDate.ToString("dddd", CultureInfo.CurrentCulture).ToUpperInvariant();
        public string SelectedDayNumber => SelectedCalendarDate.Day.ToString();
        public string SelectedDateFormatted => SelectedCalendarDate.ToString("dd MMMM yyyy", CultureInfo.CurrentCulture);
        public string DisplayMonthName => DisplayMonth.ToString("MMMM", CultureInfo.CurrentCulture).ToUpperInvariant();
        public string DisplayYear => DisplayMonth.Year.ToString();

        public ObservableCollection<CalendarDayModel> CalendarDays => _calendarDays;
        public ObservableCollection<ScheduleItem> SelectedDateItems => _selectedDateItems;
        public bool HasSelectedDateItems => _selectedDateItems.Count > 0;
        public int SelectedDateItemsCount => _selectedDateItems.Count;

        public void RebuildCalendarGrid()
        {
            RunOnUIThread(() =>
            {
                var firstDayOfMonth = new DateTime(DisplayMonth.Year, DisplayMonth.Month, 1);
                int dayOffset = ((int)firstDayOfMonth.DayOfWeek + 6) % 7;
                var startDate = firstDayOfMonth.AddDays(-dayOffset);
                int totalCells = (dayOffset + DateTime.DaysInMonth(DisplayMonth.Year, DisplayMonth.Month) > 35) ? 42 : 35;

                var eventDates = _scheduleService.Items
                    .Select(item => item.StartTime.Date)
                    .ToHashSet();

                var selectedDate = SelectedCalendarDate.Date;
                int currentMonth = DisplayMonth.Month;

                // 1. In-place update if cell count matches (zero allocation, reuses existing visual tree)
                if (_calendarDays.Count == totalCells)
                {
                    for (int i = 0; i < totalCells; i++)
                    {
                        var date = startDate.AddDays(i);
                        var item = _calendarDays[i];
                        item.Date = date;
                        item.IsCurrentMonth = (date.Month == currentMonth);
                        item.HasEvents = eventDates.Contains(date.Date);
                        item.IsSelected = (date.Date == selectedDate);
                    }
                    return;
                }

                // 2. Adjust collection size smoothly
                while (_calendarDays.Count > totalCells)
                {
                    _calendarDays.RemoveAt(_calendarDays.Count - 1);
                }

                for (int i = 0; i < totalCells; i++)
                {
                    var date = startDate.AddDays(i);
                    bool isCurrent = (date.Month == currentMonth);
                    bool hasEvts = eventDates.Contains(date.Date);
                    bool isSel = (date.Date == selectedDate);

                    if (i < _calendarDays.Count)
                    {
                        var item = _calendarDays[i];
                        item.Date = date;
                        item.IsCurrentMonth = isCurrent;
                        item.HasEvents = hasEvts;
                        item.IsSelected = isSel;
                    }
                    else
                    {
                        _calendarDays.Add(new CalendarDayModel
                        {
                            Date = date,
                            IsCurrentMonth = isCurrent,
                            IsSelected = isSel,
                            HasEvents = hasEvts,
                            SelectCommand = SelectCalendarDayCommand
                        });
                    }
                }
            });
        }

        public void UpdateCalendarSelection()
        {
            foreach (var day in _calendarDays)
            {
                day.IsSelected = day.Date.Date == SelectedCalendarDate.Date;
            }
        }

        public void RefreshSelectedDateItems()
        {
            RunOnUIThread(() =>
            {
                var list = _scheduleService.Items
                    .Where(i => i.StartTime.Date == SelectedCalendarDate.Date)
                    .OrderBy(i => i.StartTime)
                    .ToList();

                if (_selectedDateItems.SequenceEqual(list))
                {
                    return;
                }

                _selectedDateItems.Clear();
                foreach (var item in list)
                {
                    _selectedDateItems.Add(item);
                }
                OnPropertyChanged(nameof(SelectedDateItems));
                OnPropertyChanged(nameof(HasSelectedDateItems));
                OnPropertyChanged(nameof(SelectedDateItemsCount));
            });
        }

        public string NewEventTitle
        {
            get => _newEventTitle;
            set => SetProperty(ref _newEventTitle, value);
        }

        public bool Is24HourClock => _settingsService?.Settings?.Use24HourClock ?? true;
        public string PresetMorningHeader => Is24HourClock ? "🕒 Pagi (09:00)" : "🕒 Pagi (9:00 AM)";
        public string PresetAfternoonHeader => Is24HourClock ? "🕒 Siang (13:00)" : "🕒 Siang (1:00 PM)";
        public string PresetEveningHeader => Is24HourClock ? "🕒 Sore (16:00)" : "🕒 Sore (4:00 PM)";
        public string PresetNightHeader => Is24HourClock ? "🕒 Malam (19:00)" : "🕒 Malam (7:00 PM)";

        public string FormatScheduleTime(DateTime dt)
        {
            return Is24HourClock ? dt.ToString("HH:mm") : dt.ToString("h:mm tt");
        }

        public string FormatScheduleTime(TimeSpan ts)
        {
            var dt = DateTime.Today.Add(ts);
            return FormatScheduleTime(dt);
        }

        public static bool TryParseTime(string input, out TimeSpan timeSpan)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                timeSpan = TimeSpan.Zero;
                return false;
            }
            if (TimeSpan.TryParse(input.Trim(), out timeSpan))
            {
                return true;
            }
            if (DateTime.TryParse(input.Trim(), out var dt))
            {
                timeSpan = dt.TimeOfDay;
                return true;
            }
            timeSpan = TimeSpan.Zero;
            return false;
        }

        public string NewEventTimeString
        {
            get => _newEventTimeString;
            set => SetProperty(ref _newEventTimeString, value);
        }

        public string NewEventCategory
        {
            get => _newEventCategory;
            set => SetProperty(ref _newEventCategory, value);
        }
        public IFileTrayService FileTrayService => _fileTrayService;
        public IClipboardWatcherService ClipboardWatcherService => _clipboardWatcherService;
        public bool HasStagedFiles => _fileTrayService.HasFiles;
        public int StagedFileCount => _fileTrayService.Count;
        public string StagedFilesCountBadge => _fileTrayService.Count > 0 ? _fileTrayService.Count.ToString() : "";
        public bool IsPomodoroViewActive => _currentViewMode == ActiveViewMode.Pomodoro ||
                                            (_currentViewMode == ActiveViewMode.Auto && _timerService.IsActive && !HasActiveTrack);
        public bool IsNowPlayingViewActive => (_currentViewMode == ActiveViewMode.NowPlaying && HasActiveTrack) ||
                                              (_currentViewMode == ActiveViewMode.Auto && HasActiveTrack);

        private static readonly SolidColorBrush SpotifyGreenBrush = new(Color.FromRgb(0x1D, 0xB9, 0x54));
        private static readonly SolidColorBrush AppleMusicPinkBrush = new(Color.FromRgb(0xFA, 0x2D, 0x48));
        private static readonly SolidColorBrush YouTubeRedBrush = new(Color.FromRgb(0xFF, 0x00, 0x00));
        private static readonly SolidColorBrush BrowserBlueBrush = new(Color.FromRgb(0x42, 0x85, 0xF4));
        private static readonly SolidColorBrush VlcOrangeBrush = new(Color.FromRgb(0xFF, 0x88, 0x00));

        private static readonly SolidColorBrush SpotifyBgBrush = new(Color.FromArgb(0x28, 0x1D, 0xB9, 0x54));
        private static readonly SolidColorBrush AppleMusicBgBrush = new(Color.FromArgb(0x28, 0xFA, 0x2D, 0x48));
        private static readonly SolidColorBrush YouTubeBgBrush = new(Color.FromArgb(0x28, 0xFF, 0x00, 0x00));
        private static readonly SolidColorBrush BrowserBgBrush = new(Color.FromArgb(0x28, 0x42, 0x85, 0xF4));
        private static readonly SolidColorBrush VlcBgBrush = new(Color.FromArgb(0x28, 0xFF, 0x88, 0x00));
        private static readonly SolidColorBrush DefaultAppBgBrush = new(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

        static IslandViewModel()
        {
            SpotifyGreenBrush.Freeze();
            AppleMusicPinkBrush.Freeze();
            YouTubeRedBrush.Freeze();
            BrowserBlueBrush.Freeze();
            VlcOrangeBrush.Freeze();

            SpotifyBgBrush.Freeze();
            AppleMusicBgBrush.Freeze();
            YouTubeBgBrush.Freeze();
            BrowserBgBrush.Freeze();
            VlcBgBrush.Freeze();
            DefaultAppBgBrush.Freeze();
        }

        public string SourceAppName => !string.IsNullOrWhiteSpace(CurrentTrack?.AppDisplayName)
            ? CurrentTrack.AppDisplayName
            : "Spotify";

        public string OpenActiveAppText => $"Open {SourceAppName}";

        public string OpenActiveAppToolTip => $"Open {SourceAppName} / Controls";

        public Geometry SourceAppBadgeGeometry
        {
            get
            {
                var app = Application.Current;
                if (app == null) return Geometry.Empty;

                var type = CurrentTrack?.SourceType ?? MediaSourceType.Spotify;
                return type switch
                {
                    MediaSourceType.Spotify => (Geometry)app.Resources["SpotifyIconGeometry"],
                    MediaSourceType.AppleMusic => (Geometry)app.Resources["AppleMusicIconGeometry"],
                    MediaSourceType.YouTube => (Geometry)app.Resources["YouTubeIconGeometry"],
                    MediaSourceType.Browser => (Geometry)app.Resources["GlobeBrowserIconGeometry"],
                    MediaSourceType.Vlc or MediaSourceType.MediaPlayer or _ => (Geometry)app.Resources["GenericMusicIconGeometry"]
                };
            }
        }

        public Brush SourceAppBadgeBrush
        {
            get
            {
                var type = CurrentTrack?.SourceType ?? MediaSourceType.Spotify;
                return type switch
                {
                    MediaSourceType.Spotify => SpotifyGreenBrush,
                    MediaSourceType.AppleMusic => AppleMusicPinkBrush,
                    MediaSourceType.YouTube => YouTubeRedBrush,
                    MediaSourceType.Browser => BrowserBlueBrush,
                    MediaSourceType.Vlc => VlcOrangeBrush,
                    _ => (Brush)(Application.Current?.Resources["IslandAccentBrush"] ?? Brushes.White)
                };
            }
        }

        public Brush SourceAppBadgeBackground
        {
            get
            {
                var type = CurrentTrack?.SourceType ?? MediaSourceType.Spotify;
                return type switch
                {
                    MediaSourceType.Spotify => SpotifyBgBrush,
                    MediaSourceType.AppleMusic => AppleMusicBgBrush,
                    MediaSourceType.YouTube => YouTubeBgBrush,
                    MediaSourceType.Browser => BrowserBgBrush,
                    MediaSourceType.Vlc => VlcBgBrush,
                    _ => DefaultAppBgBrush
                };
            }
        }

        public IslandViewModel(
            ISpotifyMediaService mediaService, 
            ILyricsService? lyricsService = null, 
            ISettingsService? settingsService = null,
            IFocusTimerService? timerService = null,
            ISystemMonitorService? systemMonitorService = null,
            IWeatherService? weatherService = null,
            IWindowsNotificationService? notificationService = null,
            AudioEndpointService? audioService = null,
            IFileTrayService? fileTrayService = null,
            IClipboardWatcherService? clipboardWatcherService = null,
            IScheduleService? scheduleService = null,
            IGoogleCalendarAuthService? googleAuthService = null,
            IGoogleCalendarApiService? googleApiService = null,
            IDownloadMonitorService? downloadMonitorService = null)
        {
            _mediaService = mediaService;
            _lyricsService = lyricsService ?? new LyricsService();
            _settingsService = settingsService ?? new SettingsService();
            _timerService = timerService ?? new FocusTimerService();
            _systemMonitorService = systemMonitorService ?? new SystemMonitorService();
            _weatherService = weatherService ?? new WeatherService();
            _notificationService = notificationService ?? new WindowsNotificationService();
            _audioService = audioService ?? new AudioEndpointService();
            _fileTrayService = fileTrayService ?? new FileTrayService();
            _clipboardWatcherService = clipboardWatcherService ?? new ClipboardWatcherService(_fileTrayService, _settingsService);
            _scheduleService = scheduleService ?? new ScheduleService();
            _downloadMonitorService = downloadMonitorService ?? new DownloadMonitorService(_settingsService);

            if (_fileTrayService is FileTrayService fts)
            {
                fts.ClipboardWatcherService = _clipboardWatcherService;
            }

            _googleAuthService = googleAuthService ?? new GoogleCalendarAuthService(_settingsService);
            _googleApiService = googleApiService ?? new GoogleCalendarApiService(_googleAuthService, _settingsService);

            _scheduleService.SettingsService = _settingsService;
            _scheduleService.GoogleApiService = _googleApiService;
            _fileTrayService.SettingsService = _settingsService;

            ApplyScheduleFilter();

            _scheduleService.ItemsChanged += (_, _) => RunOnUIThread(() =>
            {
                ApplyScheduleFilter();
                RefreshSelectedDateItems();
                RebuildCalendarGrid();
                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(FilteredTodayScheduleItems));
                OnPropertyChanged(nameof(HasTodayScheduleItems));
                OnPropertyChanged(nameof(HasFilteredScheduleItems));
                OnPropertyChanged(nameof(TodayScheduleCount));
                OnPropertyChanged(nameof(TodayEventsCount));
                OnPropertyChanged(nameof(TodayTasksCount));
                OnPropertyChanged(nameof(TodayCloudCount));
                OnPropertyChanged(nameof(TodayCompletedCount));
                OnPropertyChanged(nameof(TodayPendingCount));
                OnPropertyChanged(nameof(TodayScheduleSummaryText));
                OnPropertyChanged(nameof(ScheduleCountBadge));
                OnPropertyChanged(nameof(NextUpcomingEventText));
                OnPropertyChanged(nameof(HasOngoingSchedule));
                OnPropertyChanged(nameof(OngoingScheduleText));
                OnPropertyChanged(nameof(DualCapsuleWidgetText));
            });

            _scheduleService.SyncStatusChanged += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(IsSyncingSchedule));
                OnPropertyChanged(nameof(ScheduleSyncStatusText));
                if (!string.IsNullOrEmpty(_scheduleService.LastSyncStatus) &&
                    (_scheduleService.LastSyncStatus.StartsWith("Gagal") || _scheduleService.LastSyncStatus.Contains("terkirim")))
                {
                    ActiveNotification = new WindowsNotification
                    {
                        AppName = "Calendar",
                        Title = _scheduleService.LastSyncStatus.StartsWith("Gagal") ? "Sinkronisasi Gagal" : "Google Calendar",
                        Message = _scheduleService.LastSyncStatus,
                        Timestamp = DateTime.Now
                    };
                }
            });

            ScheduleItem.Use24HourFormat = _settingsService.Settings.Use24HourClock;
            NewEventTimeString = FormatScheduleTime(DateTime.Now.AddHours(1).Date.AddHours(DateTime.Now.Hour + 1));

            // Start periodic calendar sync if interval is set
            int syncInterval = (_settingsService?.Settings?.CalendarSyncIntervalMinutes > 0)
                ? _settingsService.Settings.CalendarSyncIntervalMinutes
                : 30;
            _scheduleService.StartPeriodicSync(
                syncInterval,
                () => _settingsService?.Settings?.ICalFeedUrl ?? string.Empty);

            // Automatically sync cloud calendar on startup if configured
            if (_settingsService?.Settings?.AutoSyncCalendarOnStartup == true && !string.IsNullOrWhiteSpace(_settingsService?.Settings?.ICalFeedUrl))
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(2500);
                    string? icalUrl = _settingsService?.Settings?.ICalFeedUrl;
                    if (!string.IsNullOrWhiteSpace(icalUrl))
                    {
                        await _scheduleService.SyncICalFeedAsync(icalUrl);
                    }
                });
            }

            if (_settingsService?.Settings?.IsGoogleCalendarEnabled == true)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1800);
                    await _scheduleService.SyncGoogleCalendarAsync();
                });
            }

            _scheduleService.EventReminderTriggered += (s, item) => RunOnUIThread(() =>
            {
                if (_settingsService?.Settings?.IsNotificationBannerEnabled != true) return;
                var notif = new WindowsNotification
                {
                    AppName = "Calendar",
                    Title = item.Title,
                    Message = $"Dimulai pukul {item.FormattedTimeRange}",
                    Timestamp = DateTime.Now,
                    ScheduleItemId = item.Id
                };
                if (item.HasMeetingUrl)
                {
                    notif.ActionUrl = item.MeetingUrl;
                    notif.ActionText = "Gabung Meeting";
                }
                else
                {
                    notif.ActionText = "Buka Jadwal";
                }

                if (Application.Current?.Resources["CalendarIconGeometry"] is Geometry geo)
                {
                    notif.IconGeometry = geo;
                }
                try
                {
                    notif.AccentBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.ColorHex ?? "#0A84FF"));
                }
                catch
                {
                    notif.AccentBrush = Brushes.DodgerBlue;
                }
                ActiveNotification = notif;
            });

            _fileTrayService.StagedFilesChanged += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(HasStagedFiles));
                OnPropertyChanged(nameof(StagedFileCount));
                OnPropertyChanged(nameof(StagedFilesCountBadge));
                OnPropertyChanged(nameof(IsDualActive));
            });

            _clipboardWatcherService.ScreenshotCaptured += (_, filePath) => RunOnUIThread(() =>
            {
                if (_settingsService?.Settings?.IsNotificationBannerEnabled != true) return;
                var notif = new WindowsNotification
                {
                    AppName = "File Shelf",
                    Title = "📸 Screenshot Disimpan",
                    Message = "Tangkapan layar siap di-drag ke chat atau dokumen",
                    Timestamp = DateTime.Now,
                    AccentBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF9500")),
                    IconGeometry = Application.Current?.TryFindResource("FolderIconGeometry") as Geometry,
                    ActionText = "Buka Shelf"
                };
                ActiveNotification = notif;
            });

            _clipboardWatcherService.FilesCaptured += (_, paths) => RunOnUIThread(() =>
            {
                if (_settingsService?.Settings?.IsNotificationBannerEnabled != true) return;
                string title = paths.Count == 1 ? $"📁 {System.IO.Path.GetFileName(paths[0])}" : $"📁 {paths.Count} File Disalin";
                var notif = new WindowsNotification
                {
                    AppName = "File Shelf",
                    Title = title,
                    Message = "File berhasil ditambahkan ke shelf",
                    Timestamp = DateTime.Now,
                    AccentBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0A84FF")),
                    IconGeometry = Application.Current?.TryFindResource("FolderIconGeometry") as Geometry,
                    ActionText = "Buka Shelf"
                };
                ActiveNotification = notif;
            });

            var (initVol, initMuted) = _audioService.GetCurrentVolume();
            _volumePercent = initVol;
            _isMuted = initMuted;

            _audioService.VolumeChanged += (_, e) => RunOnUIThread(() =>
            {
                // Discard external volume changes while user is dragging or during 250ms cooldown after release
                if (!_isDraggingVolume && (Environment.TickCount64 - _lastVolumeDragReleaseTick > 250))
                {
                    bool volChanged = _volumePercent != e.VolumePercent;
                    bool muteChanged = _isMuted != e.IsMuted;

                    if (volChanged || muteChanged)
                    {
                        _volumePercent = e.VolumePercent;
                        _isMuted = e.IsMuted;
                        if (volChanged) OnPropertyChanged(nameof(VolumePercent));
                        if (muteChanged) OnPropertyChanged(nameof(IsMuted));
                        OnPropertyChanged(nameof(VolumeTooltip));
                        OnPropertyChanged(nameof(VolumeIconGeometry));
                    }
                }
            });

            if (_settingsService != null)
            {
                _settingsService.SettingsChanged += (_, _) => RunOnUIThread(() =>
                {
                    UpdateIdleClock();
                    UpdateIdleWidgetServices();
                    ScheduleItem.Use24HourFormat = _settingsService?.Settings?.Use24HourClock ?? true;
                    foreach (var item in _scheduleService.Items)
                    {
                        item.RefreshTimeFormat();
                    }
                    NewEventTimeString = FormatScheduleTime(DateTime.Now.AddHours(1).Date.AddHours(DateTime.Now.Hour + 1));
                    RefreshSelectedDateItems();
                    OnPropertyChanged(nameof(Is24HourClock));
                    OnPropertyChanged(nameof(PresetMorningHeader));
                    OnPropertyChanged(nameof(PresetAfternoonHeader));
                    OnPropertyChanged(nameof(PresetEveningHeader));
                    OnPropertyChanged(nameof(PresetNightHeader));
                    OnPropertyChanged(nameof(TodayScheduleItems));
                    OnPropertyChanged(nameof(SelectedDateItems));
                    OnPropertyChanged(nameof(NextUpcomingEventText));
                    OnPropertyChanged(nameof(DualCapsuleWidgetText));
                    OnPropertyChanged(nameof(IsDualActive));
                    OnPropertyChanged(nameof(CurrentIdleWidget));
                    OnPropertyChanged(nameof(IsIdleWidgetClock));
                    OnPropertyChanged(nameof(IsIdleWidgetSystem));
                    OnPropertyChanged(nameof(IsIdleWidgetWeather));
                    OnPropertyChanged(nameof(IsIdleWidgetCalendar));
                    OnPropertyChanged(nameof(IsIdleWidgetDownload));
                    OnPropertyChanged(nameof(IdleDownloadSummaryText));
                    OnPropertyChanged(nameof(IsExpandLocked));
                    OnPropertyChanged(nameof(LockExpandTooltip));
                    OnPropertyChanged(nameof(LockExpandIconBrush));
                    OnPropertyChanged(nameof(IsSplitLyricsEnabled));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));

                    var appSettings = _settingsService?.Settings;
                    int periodicInterval = (appSettings != null && appSettings.CalendarSyncIntervalMinutes > 0)
                        ? appSettings.CalendarSyncIntervalMinutes
                        : 30;
                    _scheduleService.StartPeriodicSync(
                        periodicInterval,
                        () => _settingsService?.Settings?.ICalFeedUrl ?? string.Empty);
                });
            }

            _systemMonitorService.StatsUpdated += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(IdleCpuRamText));
                OnPropertyChanged(nameof(DualCapsuleWidgetText));
            });

            _weatherService.WeatherUpdated += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(IdleWeatherText));
                OnPropertyChanged(nameof(IdleWeatherLocation));
                OnPropertyChanged(nameof(DualCapsuleWidgetText));
            });

            _notificationService.NotificationReceived += (_, notif) => RunOnUIThread(() =>
            {
                if (!(_settingsService?.Settings?.IsNotificationBannerEnabled ?? true)) return;
                ActiveNotification = notif;
            });

            DismissNotificationCommand = new RelayCommand(DismissNotification);

            TestNotificationCommand = new RelayCommand(() =>
            {
                _notificationService.PostNotification(
                    "Discord",
                    "Hanif Wijaya",
                    "Halo! Ini adalah preview banner notifikasi Windows di Dynamic Island.");
            });

            UpdateIdleWidgetServices();
            _notificationService.Start();

            _timerService.Tick += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(TimerDisplayTime));
                OnPropertyChanged(nameof(TimerProgress));
                OnPropertyChanged(nameof(TimerRemainingFraction));
                OnPropertyChanged(nameof(TimerRingArcGeometry));
                OnPropertyChanged(nameof(TimerStatusText));
            });

            _timerService.StateChanged += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(IsTimerActive));
                OnPropertyChanged(nameof(IsTimerRunning));
                OnPropertyChanged(nameof(IsTimerFinished));
                OnPropertyChanged(nameof(TimerDisplayTime));
                OnPropertyChanged(nameof(TimerProgress));
                OnPropertyChanged(nameof(TimerRemainingFraction));
                OnPropertyChanged(nameof(TimerRingArcGeometry));
                OnPropertyChanged(nameof(TimerStatusText));
                OnPropertyChanged(nameof(PomodoroCapsuleLabel));
                OnPropertyChanged(nameof(IsStopwatchMode));
                OnPropertyChanged(nameof(TimerModeTitle));

                bool dual = IsDualActive;
                if (dual != _lastDualActive)
                {
                    _lastDualActive = dual;
                    OnPropertyChanged(nameof(IsDualActive));
                }

                bool pomo = IsPomodoroViewActive;
                if (pomo != _lastPomodoroViewActive)
                {
                    _lastPomodoroViewActive = pomo;
                    OnPropertyChanged(nameof(IsPomodoroViewActive));
                }
            });

            _timerService.Finished += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(IsTimerFinished));
                OnPropertyChanged(nameof(IsTimerRunning));
                OnPropertyChanged(nameof(TimerProgress));
                OnPropertyChanged(nameof(TimerRemainingFraction));
                OnPropertyChanged(nameof(TimerRingArcGeometry));
                OnPropertyChanged(nameof(TimerStatusText));
                OnPropertyChanged(nameof(IsPomodoroViewActive));
                OnPropertyChanged(nameof(PomodoroCapsuleLabel));
            });

            ThemeService.ThemeChanged += (_, _) => RunOnUIThread(() =>
            {
                OnPropertyChanged(nameof(ShuffleIconBrush));
                OnPropertyChanged(nameof(LyricsIconBrush));
                OnPropertyChanged(nameof(SourceAppBadgeBrush));
                OnPropertyChanged(nameof(SourceAppBadgeBackground));
            });

            TogglePlayPauseCommand = new RelayCommand(async () => await _mediaService.TogglePlayPauseAsync());
            NextCommand = new RelayCommand(async () => await _mediaService.NextAsync());
            PreviousCommand = new RelayCommand(async () => await _mediaService.PreviousAsync());
            ToggleShuffleCommand = new RelayCommand(async () => await _mediaService.CycleShuffleModeAsync());
            ToggleLyricsCommand = new RelayCommand(() =>
            {
                IsLyricsModeActive = !IsLyricsModeActive;
                if (IsLyricsModeActive)
                {
                    _isSplitLyricsExpanded = true;
                }
                else
                {
                    _isSplitLyricsExpanded = false;
                }
                OnPropertyChanged(nameof(IsLyricsModeActive));
                OnPropertyChanged(nameof(IsSplitLyricsExpanded));
                OnPropertyChanged(nameof(IsSplitLyricsActive));
                OnPropertyChanged(nameof(IsInternalLyricsVisible));
            });
            ToggleSplitLyricsExpandCommand = new RelayCommand(() =>
            {
                IsSplitLyricsExpanded = !IsSplitLyricsExpanded;
            });
            CloseSplitLyricsExpandCommand = new RelayCommand(() =>
            {
                _isSplitLyricsExpanded = false;
                IsLyricsModeActive = false;
                OnPropertyChanged(nameof(IsSplitLyricsExpanded));
                OnPropertyChanged(nameof(IsSplitLyricsActive));
            });

            OpenActiveMediaAppCommand = new RelayCommand(async () => await _mediaService.OpenActiveMediaAppAsync());

            StartFocusTimerCommand = new RelayCommand(param =>
            {
                int mins = 25;
                if (param is int i) mins = i;
                else if (param is string s && int.TryParse(s, out int parsed)) mins = parsed;
                _timerService.StartCountdown(TimeSpan.FromMinutes(mins));
            });

            SetCustomDurationCommand = new RelayCommand(param =>
            {
                if (param is int i)
                {
                    _timerService.SetDuration(TimeSpan.FromMinutes(i));
                }
                else if (param is string s)
                {
                    if (s.EndsWith("s", StringComparison.OrdinalIgnoreCase) && int.TryParse(s.TrimEnd('s', 'S'), out int secs))
                    {
                        _timerService.SetDuration(TimeSpan.FromSeconds(secs));
                    }
                    else if (int.TryParse(s, out int parsed))
                    {
                        _timerService.SetDuration(TimeSpan.FromMinutes(parsed));
                    }
                }
            });

            AddTimerSecondsCommand = new RelayCommand(param =>
            {
                int secs = 15;
                if (param is int i) secs = i;
                else if (param is string s && int.TryParse(s, out int parsed)) secs = parsed;
                _timerService.AddSeconds(secs);
            });

            ToggleCustomTimeEditorCommand = new RelayCommand(() =>
            {
                if (!IsCustomTimeEditorOpen)
                {
                    var cur = _timerService.Remaining;
                    if (cur <= TimeSpan.Zero) cur = _timerService.TotalDuration;
                    if (cur <= TimeSpan.Zero) cur = TimeSpan.FromMinutes(25);
                    CustomTimeMinutes = (int)cur.TotalMinutes;
                    CustomTimeSeconds = cur.Seconds;
                }
                IsCustomTimeEditorOpen = !IsCustomTimeEditorOpen;
            });

            StepCustomMinutesCommand = new RelayCommand(param =>
            {
                int delta = 1;
                if (param is int i) delta = i;
                else if (param is string s && int.TryParse(s, out int parsed)) delta = parsed;
                CustomTimeMinutes = Math.Clamp(CustomTimeMinutes + delta, 0, 99);
            });

            StepCustomSecondsCommand = new RelayCommand(param =>
            {
                int delta = 5;
                if (param is int i) delta = i;
                else if (param is string s && int.TryParse(s, out int parsed)) delta = parsed;
                int newSec = CustomTimeSeconds + delta;
                if (newSec >= 60)
                {
                    newSec -= 60;
                    CustomTimeMinutes = Math.Clamp(CustomTimeMinutes + 1, 0, 99);
                }
                else if (newSec < 0)
                {
                    if (CustomTimeMinutes > 0)
                    {
                        newSec += 60;
                        CustomTimeMinutes = Math.Clamp(CustomTimeMinutes - 1, 0, 99);
                    }
                    else
                    {
                        newSec = 0;
                    }
                }
                CustomTimeSeconds = newSec;
            });

            ApplyCustomDurationCommand = new RelayCommand(() =>
            {
                var duration = TimeSpan.FromMinutes(CustomTimeMinutes) + TimeSpan.FromSeconds(CustomTimeSeconds);
                if (duration < TimeSpan.FromSeconds(5)) duration = TimeSpan.FromSeconds(5);
                _timerService.SetDuration(duration);
                IsCustomTimeEditorOpen = false;
            });

            StartStopwatchCommand = new RelayCommand(() =>
            {
                _timerService.StartStopwatch();
                OnPropertyChanged(nameof(IsStopwatchMode));
                OnPropertyChanged(nameof(TimerModeTitle));
                OnPropertyChanged(nameof(TimerStatusText));
            });
            ToggleTimerCommand = new RelayCommand(() => _timerService.TogglePlayPause());
            AddTimerMinuteCommand = new RelayCommand(() => _timerService.AddMinutes(1));
            AddTimerMinutesCommand = new RelayCommand(param =>
            {
                int mins = 1;
                if (param is int i) mins = i;
                else if (param is string s && int.TryParse(s, out int parsed)) mins = parsed;
                _timerService.AddMinutes(mins);
            });
            ResetTimerCommand = new RelayCommand(() =>
            {
                _timerService.Reset();
                IsCustomTimeEditorOpen = false;
            });
            DismissTimerCommand = new RelayCommand(() =>
            {
                _timerService.Stop();
                if (CurrentViewMode == ActiveViewMode.Pomodoro)
                {
                    CurrentViewMode = ActiveViewMode.Auto;
                }
            });

            SwitchToNowPlayingCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.NowPlaying;
                CurrentState = HasActiveTrack ? IslandState.Expanded : IslandState.Compact;
            });

            SwitchToPomodoroCommand = new RelayCommand(() =>
            {
                if (!_timerService.IsActive || _timerService.IsFinished)
                {
                    int mins = _timerService.CustomDurationMinutes > 0 ? _timerService.CustomDurationMinutes : 25;
                    _timerService.SetDuration(TimeSpan.FromMinutes(mins));
                }
                CurrentViewMode = ActiveViewMode.Pomodoro;
                CurrentState = IslandState.Pomodoro;
            });

            SwitchToLauncherTrayCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.LauncherTray;
                CurrentState = IslandState.LauncherTray;
            });

            SwitchToIdleCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.Idle;
                CurrentState = IslandState.Idle;
            });

            SwitchToFileTrayCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.FileTray;
                CurrentState = IslandState.FileTray;
            });

            CloseFileTrayCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.Auto;
                CurrentState = HasActiveTrack ? IslandState.Compact : IslandState.Idle;
            });

            ClearFileTrayCommand = new RelayCommand(() =>
            {
                _fileTrayService.ClearAll();
            });

            PasteToFileTrayCommand = new RelayCommand(async () =>
            {
                await _fileTrayService.PasteFromClipboardAsync();
                CurrentViewMode = ActiveViewMode.FileTray;
                CurrentState = IslandState.FileTray;
            });

            RemoveFileTrayItemCommand = new RelayCommand(param =>
            {
                if (param is FileTrayItem item)
                {
                    _fileTrayService.RemoveFile(item);
                }
            });

            OpenFileTrayItemCommand = new RelayCommand(param =>
            {
                if (param is FileTrayItem item)
                {
                    _fileTrayService.OpenFile(item);
                }
            });

            ExploreFileTrayItemCommand = new RelayCommand(param =>
            {
                if (param is FileTrayItem item)
                {
                    _fileTrayService.ShowInExplorer(item);
                }
            });

            CopyFileTrayItemToClipboardCommand = new RelayCommand(param =>
            {
                if (param is FileTrayItem item)
                {
                    _fileTrayService.CopyFileToClipboard(item);
                }
            });

            CompressFileTrayItemToZipCommand = new RelayCommand(async param =>
            {
                if (param is FileTrayItem item)
                {
                    await _fileTrayService.CompressToZipAsync(item);
                }
            });

            SwitchToScheduleCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.Schedule;
                CurrentState = IslandState.Schedule;
            });

            CloseScheduleCommand = new RelayCommand(() =>
            {
                CurrentViewMode = ActiveViewMode.Auto;
                CurrentState = HasActiveTrack ? IslandState.Compact : IslandState.Idle;
            });

            AddScheduleItemCommand = new RelayCommand(() =>
            {
                if (string.IsNullOrWhiteSpace(NewEventTitle)) return;

                DateTime startTime = SelectedCalendarDate.Date.AddHours(DateTime.Now.Hour + 1);
                DateTime endTime = startTime.AddMinutes(45);

                if (NewEventTimeString.Contains("-"))
                {
                    var parts = NewEventTimeString.Split('-');
                    if (TryParseTime(parts[0], out var tsStart))
                    {
                        startTime = SelectedCalendarDate.Date.Add(tsStart);
                    }
                    if (TryParseTime(parts[1], out var tsEnd))
                    {
                        endTime = SelectedCalendarDate.Date.Add(tsEnd);
                        if (endTime <= startTime) endTime = startTime.AddMinutes(45);
                    }
                    else
                    {
                        endTime = startTime.AddMinutes(45);
                    }
                }
                else if (TryParseTime(NewEventTimeString, out var timeSpan))
                {
                    startTime = SelectedCalendarDate.Date.Add(timeSpan);
                    endTime = startTime.AddMinutes(45);
                }

                string detectedCategory = NewEventCategory ?? "General";
                string titleLower = (NewEventTitle ?? string.Empty).ToLowerInvariant();
                if (detectedCategory == "General")
                {
                    if (titleLower.Contains("meet") || titleLower.Contains("zoom") || titleLower.Contains("teams") || titleLower.Contains("sync") || titleLower.Contains("call") || titleLower.Contains("standup") || titleLower.Contains("rapat") || titleLower.Contains("diskusi") || titleLower.Contains("1-on-1"))
                    {
                        detectedCategory = "Meeting";
                    }
                    else if (titleLower.Contains("fokus") || titleLower.Contains("focus") || titleLower.Contains("coding") || titleLower.Contains("deep work") || titleLower.Contains("belajar") || titleLower.Contains("study"))
                    {
                        detectedCategory = "Focus";
                    }
                    else if (titleLower.Contains("kerja") || titleLower.Contains("work") || titleLower.Contains("task") || titleLower.Contains("tugas") || titleLower.Contains("pr") || titleLower.Contains("review"))
                    {
                        detectedCategory = "Work";
                    }
                }

                string color = detectedCategory switch
                {
                    "Work" => "#0A84FF",
                    "Meeting" => "#FF9F0A",
                    "Focus" => "#30D158",
                    "Personal" => "#BF5AF2",
                    _ => "#0A84FF"
                };

                var item = new ScheduleItem
                {
                    Title = NewEventTitle?.Trim() ?? string.Empty,
                    StartTime = startTime,
                    EndTime = endTime,
                    Category = detectedCategory,
                    ColorHex = color,
                    IsCompleted = false
                };

                _scheduleService.AddItem(item);
                NewEventTitle = string.Empty;
                NewEventTimeString = FormatScheduleTime(DateTime.Now.AddHours(1).Date.AddHours(DateTime.Now.Hour + 1));
                RefreshSelectedDateItems();
                RebuildCalendarGrid();
                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(HasTodayScheduleItems));
                OnPropertyChanged(nameof(TodayScheduleCount));
                OnPropertyChanged(nameof(ScheduleCountBadge));
                OnPropertyChanged(nameof(NextUpcomingEventText));
            });

            RemoveScheduleItemCommand = new RelayCommand(param =>
            {
                if (param is ScheduleItem item)
                {
                    _scheduleService.RemoveItem(item.Id);
                }
                else if (param is string id)
                {
                    _scheduleService.RemoveItem(id);
                }
                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(HasTodayScheduleItems));
                OnPropertyChanged(nameof(TodayScheduleCount));
                OnPropertyChanged(nameof(ScheduleCountBadge));
                OnPropertyChanged(nameof(NextUpcomingEventText));
            });

            ToggleScheduleCompleteCommand = new RelayCommand(param =>
            {
                if (param is ScheduleItem item)
                {
                    _scheduleService.ToggleComplete(item.Id);
                }
                else if (param is string id)
                {
                    _scheduleService.ToggleComplete(id);
                }
                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(NextUpcomingEventText));
            });

            ClearCompletedScheduleCommand = new RelayCommand(() =>
            {
                _scheduleService.ClearCompleted();
                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(HasTodayScheduleItems));
                OnPropertyChanged(nameof(TodayScheduleCount));
                OnPropertyChanged(nameof(ScheduleCountBadge));
                OnPropertyChanged(nameof(NextUpcomingEventText));
            });

            SyncICalCommand = new RelayCommand(async () =>
            {
                if (_settingsService?.Settings?.IsGoogleCalendarEnabled == true)
                {
                    await _scheduleService.SyncGoogleCalendarAsync();
                }

                string url = _settingsService?.Settings?.ICalFeedUrl ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(url))
                {
                    await _scheduleService.SyncICalFeedAsync(url);
                }
                else if (_settingsService?.Settings?.IsGoogleCalendarEnabled != true)
                {
                    ActiveNotification = new WindowsNotification
                    {
                        AppName = "Calendar",
                        Title = "Sinkronisasi Kalender",
                        Message = "Hubungkan Google Calendar atau atur URL iCal di Settings.",
                        Timestamp = DateTime.Now
                    };
                }

                if (!string.IsNullOrEmpty(_scheduleService.LastSyncStatus))
                {
                    ActiveNotification = new WindowsNotification
                    {
                        AppName = "Calendar",
                        Title = _scheduleService.LastSyncStatus.StartsWith("Gagal") ? "Sinkronisasi Gagal" : "Google Calendar",
                        Message = _scheduleService.LastSyncStatus,
                        Timestamp = DateTime.Now
                    };
                }

                OnPropertyChanged(nameof(TodayScheduleItems));
                OnPropertyChanged(nameof(HasTodayScheduleItems));
                OnPropertyChanged(nameof(TodayScheduleCount));
                OnPropertyChanged(nameof(NextUpcomingEventText));
            });

            SetScheduleFilterCommand = new RelayCommand(param =>
            {
                if (param is ScheduleFilterType filterType)
                {
                    ActiveScheduleFilter = filterType;
                }
                else if (param is string str && Enum.TryParse<ScheduleFilterType>(str, true, out var parsed))
                {
                    ActiveScheduleFilter = parsed;
                }
            });

            OpenMeetingLinkCommand = new RelayCommand(param =>
            {
                string? url = null;
                if (param is ScheduleItem item)
                {
                    url = item.MeetingUrl;
                }
                else if (param is string str)
                {
                    url = str;
                }

                if (!string.IsNullOrWhiteSpace(url))
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = url,
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[IslandViewModel] OpenMeetingLink error: {ex.Message}");
                    }
                }
            });

            StartFocusForScheduleCommand = new RelayCommand(param =>
            {
                if (param is ScheduleItem item)
                {
                    TimeSpan duration = TimeSpan.FromMinutes(25);
                    if (item.EndTime.HasValue && item.EndTime.Value > DateTime.Now)
                    {
                        var remaining = item.EndTime.Value - DateTime.Now;
                        if (remaining.TotalMinutes >= 5 && remaining.TotalMinutes <= 180)
                        {
                            duration = remaining;
                        }
                    }
                    _timerService.StartCountdown(duration);
                    CurrentViewMode = ActiveViewMode.Pomodoro;
                    if (CurrentState != IslandState.Expanded)
                    {
                        CurrentState = IslandState.Expanded;
                    }
                }
            });

            SnoozeScheduleItemCommand = new RelayCommand(param =>
            {
                string? id = param as string;
                if (string.IsNullOrEmpty(id) && ActiveNotification != null)
                {
                    id = ActiveNotification.ScheduleItemId;
                }

                if (!string.IsNullOrEmpty(id))
                {
                    _scheduleService.SnoozeItem(id, 5);
                }
                DismissNotification();
            });

            OpenNotificationActionCommand = new RelayCommand(() =>
            {
                if (ActiveNotification != null)
                {
                    if (!string.IsNullOrWhiteSpace(ActiveNotification.ActionUrl))
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = ActiveNotification.ActionUrl,
                                UseShellExecute = true
                            });
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[IslandViewModel] Notification action open error: {ex.Message}");
                        }
                    }
                    else
                    {
                        CurrentViewMode = ActiveViewMode.Schedule;
                        if (CurrentState != IslandState.Expanded)
                        {
                            CurrentState = IslandState.Expanded;
                        }
                    }
                    DismissNotification();
                }
            });

            SelectCalendarDayCommand = new RelayCommand(param =>
            {
                DateTime dt = DateTime.Today;
                if (param is CalendarDayModel day)
                {
                    dt = day.Date;
                }
                else if (param is DateTime paramDt)
                {
                    dt = paramDt;
                }
                else
                {
                    return;
                }

                SelectedCalendarDate = dt;
                if (dt.Month != DisplayMonth.Month || dt.Year != DisplayMonth.Year)
                {
                    DisplayMonth = new DateTime(dt.Year, dt.Month, 1);
                }
            });

            PrevMonthCommand = new RelayCommand(() =>
            {
                DisplayMonth = DisplayMonth.AddMonths(-1);
            });

            NextMonthCommand = new RelayCommand(() =>
            {
                DisplayMonth = DisplayMonth.AddMonths(1);
            });

            TodayCalendarCommand = new RelayCommand(() =>
            {
                SelectedCalendarDate = DateTime.Today;
                DisplayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            });

            AdjustNewEventTimeCommand = new RelayCommand(param =>
            {
                int minutes = 60;
                if (param is int m) minutes = m;
                else if (param is string s)
                {
                    if (s.Contains(":") || s.Contains("AM", StringComparison.OrdinalIgnoreCase) || s.Contains("PM", StringComparison.OrdinalIgnoreCase))
                    {
                        if (TryParseTime(s, out var presetTs))
                        {
                            NewEventTimeString = FormatScheduleTime(presetTs);
                        }
                        else
                        {
                            NewEventTimeString = s;
                        }
                        return;
                    }
                    if (int.TryParse(s, out var parsedM)) minutes = parsedM;
                }

                string timeToParse = NewEventTimeString;
                if (timeToParse.Contains("-"))
                {
                    timeToParse = timeToParse.Split('-')[0].Trim();
                }

                if (TryParseTime(timeToParse, out var currentTs))
                {
                    var newTs = currentTs.Add(TimeSpan.FromMinutes(minutes));
                    if (newTs < TimeSpan.Zero) newTs = newTs.Add(TimeSpan.FromHours(24));
                    else if (newTs >= TimeSpan.FromHours(24)) newTs = newTs.Subtract(TimeSpan.FromHours(24));
                    NewEventTimeString = FormatScheduleTime(newTs);
                }
                else
                {
                    NewEventTimeString = FormatScheduleTime(DateTime.Now.AddHours(1).Date.AddHours(DateTime.Now.Hour + 1));
                }
            });

            ToggleMuteCommand = new RelayCommand(() =>
            {
                _audioService.ToggleMute();
                var (v, m) = _audioService.GetCurrentVolume();
                _volumePercent = v;
                _isMuted = m;
                OnPropertyChanged(nameof(VolumePercent));
                OnPropertyChanged(nameof(IsMuted));
                OnPropertyChanged(nameof(VolumeTooltip));
                OnPropertyChanged(nameof(VolumeIconGeometry));
            });

            ToggleLockExpandCommand = new RelayCommand(() =>
            {
                if (_settingsService != null)
                {
                    var settings = _settingsService.Settings;
                    settings.IsExpandLocked = !settings.IsExpandLocked;
                    _settingsService.Save(settings);
                    OnPropertyChanged(nameof(IsExpandLocked));
                    OnPropertyChanged(nameof(LockExpandTooltip));
                    OnPropertyChanged(nameof(LockExpandIconBrush));
                }
            });

            ToggleLauncherTrayCommand = new RelayCommand(() =>
            {
                if (CurrentViewMode == ActiveViewMode.LauncherTray)
                {
                    CurrentViewMode = ActiveViewMode.Auto;
                    CurrentState = HasActiveTrack ? IslandState.Compact : IslandState.Idle;
                }
                else
                {
                    CurrentViewMode = ActiveViewMode.LauncherTray;
                    CurrentState = IslandState.LauncherTray;
                }
            });

            ExpandCommand = new RelayCommand(() =>
            {
                if (HasActiveTrack)
                {
                    CurrentState = IslandState.Expanded;
                    if (HasSyncedLyrics)
                    {
                        IsLyricsModeActive = true;
                        if (IsSplitLyricsEnabled)
                        {
                            _isSplitLyricsExpanded = true;
                        }
                    }
                    RefreshVolumeForCurrentTrack();
                    OnPropertyChanged(nameof(IsLyricsModeActive));
                    OnPropertyChanged(nameof(IsSplitLyricsExpanded));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                }
            });

            CollapseCommand = new RelayCommand(() =>
            {
                _isSplitLyricsExpanded = false;
                CurrentState = HasActiveTrack ? IslandState.Compact : IslandState.Idle;
                if (CurrentViewMode == ActiveViewMode.NowPlaying || CurrentViewMode == ActiveViewMode.FileTray || CurrentViewMode == ActiveViewMode.Schedule)
                {
                    CurrentViewMode = ActiveViewMode.Auto;
                }
                OnPropertyChanged(nameof(IsSplitLyricsExpanded));
                OnPropertyChanged(nameof(IsSplitLyricsActive));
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
            _clockTimer.Tick += (_, _) =>
            {
                if (_currentState == IslandState.Idle)
                {
                    UpdateIdleClock();
                }
            };
            UpdateIdleClock();
            UpdateClockTimerState();
            RebuildCalendarGrid();
            RefreshSelectedDateItems();

            _ = Task.Run(async () =>
            {
                await _fileTrayService.LoadPersistentStateAsync();
            });

            OpenDownloadedFileCommand = new RelayCommand(() =>
            {
                if (_activeDownload != null)
                {
                    _downloadMonitorService.OpenDownloadedFile(_activeDownload);
                }
            });

            DismissDownloadCommand = new RelayCommand(() =>
            {
                _downloadDismissTimer?.Stop();
                _isDownloadCompleted = false;
                _activeDownload = null;
                NotifyDownloadProperties();
            });

            _downloadMonitorService.DownloadStarted += (_, item) => RunOnUIThread(() =>
            {
                _downloadDismissTimer?.Stop();
                _isDownloadCompleted = false;
                _activeDownload = item;
                NotifyDownloadProperties();
            });

            _downloadMonitorService.DownloadUpdated += (_, item) => RunOnUIThread(() =>
            {
                _activeDownload = item;
                NotifyDownloadProperties();
            });

            _downloadMonitorService.DownloadCompleted += (_, item) => RunOnUIThread(() =>
            {
                _activeDownload = item;
                _isDownloadCompleted = true;
                NotifyDownloadProperties();

                if (_settingsService?.Settings?.AutoAddDownloadToFileTray == true && !string.IsNullOrEmpty(item.FilePath))
                {
                    _ = _fileTrayService.AddFilesAsync(new[] { item.FilePath });
                }

                int dismissSecs = _settingsService?.Settings?.DownloadAutoDismissSeconds ?? 4;
                if (dismissSecs > 0)
                {
                    _downloadDismissTimer?.Stop();
                    _downloadDismissTimer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(dismissSecs)
                    };
                    _downloadDismissTimer.Tick += (s, e) =>
                    {
                        _downloadDismissTimer.Stop();
                        _isDownloadCompleted = false;
                        _activeDownload = null;
                        NotifyDownloadProperties();
                    };
                    _downloadDismissTimer.Start();
                }
            });

            _downloadMonitorService.DownloadCancelled += (_, item) => RunOnUIThread(() =>
            {
                _downloadDismissTimer?.Stop();
                _isDownloadCompleted = false;
                _activeDownload = null;
                NotifyDownloadProperties();
            });

            _downloadMonitorService.Start();
        }

        private void NotifyDownloadProperties()
        {
            OnPropertyChanged(nameof(ActiveDownload));
            OnPropertyChanged(nameof(DownloadBannerImage));
            OnPropertyChanged(nameof(IsDownloadActive));
            OnPropertyChanged(nameof(IsDownloadCompleted));
            OnPropertyChanged(nameof(DownloadDisplayName));
            OnPropertyChanged(nameof(DownloadDisplayTitle));
            OnPropertyChanged(nameof(DownloadDisplaySubtitle));
            OnPropertyChanged(nameof(DownloadSpeedText));
            OnPropertyChanged(nameof(DownloadProgress));
            OnPropertyChanged(nameof(DownloadProgressArcGeometry));
            OnPropertyChanged(nameof(DownloadPercentSimpleText));
            OnPropertyChanged(nameof(DownloadProgressStrokeBrush));
            OnPropertyChanged(nameof(DownloadSourceBadgeBackground));
            OnPropertyChanged(nameof(DownloadSourceBadgeBrush));
            OnPropertyChanged(nameof(DownloadSourceBadgeGeometry));
            OnPropertyChanged(nameof(IsDownloadIndeterminate));
            OnPropertyChanged(nameof(DownloadSourceApp));
            OnPropertyChanged(nameof(DownloadCompletionStatusText));
            OnPropertyChanged(nameof(IdleDownloadSummaryText));
            OnPropertyChanged(nameof(IdleDownloadTooltip));
            OnPropertyChanged(nameof(DualCapsuleWidgetText));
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

        private void UpdateIdleWidgetServices()
        {
            if (CurrentIdleWidget == IdleWidgetType.SystemPerformance)
            {
                _systemMonitorService.Start();
            }
            else
            {
                _systemMonitorService.Stop();
            }

            if (CurrentIdleWidget == IdleWidgetType.Weather)
            {
                _weatherService.Start();
            }
            else
            {
                _weatherService.Stop();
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

        public void SyncMasterVolume()
        {
            var (v, m) = _audioService.GetCurrentVolume();
            if (_volumePercent != v || _isMuted != m)
            {
                _volumePercent = v;
                _isMuted = m;
                OnPropertyChanged(nameof(VolumePercent));
                OnPropertyChanged(nameof(IsMuted));
                OnPropertyChanged(nameof(VolumeTooltip));
                OnPropertyChanged(nameof(VolumeIconGeometry));
            }
        }

        public void RefreshVolumeForCurrentTrack() => SyncMasterVolume();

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
                RefreshVolumeForCurrentTrack();
                OnPropertyChanged(nameof(FormattedPosition));
                OnPropertyChanged(nameof(FormattedDuration));
                OnPropertyChanged(nameof(SourceAppName));
                OnPropertyChanged(nameof(OpenActiveAppText));
                OnPropertyChanged(nameof(OpenActiveAppToolTip));
                OnPropertyChanged(nameof(SourceAppBadgeGeometry));
                OnPropertyChanged(nameof(SourceAppBadgeBrush));
                OnPropertyChanged(nameof(SourceAppBadgeBackground));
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
                OnPropertyChanged(nameof(CurrentLyricLineText));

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
                    OnPropertyChanged(nameof(HasSyncedLyrics));
                    OnPropertyChanged(nameof(CurrentLyricLineText));
                    OnPropertyChanged(nameof(IsSplitLyricsActive));
                    OnPropertyChanged(nameof(IsInternalLyricsVisible));
                    DynamicIsland.Helpers.MemoryHelper.TrimMemoryAsync(350);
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

        private static string FormatMediaTime(TimeSpan time)
        {
            return time.Hours > 0
                ? time.ToString(@"h\:mm\:ss")
                : time.ToString(@"m\:ss");
        }

        public void Dispose()
        {
            try
            {
                _clockTimer?.Stop();
                _downloadDismissTimer?.Stop();
                _downloadDismissTimer = null;

                (_mediaService as IDisposable)?.Dispose();
                (_lyricsService as IDisposable)?.Dispose();
                (_timerService as IDisposable)?.Dispose();
                (_weatherService as IDisposable)?.Dispose();
                (_systemMonitorService as IDisposable)?.Dispose();
                (_scheduleService as IDisposable)?.Dispose();
                (_downloadMonitorService as IDisposable)?.Dispose();
                (_fileTrayService as IDisposable)?.Dispose();
                (_clipboardWatcherService as IDisposable)?.Dispose();
                (_audioService as IDisposable)?.Dispose();
            }
            catch { }
        }
    }
}
