using System;
using System.Windows.Media;

namespace DynamicIsland.Models
{
    public class DownloadItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string FileName { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string TempFilePath { get; set; } = string.Empty;
        public string? BannerImagePath { get; set; }
        public ImageSource? BannerImage { get; set; }
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; } = -1;
        public double TransferSpeedBytesPerSec { get; set; }
        public string SpeedText { get; set; } = "0 KB/s";
        public double ProgressPercentage { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsIndeterminate => TotalBytes <= 0;
        public string SourceApp { get; set; } = "Browser";
        public DateTime StartTime { get; set; } = DateTime.Now;
        public DateTime? CompletedTime { get; set; }

        public string FormattedSizeProgress
        {
            get
            {
                string received = FormatBytes(BytesReceived);
                if (TotalBytes > 0)
                {
                    string total = FormatBytes(TotalBytes);
                    return $"{received} / {total}";
                }
                return received;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec < 1024) return $"{bytesPerSec:F0} B/s";
            if (bytesPerSec < 1024 * 1024) return $"{bytesPerSec / 1024.0:F1} KB/s";
            return $"{bytesPerSec / (1024.0 * 1024.0):F1} MB/s";
        }
    }
}
