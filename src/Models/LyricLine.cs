using System;
using DynamicIsland.ViewModels;

namespace DynamicIsland.Models
{
    public class LyricLine : ViewModelBase
    {
        private bool _isActive;

        public TimeSpan Timestamp { get; init; }
        public string Text { get; init; } = string.Empty;

        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }

        public LyricLine(TimeSpan timestamp, string text)
        {
            Timestamp = timestamp;
            Text = text;
        }
    }
}
