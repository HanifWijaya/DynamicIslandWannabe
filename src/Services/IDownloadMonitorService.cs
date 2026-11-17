using System;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IDownloadMonitorService : IDisposable
    {
        event EventHandler<DownloadItem>? DownloadStarted;
        event EventHandler<DownloadItem>? DownloadUpdated;
        event EventHandler<DownloadItem>? DownloadCompleted;
        event EventHandler<DownloadItem>? DownloadCancelled;

        DownloadItem? ActiveDownload { get; }
        bool HasActiveDownload { get; }

        void Start();
        void Stop();
        void Refresh();
        void OpenDownloadedFile(DownloadItem item);
    }
}
