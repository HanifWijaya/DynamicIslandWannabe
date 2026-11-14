using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace DynamicIsland.Models
{
    public class FileTrayItem : INotifyPropertyChanged
    {
        private string _filePath = string.Empty;
        private string _fileName = string.Empty;
        private string _extension = string.Empty;
        private long _fileSizeBytes;
        private string _formattedSize = string.Empty;
        private bool _isDirectory;
        private bool _isImage;
        private ImageSource? _thumbnailOrIcon;

        public string Id { get; } = Guid.NewGuid().ToString("N");

        public string FilePath
        {
            get => _filePath;
            set => SetProperty(ref _filePath, value);
        }

        public string FileName
        {
            get => _fileName;
            set => SetProperty(ref _fileName, value);
        }

        public string Extension
        {
            get => _extension;
            set => SetProperty(ref _extension, value);
        }

        public long FileSizeBytes
        {
            get => _fileSizeBytes;
            set => SetProperty(ref _fileSizeBytes, value);
        }

        public string FormattedSize
        {
            get => _formattedSize;
            set => SetProperty(ref _formattedSize, value);
        }

        public bool IsDirectory
        {
            get => _isDirectory;
            set => SetProperty(ref _isDirectory, value);
        }

        public bool IsImage
        {
            get => _isImage;
            set => SetProperty(ref _isImage, value);
        }

        public ImageSource? ThumbnailOrIcon
        {
            get => _thumbnailOrIcon;
            set => SetProperty(ref _thumbnailOrIcon, value);
        }

        public DateTime DateAdded { get; set; } = DateTime.Now;

        public static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
            return $"{bytes / (1024.0 * 1024.0 * 1024.0):F1} GB";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? name = null)
        {
            if (!Equals(storage, value))
            {
                storage = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                return true;
            }
            return false;
        }
    }
}
