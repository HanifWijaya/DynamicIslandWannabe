using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IFileTrayService
    {
        ObservableCollection<FileTrayItem> StagedFiles { get; }
        int Count { get; }
        bool HasFiles { get; }
        event EventHandler? StagedFilesChanged;
        ISettingsService? SettingsService { get; set; }

        bool CanHandleDropData(System.Windows.IDataObject? data);
        Task AddFilesAsync(string[] paths);
        Task ProcessDropDataAsync(System.Windows.IDataObject dataObject);
        Task ProcessExtractedPackageAsync(ExtractedDropPackage package);
        Task AddBitmapAsync(System.Windows.Media.Imaging.BitmapSource bitmap, string? preferredName = null);
        Task AddUrlAsync(string url);
        Task PasteFromClipboardAsync();
        void RemoveFile(FileTrayItem item);
        void ClearAll();
        void OpenFile(FileTrayItem item);
        void ShowInExplorer(FileTrayItem item);
        Task<string?> CompressToZipAsync(FileTrayItem item);
        void CopyFileToClipboard(FileTrayItem item);
        Task LoadPersistentStateAsync();
        Task SavePersistentStateAsync();
    }
}
