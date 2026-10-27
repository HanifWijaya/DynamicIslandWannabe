using System;
using System.Collections.ObjectModel;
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
        private OverlayMode _selectedMode;
        private bool _autoFadeFullscreen;
        private bool _use24HourClock;
        private bool _isPositionLocked;
        private bool _isExpandLocked;
        private bool _isLowMemoryMode;
        private bool _isDualActivityEnabled;
        private ThemePreset _selectedTheme;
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
            set => SetProperty(ref _use24HourClock, value);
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

        public event EventHandler? RequestClose;

        public SettingsViewModel(ISettingsService settingsService, IWindowsNotificationService? notificationService = null)
        {
            _settingsService = settingsService;
            _notificationService = notificationService;
            _selectedMode = _settingsService.Settings.Mode;
            _autoFadeFullscreen = _settingsService.Settings.AutoFadeFullscreen;
            _use24HourClock = _settingsService.Settings.Use24HourClock;
            _isPositionLocked = _settingsService.Settings.IsPositionLocked;
            _isExpandLocked = _settingsService.Settings.IsExpandLocked;
            _isLowMemoryMode = _settingsService.Settings.IsLowMemoryMode;
            _isDualActivityEnabled = _settingsService.Settings.IsDualActivityEnabled;
            _selectedIdleWidget = _settingsService.Settings.IdleWidget;
            _isNotificationBannerEnabled = _settingsService.Settings.IsNotificationBannerEnabled;
            _selectedTheme = _settingsService.Settings.Theme;

            RefreshCommand = new RelayCommand(LoadRunningApps);
            AddCustomCommand = new RelayCommand(AddCustomProcess);
            SaveCommand = new RelayCommand(SaveSettings);
            TestNotificationCommand = new RelayCommand(TriggerTestNotification);

            LoadRunningApps();
        }

        private void TriggerTestNotification()
        {
            _notificationService?.PostNotification(
                "Discord",
                "Hanif Wijaya",
                "Halo! Ini adalah preview banner notifikasi Windows di Dynamic Island.");
            StatusMessage = "Notifikasi uji coba telah dikirim ke Dynamic Island!";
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
                IdleWidget = SelectedIdleWidget,
                IsNotificationBannerEnabled = IsNotificationBannerEnabled,
                Theme = SelectedTheme
            };

            _settingsService.Save(newSettings);
            StatusMessage = "Settings saved successfully!";
            RequestClose?.Invoke(this, EventArgs.Empty);
        }
    }
}
