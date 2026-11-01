using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace DynamicIsland.Models
{
    public class ScheduleItem : INotifyPropertyChanged
    {
        private static readonly Regex MeetingUrlRegex = new(
            @"(https?://(?:[a-zA-Z0-9\-]+\.)?(?:meet\.google\.com|zoom\.us|teams\.microsoft\.com|teams\.live\.com|webex\.com|discord\.gg|chime\.aws)/[^\s""'<>\)]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private string _id = Guid.NewGuid().ToString("N");
        private string _title = string.Empty;
        private string _description = string.Empty;
        private DateTime _startTime = DateTime.Now;
        private DateTime? _endTime;
        private bool _isCompleted;
        private string _category = "General";
        private string _colorHex = "#0A84FF";
        private bool _isExternal;
        private bool _hasReminded;
        private DateTime? _snoozedUntil;
        private string _location = string.Empty;
        private string _cloudSource = string.Empty;
        private string _uid = string.Empty;
        private string? _googleEventId;
        private bool _isSyncedToGoogle;

        public string Id
        {
            get => _id;
            set => SetProperty(ref _id, value);
        }

        public string Title
        {
            get => _title;
            set
            {
                if (SetProperty(ref _title, value))
                {
                    OnPropertyChanged(nameof(MeetingUrl));
                    OnPropertyChanged(nameof(HasMeetingUrl));
                }
            }
        }

        public string Description
        {
            get => _description;
            set
            {
                if (SetProperty(ref _description, value))
                {
                    OnPropertyChanged(nameof(MeetingUrl));
                    OnPropertyChanged(nameof(HasMeetingUrl));
                }
            }
        }

        public DateTime StartTime
        {
            get => _startTime;
            set
            {
                if (SetProperty(ref _startTime, value))
                {
                    OnPropertyChanged(nameof(FormattedTimeRange));
                    OnPropertyChanged(nameof(IsToday));
                    OnPropertyChanged(nameof(IsOverdue));
                }
            }
        }

        public DateTime? EndTime
        {
            get => _endTime;
            set
            {
                if (SetProperty(ref _endTime, value))
                {
                    OnPropertyChanged(nameof(FormattedTimeRange));
                    OnPropertyChanged(nameof(IsOverdue));
                }
            }
        }

        public bool IsCompleted
        {
            get => _isCompleted;
            set
            {
                if (SetProperty(ref _isCompleted, value))
                {
                    OnPropertyChanged(nameof(IsOverdue));
                }
            }
        }

        public string Category
        {
            get => _category;
            set => SetProperty(ref _category, value);
        }

        public string ColorHex
        {
            get => _colorHex;
            set => SetProperty(ref _colorHex, value);
        }

        public bool IsExternal
        {
            get => _isExternal;
            set => SetProperty(ref _isExternal, value);
        }

        public bool HasReminded
        {
            get => _hasReminded;
            set => SetProperty(ref _hasReminded, value);
        }

        public DateTime? SnoozedUntil
        {
            get => _snoozedUntil;
            set => SetProperty(ref _snoozedUntil, value);
        }

        public string Location
        {
            get => _location;
            set
            {
                if (SetProperty(ref _location, value))
                {
                    OnPropertyChanged(nameof(HasLocation));
                    OnPropertyChanged(nameof(MeetingUrl));
                    OnPropertyChanged(nameof(HasMeetingUrl));
                }
            }
        }

        public bool HasLocation => !string.IsNullOrWhiteSpace(_location);

        public string? MeetingUrl
        {
            get
            {
                // 1. Check if location has meeting link or is valid URL
                if (!string.IsNullOrWhiteSpace(_location))
                {
                    var matchLoc = MeetingUrlRegex.Match(_location);
                    if (matchLoc.Success) return matchLoc.Value;

                    if (Uri.TryCreate(_location.Trim(), UriKind.Absolute, out var uriLoc) &&
                        (uriLoc.Scheme == Uri.UriSchemeHttp || uriLoc.Scheme == Uri.UriSchemeHttps))
                    {
                        return uriLoc.ToString();
                    }
                }

                // 2. Check description for meeting links
                if (!string.IsNullOrWhiteSpace(_description))
                {
                    var matchDesc = MeetingUrlRegex.Match(_description);
                    if (matchDesc.Success) return matchDesc.Value;
                }

                // 3. Check title
                if (!string.IsNullOrWhiteSpace(_title))
                {
                    var matchTitle = MeetingUrlRegex.Match(_title);
                    if (matchTitle.Success) return matchTitle.Value;
                }

                return null;
            }
        }

        public bool HasMeetingUrl => !string.IsNullOrEmpty(MeetingUrl);

        public bool IsHappeningNow => !IsCompleted && DateTime.Now >= StartTime && DateTime.Now <= (EndTime ?? StartTime.AddMinutes(30));

        public string CloudSource
        {
            get => _cloudSource;
            set => SetProperty(ref _cloudSource, value);
        }

        public string Uid
        {
            get => _uid;
            set => SetProperty(ref _uid, value);
        }

        public string? GoogleEventId
        {
            get => _googleEventId;
            set
            {
                if (SetProperty(ref _googleEventId, value))
                {
                    OnPropertyChanged(nameof(HasGoogleSync));
                }
            }
        }

        public bool IsSyncedToGoogle
        {
            get => _isSyncedToGoogle;
            set
            {
                if (SetProperty(ref _isSyncedToGoogle, value))
                {
                    OnPropertyChanged(nameof(HasGoogleSync));
                }
            }
        }

        public bool HasGoogleSync => !string.IsNullOrEmpty(_googleEventId) || _isSyncedToGoogle;

        public bool IsReadOnly => IsExternal;

        public static bool Use24HourFormat { get; set; } = true;

        public string FormattedTimeRange
        {
            get
            {
                string format = Use24HourFormat ? "HH:mm" : "h:mm tt";
                if (EndTime.HasValue)
                {
                    return $"{StartTime.ToString(format)} - {EndTime.Value.ToString(format)}";
                }
                return StartTime.ToString(format);
            }
        }

        public void RefreshTimeFormat()
        {
            OnPropertyChanged(nameof(FormattedTimeRange));
        }

        public bool IsToday => StartTime.Date == DateTime.Today;

        public bool IsOverdue => !IsCompleted && DateTime.Now > (EndTime ?? StartTime.AddMinutes(30));

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
        {
            if (Equals(storage, value))
                return false;

            storage = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
