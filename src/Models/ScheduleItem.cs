using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DynamicIsland.Models
{
    public class ScheduleItem : INotifyPropertyChanged
    {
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

        public string Id
        {
            get => _id;
            set => SetProperty(ref _id, value);
        }

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public string Description
        {
            get => _description;
            set => SetProperty(ref _description, value);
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

        public string FormattedTimeRange
        {
            get
            {
                if (EndTime.HasValue)
                {
                    return $"{StartTime:HH:mm} - {EndTime.Value:HH:mm}";
                }
                return StartTime.ToString("HH:mm");
            }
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
