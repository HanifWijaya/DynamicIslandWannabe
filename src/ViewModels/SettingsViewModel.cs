using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;

namespace DynamicIsland.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        private readonly ISettingsService _settingsService;
        private readonly IScheduleService? _scheduleService;
        private readonly IGoogleCalendarAuthService _googleAuthService;
        private readonly IGoogleCalendarApiService _googleApiService;

        private OverlayMode _selectedMode;
        private bool _autoFadeFullscreen;
        private bool _use24HourClock;
        private bool _isPositionLocked;
        private bool _isExpandLocked;
        private bool _isLowMemoryMode;
        private bool _isDualActivityEnabled;
        private int _fileTrayAutoCloseSeconds = 30;
        private bool _persistFileTrayItems = true;
        private bool _autoCaptureScreenshots = true;
        private bool _autoCaptureCopiedFiles = false;
        private bool _autoRemoveFileOnDragOut = false;
        private bool _isSplitLyricsEnabled = true;
        private bool _isDownloadTrackerEnabled = true;
        private bool _autoAddDownloadToFileTray = false;
        private ThemePreset _selectedTheme;
        private string _selectedFontFamily = "Coolvetica";
        private bool _useSystemFont;
        private string _selectedSystemFont = "Segoe UI";
        private string _iCalFeedUrl = string.Empty;
        private int _calendarSyncIntervalMinutes = 30;
        private bool _autoSyncCalendarOnStartup = true;
        private string _calendarSyncStatusText = string.Empty;
        private bool _isSyncingCalendar;

        private string _googleClientId = string.Empty;
        private string _googleClientSecret = string.Empty;
        private bool _isGoogleCalendarEnabled;
        private bool _autoPushNewEventsToGoogle = true;
        private string _googleAuthStatusText = string.Empty;
        private bool _isConnectingGoogle;
        private bool _showCustomGoogleCredentials;

        private IdleWidgetType _selectedIdleWidget;
        private bool _isNotificationBannerEnabled;
        private readonly IWindowsNotificationService? _notificationService;
        private string _searchText = string.Empty;
        private string _customProcessInput = string.Empty;
        private string _statusMessage = string.Empty;

        public OverlayMode SelectedMode
        {
            get => _selectedMode;
            set
            {
                if (SetProperty(ref _selectedMode, value))
                {
                    OnPropertyChanged(nameof(IsAllApps));
                    OnPropertyChanged(nameof(IsWhitelist));
                    OnPropertyChanged(nameof(IsBlacklist));
                }
            }
        }

        public bool IsAllApps
        {
            get => SelectedMode == OverlayMode.AllApps;
            set { if (value) SelectedMode = OverlayMode.AllApps; }
        }

        public bool IsWhitelist
        {
            get => SelectedMode == OverlayMode.Whitelist;
            set { if (value) SelectedMode = OverlayMode.Whitelist; }
        }

        public bool IsBlacklist
        {
            get => SelectedMode == OverlayMode.Blacklist;
            set { if (value) SelectedMode = OverlayMode.Blacklist; }
        }

        public bool AutoFadeFullscreen
        {
            get => _autoFadeFullscreen;
            set => SetProperty(ref _autoFadeFullscreen, value);
        }

        public bool Use24HourClock
        {
            get => _use24HourClock;
            set
            {
                if (SetProperty(ref _use24HourClock, value))
                {
                    OnPropertyChanged(nameof(Use12HourClock));
                }
            }
        }

        public bool Use12HourClock
        {
            get => !_use24HourClock;
            set
            {
                if (value)
                {
                    Use24HourClock = false;
                }
            }
        }

        public bool IsPositionLocked
        {
            get => _isPositionLocked;
            set => SetProperty(ref _isPositionLocked, value);
        }

        public bool IsExpandLocked
        {
            get => _isExpandLocked;
            set => SetProperty(ref _isExpandLocked, value);
        }

        public bool IsLowMemoryMode
        {
            get => _isLowMemoryMode;
            set => SetProperty(ref _isLowMemoryMode, value);
        }

        public bool IsDualActivityEnabled
        {
            get => _isDualActivityEnabled;
            set => SetProperty(ref _isDualActivityEnabled, value);
        }

        public int FileTrayAutoCloseSeconds
        {
            get => _fileTrayAutoCloseSeconds;
            set
            {
                if (SetProperty(ref _fileTrayAutoCloseSeconds, value))
                {
                    OnPropertyChanged(nameof(IsFileTrayAutoCloseNever));
                    OnPropertyChanged(nameof(IsFileTrayAutoClose15s));
                    OnPropertyChanged(nameof(IsFileTrayAutoClose30s));
                    OnPropertyChanged(nameof(IsFileTrayAutoClose60s));
                }
            }
        }

        public bool IsFileTrayAutoCloseNever
        {
            get => FileTrayAutoCloseSeconds <= 0;
            set { if (value) FileTrayAutoCloseSeconds = 0; }
        }

        public bool IsFileTrayAutoClose15s
        {
            get => FileTrayAutoCloseSeconds == 15;
            set { if (value) FileTrayAutoCloseSeconds = 15; }
        }

        public bool IsFileTrayAutoClose30s
        {
            get => FileTrayAutoCloseSeconds == 30;
            set { if (value) FileTrayAutoCloseSeconds = 30; }
        }

        public bool IsFileTrayAutoClose60s
        {
            get => FileTrayAutoCloseSeconds == 60;
            set { if (value) FileTrayAutoCloseSeconds = 60; }
        }

        public bool PersistFileTrayItems
        {
            get => _persistFileTrayItems;
            set => SetProperty(ref _persistFileTrayItems, value);
        }

        public bool AutoCaptureScreenshots
        {
            get => _autoCaptureScreenshots;
            set => SetProperty(ref _autoCaptureScreenshots, value);
        }

        public bool AutoCaptureCopiedFiles
        {
            get => _autoCaptureCopiedFiles;
            set => SetProperty(ref _autoCaptureCopiedFiles, value);
        }

        public bool AutoRemoveFileOnDragOut
        {
            get => _autoRemoveFileOnDragOut;
            set => SetProperty(ref _autoRemoveFileOnDragOut, value);
        }

        public bool IsSplitLyricsEnabled
        {
            get => _isSplitLyricsEnabled;
            set => SetProperty(ref _isSplitLyricsEnabled, value);
        }

        public bool IsDownloadTrackerEnabled
        {
            get => _isDownloadTrackerEnabled;
            set => SetProperty(ref _isDownloadTrackerEnabled, value);
        }

        public bool AutoAddDownloadToFileTray
        {
            get => _autoAddDownloadToFileTray;
            set => SetProperty(ref _autoAddDownloadToFileTray, value);
        }

        public ThemePreset SelectedTheme
        {
            get => _selectedTheme;
            set
            {
                if (SetProperty(ref _selectedTheme, value))
                {
                    OnPropertyChanged(nameof(IsDarkObsidian));
                    OnPropertyChanged(nameof(IsAppleLight));
                    OnPropertyChanged(nameof(IsFrostedGlass));
                    OnPropertyChanged(nameof(IsPureGlass));

                    // Instant real-time theme preview
                    ThemeService.ApplyTheme(value);
                }
            }
        }

        public bool IsDarkObsidian
        {
            get => SelectedTheme == ThemePreset.DarkObsidian;
            set { if (value) SelectedTheme = ThemePreset.DarkObsidian; }
        }

        public bool IsAppleLight
        {
            get => SelectedTheme == ThemePreset.AppleLight;
            set { if (value) SelectedTheme = ThemePreset.AppleLight; }
        }

        public bool IsFrostedGlass
        {
            get => SelectedTheme == ThemePreset.FrostedGlass;
            set { if (value) SelectedTheme = ThemePreset.FrostedGlass; }
        }

        public bool IsPureGlass
        {
            get => SelectedTheme == ThemePreset.PureGlass;
            set { if (value) SelectedTheme = ThemePreset.PureGlass; }
        }

        public string SelectedFontFamily
        {
            get => _selectedFontFamily;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                if (SetProperty(ref _selectedFontFamily, value))
                {
                    OnPropertyChanged(nameof(IsCoolveticaFont));
                    OnPropertyChanged(nameof(IsSegoeUIFont));
                    OnPropertyChanged(nameof(IsBahnschriftFont));
                    OnPropertyChanged(nameof(IsCascadiaCodeFont));
                    OnPropertyChanged(nameof(IsCustomSystemFont));
                    OnPropertyChanged(nameof(FontPreviewFamily));
                    OnPropertyChanged(nameof(FontPreviewTitle));
                }
            }
        }

        public string SelectedSystemFont
        {
            get => _selectedSystemFont;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                if (SetProperty(ref _selectedSystemFont, value))
                {
                    if (UseSystemFont)
                    {
                        SelectedFontFamily = value;
                    }
                }
            }
        }

        public bool IsCoolveticaFont
        {
            get => !UseSystemFont && string.Equals(SelectedFontFamily, "Coolvetica", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                {
                    UseSystemFont = false;
                    SelectedFontFamily = "Coolvetica";
                }
            }
        }

        public bool IsSegoeUIFont
        {
            get => !UseSystemFont && string.Equals(SelectedFontFamily, "Segoe UI", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                {
                    UseSystemFont = false;
                    SelectedFontFamily = "Segoe UI";
                }
            }
        }

        public bool IsBahnschriftFont
        {
            get => !UseSystemFont && string.Equals(SelectedFontFamily, "Bahnschrift", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                {
                    UseSystemFont = false;
                    SelectedFontFamily = "Bahnschrift";
                }
            }
        }

        public bool IsCascadiaCodeFont
        {
            get => !UseSystemFont && string.Equals(SelectedFontFamily, "Cascadia Code", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                {
                    UseSystemFont = false;
                    SelectedFontFamily = "Cascadia Code";
                }
            }
        }

        public bool IsCustomSystemFont => UseSystemFont || (!IsCoolveticaFont && !IsSegoeUIFont && !IsBahnschriftFont && !IsCascadiaCodeFont);

        public bool UseCuratedFont
        {
            get => !_useSystemFont;
            set { UseSystemFont = !value; }
        }

        public bool UseSystemFont
        {
            get => _useSystemFont;
            set
            {
                if (SetProperty(ref _useSystemFont, value))
                {
                    OnPropertyChanged(nameof(UseCuratedFont));
                    OnPropertyChanged(nameof(IsCoolveticaFont));
                    OnPropertyChanged(nameof(IsSegoeUIFont));
                    OnPropertyChanged(nameof(IsBahnschriftFont));
                    OnPropertyChanged(nameof(IsCascadiaCodeFont));
                    OnPropertyChanged(nameof(IsCustomSystemFont));

                    if (_useSystemFont)
                    {
                        if (!string.IsNullOrWhiteSpace(_selectedSystemFont))
                        {
                            SelectedFontFamily = _selectedSystemFont;
                        }
                        else if (AvailableSystemFonts.Count > 0)
                        {
                            SelectedSystemFont = AvailableSystemFonts[0];
                        }
                    }
                    else
                    {
                        if (!FontService.CuratedFonts.Contains(_selectedFontFamily, StringComparer.OrdinalIgnoreCase))
                        {
                            SelectedFontFamily = "Coolvetica";
                        }
                    }
                }
            }
        }

        public string FontPreviewTitle => $"Pratinjau Font ({SelectedFontFamily}):";

        public System.Windows.Media.FontFamily FontPreviewFamily => FontService.GetFontFamily(SelectedFontFamily);

        public ObservableCollection<string> AvailableSystemFonts { get; } = new();

        public IdleWidgetType SelectedIdleWidget
        {
            get => _selectedIdleWidget;
            set
            {
                if (SetProperty(ref _selectedIdleWidget, value))
                {
                    OnPropertyChanged(nameof(IsIdleClock));
                    OnPropertyChanged(nameof(IsIdleSystem));
                    OnPropertyChanged(nameof(IsIdleWeather));
                    OnPropertyChanged(nameof(IsIdleCalendar));
                    OnPropertyChanged(nameof(IsIdleDownload));
                }
            }
        }

        public bool IsIdleClock
        {
            get => SelectedIdleWidget == IdleWidgetType.DigitalClock;
            set { if (value) SelectedIdleWidget = IdleWidgetType.DigitalClock; }
        }

        public bool IsIdleSystem
        {
            get => SelectedIdleWidget == IdleWidgetType.SystemPerformance;
            set { if (value) SelectedIdleWidget = IdleWidgetType.SystemPerformance; }
        }

        public bool IsIdleWeather
        {
            get => SelectedIdleWidget == IdleWidgetType.Weather;
            set { if (value) SelectedIdleWidget = IdleWidgetType.Weather; }
        }

        public bool IsIdleCalendar
        {
            get => SelectedIdleWidget == IdleWidgetType.CalendarDate;
            set { if (value) SelectedIdleWidget = IdleWidgetType.CalendarDate; }
        }

        public bool IsIdleDownload
        {
            get => SelectedIdleWidget == IdleWidgetType.DownloadTracker;
            set { if (value) SelectedIdleWidget = IdleWidgetType.DownloadTracker; }
        }

        public bool IsNotificationBannerEnabled
        {
            get => _isNotificationBannerEnabled;
            set => SetProperty(ref _isNotificationBannerEnabled, value);
        }

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                {
                    FilterApps();
                }
            }
        }

        public string CustomProcessInput
        {
            get => _customProcessInput;
            set => SetProperty(ref _customProcessInput, value);
        }

        public string ICalFeedUrl
        {
            get => _iCalFeedUrl;
            set => SetProperty(ref _iCalFeedUrl, value);
        }

        public int CalendarSyncIntervalMinutes
        {
            get => _calendarSyncIntervalMinutes;
            set => SetProperty(ref _calendarSyncIntervalMinutes, value);
        }

        public bool AutoSyncCalendarOnStartup
        {
            get => _autoSyncCalendarOnStartup;
            set => SetProperty(ref _autoSyncCalendarOnStartup, value);
        }

        public string CalendarSyncStatusText
        {
            get => _calendarSyncStatusText;
            set => SetProperty(ref _calendarSyncStatusText, value);
        }

        public bool IsSyncingCalendar
        {
            get => _isSyncingCalendar;
            set => SetProperty(ref _isSyncingCalendar, value);
        }

        public bool IsGoogleConnected => _googleAuthService.IsConnected;
        public string GoogleConnectedEmail => _googleAuthService.ConnectedEmail;

        public string GoogleClientId
        {
            get => _googleClientId;
            set => SetProperty(ref _googleClientId, value);
        }

        public string GoogleClientSecret
        {
            get => _googleClientSecret;
            set => SetProperty(ref _googleClientSecret, value);
        }

        public bool IsGoogleCalendarEnabled
        {
            get => _isGoogleCalendarEnabled;
            set => SetProperty(ref _isGoogleCalendarEnabled, value);
        }

        public bool AutoPushNewEventsToGoogle
        {
            get => _autoPushNewEventsToGoogle;
            set => SetProperty(ref _autoPushNewEventsToGoogle, value);
        }

        public string GoogleAuthStatusText
        {
            get => _googleAuthStatusText;
            set => SetProperty(ref _googleAuthStatusText, value);
        }

        public bool IsConnectingGoogle
        {
            get => _isConnectingGoogle;
            set => SetProperty(ref _isConnectingGoogle, value);
        }

        public bool ShowCustomGoogleCredentials
        {
            get => _showCustomGoogleCredentials;
            set => SetProperty(ref _showCustomGoogleCredentials, value);
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        public ObservableCollection<RunningAppInfo> DisplayedApps { get; } = new();
        private List<RunningAppInfo> _allApps = new();

        public ICommand RefreshCommand { get; }
        public ICommand AddCustomCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand TestNotificationCommand { get; }
        public ICommand OpenWindowsNotificationSettingsCommand { get; }
        public ICommand TestSyncCalendarCommand { get; }
        public ICommand ConnectGoogleCommand { get; }
        public ICommand DisconnectGoogleCommand { get; }
        public ICommand SyncGoogleCalendarCommand { get; }
        public ICommand ToggleCustomGoogleCredentialsCommand { get; }

        public event EventHandler? RequestClose;

        public SettingsViewModel(
            ISettingsService settingsService,
            IWindowsNotificationService? notificationService = null,
            IScheduleService? scheduleService = null,
            IGoogleCalendarAuthService? googleAuthService = null,
            IGoogleCalendarApiService? googleApiService = null)
        {
            _settingsService = settingsService;
            _notificationService = notificationService;
            _scheduleService = scheduleService;
            _googleAuthService = googleAuthService ?? new GoogleCalendarAuthService(_settingsService);
            _googleApiService = googleApiService ?? new GoogleCalendarApiService(_googleAuthService, _settingsService);

            _selectedMode = _settingsService.Settings.Mode;
            _autoFadeFullscreen = _settingsService.Settings.AutoFadeFullscreen;
            _use24HourClock = _settingsService.Settings.Use24HourClock;
            _isPositionLocked = _settingsService.Settings.IsPositionLocked;
            _isExpandLocked = _settingsService.Settings.IsExpandLocked;
            _isLowMemoryMode = _settingsService.Settings.IsLowMemoryMode;
            _isDualActivityEnabled = _settingsService.Settings.IsDualActivityEnabled;
            _fileTrayAutoCloseSeconds = _settingsService.Settings.FileTrayAutoCloseSeconds;
            _persistFileTrayItems = _settingsService.Settings.PersistFileTrayItems;
            _autoCaptureScreenshots = _settingsService.Settings.AutoCaptureScreenshots;
            _autoCaptureCopiedFiles = _settingsService.Settings.AutoCaptureCopiedFiles;
            _autoRemoveFileOnDragOut = _settingsService.Settings.AutoRemoveFileOnDragOut;
            _isSplitLyricsEnabled = _settingsService.Settings.IsSplitLyricsEnabled;
            _isDownloadTrackerEnabled = _settingsService.Settings.IsDownloadTrackerEnabled;
            _autoAddDownloadToFileTray = _settingsService.Settings.AutoAddDownloadToFileTray;
            _selectedIdleWidget = _settingsService.Settings.IdleWidget;
            _isNotificationBannerEnabled = _settingsService.Settings.IsNotificationBannerEnabled;
            _iCalFeedUrl = _settingsService.Settings.ICalFeedUrl ?? string.Empty;
            _calendarSyncIntervalMinutes = _settingsService.Settings.CalendarSyncIntervalMinutes > 0 ? _settingsService.Settings.CalendarSyncIntervalMinutes : 30;
            _autoSyncCalendarOnStartup = _settingsService.Settings.AutoSyncCalendarOnStartup;

            _googleClientId = _settingsService.Settings.GoogleClientId ?? string.Empty;
            _googleClientSecret = _settingsService.Settings.GoogleClientSecret ?? string.Empty;
            _isGoogleCalendarEnabled = _settingsService.Settings.IsGoogleCalendarEnabled;
            _autoPushNewEventsToGoogle = _settingsService.Settings.AutoPushNewEventsToGoogle;

            _googleAuthService.AuthStateChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(IsGoogleConnected));
                OnPropertyChanged(nameof(GoogleConnectedEmail));
            };

            if (_scheduleService != null && !string.IsNullOrEmpty(_scheduleService.LastSyncStatus))
            {
                _calendarSyncStatusText = _scheduleService.LastSyncStatus;
            }
            _selectedTheme = _settingsService.Settings.Theme;
            _selectedFontFamily = _settingsService.Settings.SelectedFontFamily ?? "Coolvetica";
            _useSystemFont = _settingsService.Settings.UseSystemFont;
            if (_useSystemFont)
            {
                _selectedSystemFont = _selectedFontFamily;
            }
            else if (!string.IsNullOrWhiteSpace(_settingsService.Settings.SelectedFontFamily) && !FontService.CuratedFonts.Contains(_settingsService.Settings.SelectedFontFamily, StringComparer.OrdinalIgnoreCase))
            {
                _selectedSystemFont = _settingsService.Settings.SelectedFontFamily;
            }

            RefreshCommand = new RelayCommand(LoadRunningApps);
            AddCustomCommand = new RelayCommand(AddCustomProcess);
            SaveCommand = new RelayCommand(SaveSettings);
            TestNotificationCommand = new RelayCommand(TriggerTestNotification);
            OpenWindowsNotificationSettingsCommand = new RelayCommand(OpenWindowsNotificationSettings);
            TestSyncCalendarCommand = new RelayCommand(async () =>
            {
                if (string.IsNullOrWhiteSpace(ICalFeedUrl))
                {
                    CalendarSyncStatusText = "⚠️ Masukkan URL iCal (.ics) terlebih dahulu.";
                    return;
                }

                IsSyncingCalendar = true;
                CalendarSyncStatusText = "⏳ Menghubungkan dan memuat event...";

                try
                {
                    var svc = _scheduleService ?? new ScheduleService();
                    bool success = await svc.SyncICalFeedAsync(ICalFeedUrl);
                    CalendarSyncStatusText = svc.LastSyncStatus ?? (success ? "✅ Sinkronisasi berhasil!" : "❌ Sinkronisasi gagal.");
                }
                catch (Exception ex)
                {
                    CalendarSyncStatusText = $"❌ Error: {ex.Message}";
                }
                finally
                {
                    IsSyncingCalendar = false;
                }
            });

            ConnectGoogleCommand = new RelayCommand(async () =>
            {
                if (string.IsNullOrWhiteSpace(GoogleClientId))
                {
                    GoogleAuthStatusText = "⚠️ Masukkan Google Client ID terlebih dahulu pada Pengaturan Kredensial.";
                    ShowCustomGoogleCredentials = true;
                    return;
                }

                IsConnectingGoogle = true;
                GoogleAuthStatusText = "⏳ Membuka browser untuk otorisasi Google Calendar...";

                try
                {
                    bool success = await _googleAuthService.LoginAsync(GoogleClientId, GoogleClientSecret);
                    if (success)
                    {
                        GoogleAuthStatusText = $"✅ Berhasil terhubung: {_googleAuthService.ConnectedEmail}!";
                        IsGoogleCalendarEnabled = true;
                        OnPropertyChanged(nameof(IsGoogleConnected));
                        OnPropertyChanged(nameof(GoogleConnectedEmail));
                        if (_scheduleService != null)
                        {
                            await _scheduleService.SyncGoogleCalendarAsync();
                        }
                    }
                    else
                    {
                        GoogleAuthStatusText = $"❌ {_googleAuthService.LastAuthError ?? "Gagal menghubungkan akun Google."}";
                    }
                }
                catch (Exception ex)
                {
                    GoogleAuthStatusText = $"❌ Error: {ex.Message}";
                }
                finally
                {
                    IsConnectingGoogle = false;
                }
            });

            DisconnectGoogleCommand = new RelayCommand(async () =>
            {
                await _googleAuthService.DisconnectAsync();
                IsGoogleCalendarEnabled = false;
                GoogleAuthStatusText = "Akun Google Calendar telah diputuskan.";
                OnPropertyChanged(nameof(IsGoogleConnected));
                OnPropertyChanged(nameof(GoogleConnectedEmail));
            });

            SyncGoogleCalendarCommand = new RelayCommand(async () =>
            {
                if (_scheduleService != null)
                {
                    IsSyncingCalendar = true;
                    GoogleAuthStatusText = "⏳ Menyinkronkan Google Calendar...";
                    try
                    {
                        bool success = await _scheduleService.SyncGoogleCalendarAsync();
                        GoogleAuthStatusText = _scheduleService.LastSyncStatus ?? (success ? "✅ Sinkronisasi berhasil!" : "❌ Gagal sync.");
                    }
                    finally
                    {
                        IsSyncingCalendar = false;
                    }
                }
            });

            ToggleCustomGoogleCredentialsCommand = new RelayCommand(() =>
            {
                ShowCustomGoogleCredentials = !ShowCustomGoogleCredentials;
            });

            LoadRunningApps();
            LoadSystemFontsAsync();
        }

        private async void LoadSystemFontsAsync()
        {
            var fonts = await FontService.GetAvailableSystemFontsAsync();
            AvailableSystemFonts.Clear();
            foreach (var f in fonts)
            {
                AvailableSystemFonts.Add(f);
            }

            if (UseSystemFont && !string.IsNullOrWhiteSpace(_selectedFontFamily))
            {
                _selectedSystemFont = _selectedFontFamily;
                OnPropertyChanged(nameof(SelectedSystemFont));
            }
            else if (string.IsNullOrWhiteSpace(_selectedSystemFont) && AvailableSystemFonts.Count > 0)
            {
                var defaultSys = AvailableSystemFonts.FirstOrDefault(f => f.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase)) ?? AvailableSystemFonts[0];
                _selectedSystemFont = defaultSys;
                OnPropertyChanged(nameof(SelectedSystemFont));
            }
        }

        private void TriggerTestNotification()
        {
            _notificationService?.PostNotification(
                "Discord",
                "Hanif Wijaya",
                "Halo! Ini adalah preview banner notifikasi Windows di Dynamic Island.");
            StatusMessage = "Notifikasi uji coba telah dikirim ke Dynamic Island!";
        }

        private void OpenWindowsNotificationSettings()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true });
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
                }
                catch { }
            }
        }

        public void LoadRunningApps()
        {
            var savedTargets = _settingsService.Settings.TargetProcesses;
            _allApps = ForegroundAppHelper.GetRunningDesktopApplications(savedTargets);
            FilterApps();
            StatusMessage = $"Loaded {_allApps.Count} active applications.";
        }

        private void FilterApps()
        {
            DisplayedApps.Clear();
            string query = _searchText.Trim().ToLowerInvariant();

            var filtered = string.IsNullOrEmpty(query)
                ? _allApps
                : _allApps.Where(a => a.ProcessName.Contains(query) || a.WindowTitle.ToLowerInvariant().Contains(query));

            foreach (var app in filtered)
            {
                DisplayedApps.Add(app);
            }
        }

        private void AddCustomProcess()
        {
            string name = CustomProcessInput.Trim().ToLowerInvariant();
            if (name.EndsWith(".exe"))
            {
                name = name.Substring(0, name.Length - 4);
            }

            if (string.IsNullOrWhiteSpace(name)) return;

            var existing = _allApps.FirstOrDefault(a => a.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                existing.IsSelected = true;
            }
            else
            {
                var newApp = new RunningAppInfo
                {
                    ProcessName = name,
                    WindowTitle = "Custom Process",
                    IsSelected = true
                };
                _allApps.Insert(0, newApp);
            }

            CustomProcessInput = string.Empty;
            FilterApps();
            StatusMessage = $"Added '{name}' to list.";
        }

        public void SaveSettings()
        {
            var selectedProcessNames = _allApps
                .Where(a => a.IsSelected)
                .Select(a => a.ProcessName.ToLowerInvariant().Trim())
                .Distinct()
                .ToList();

            var newSettings = new AppSettings
            {
                Mode = SelectedMode,
                TargetProcesses = selectedProcessNames,
                AutoFadeFullscreen = AutoFadeFullscreen,
                Use24HourClock = Use24HourClock,
                IsPositionLocked = IsPositionLocked,
                IsExpandLocked = IsExpandLocked,
                IsLowMemoryMode = IsLowMemoryMode,
                IsDualActivityEnabled = IsDualActivityEnabled,
                FileTrayAutoCloseSeconds = FileTrayAutoCloseSeconds,
                PersistFileTrayItems = PersistFileTrayItems,
                AutoCaptureScreenshots = AutoCaptureScreenshots,
                AutoCaptureCopiedFiles = AutoCaptureCopiedFiles,
                AutoRemoveFileOnDragOut = AutoRemoveFileOnDragOut,
                IsSplitLyricsEnabled = IsSplitLyricsEnabled,
                IsDownloadTrackerEnabled = IsDownloadTrackerEnabled,
                AutoAddDownloadToFileTray = AutoAddDownloadToFileTray,
                DownloadAutoDismissSeconds = _settingsService.Settings.DownloadAutoDismissSeconds,
                WatchedDownloadFolders = _settingsService.Settings.WatchedDownloadFolders,
                IdleWidget = SelectedIdleWidget,
                IsNotificationBannerEnabled = IsNotificationBannerEnabled,
                Theme = SelectedTheme,
                SelectedFontFamily = SelectedFontFamily,
                UseSystemFont = UseSystemFont,
                ICalFeedUrl = ICalFeedUrl,
                CalendarSyncIntervalMinutes = CalendarSyncIntervalMinutes,
                AutoSyncCalendarOnStartup = AutoSyncCalendarOnStartup,
                GoogleClientId = GoogleClientId?.Trim() ?? string.Empty,
                GoogleClientSecret = GoogleClientSecret?.Trim() ?? string.Empty,
                IsGoogleCalendarEnabled = IsGoogleCalendarEnabled,
                AutoPushNewEventsToGoogle = AutoPushNewEventsToGoogle,
                GoogleRefreshTokenEncrypted = _settingsService.Settings.GoogleRefreshTokenEncrypted,
                GoogleConnectedEmail = _settingsService.Settings.GoogleConnectedEmail,
                GoogleCalendarId = _settingsService.Settings.GoogleCalendarId
            };

            _settingsService.Save(newSettings);

            // Apply selected font globally to the application upon saving
            FontService.ApplyFont(SelectedFontFamily);

            StatusMessage = "Settings saved successfully!";
            RequestClose?.Invoke(this, EventArgs.Empty);
        }
    }
}
