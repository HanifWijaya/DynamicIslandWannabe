using System;
using System.Windows.Media;

namespace DynamicIsland.Models
{
    public class WindowsNotification
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string AppName { get; set; } = "Windows";
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public string TimeAgoText => "Baru saja";
        public string TimestampText => TimeAgoText;
        public Geometry? IconGeometry { get; set; }
        public Brush? AccentBrush { get; set; }
        public string FormattedHeader => string.IsNullOrWhiteSpace(AppName) ? Title : $"{AppName} • {Title}";
    }
}
