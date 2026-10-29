using System;
using System.IO;
using System.Windows.Media;

namespace DynamicIsland.Models
{
    public class FileTrayItem
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string FilePath { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Extension { get; set; } = string.Empty;
        public long FileSizeBytes { get; set; }
        public string FormattedSize { get; set; } = string.Empty;
        public bool IsDirectory { get; set; }
        public bool IsImage { get; set; }
        public ImageSource? ThumbnailOrIcon { get; set; }
        public DateTime DateAdded { get; set; } = DateTime.Now;

        public static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
        }
    }
}
