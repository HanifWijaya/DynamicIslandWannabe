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

        Task AddFilesAsync(string[] paths);
        void RemoveFile(FileTrayItem item);
        void ClearAll();
        void OpenFile(FileTrayItem item);
        void ShowInExplorer(FileTrayItem item);
    }
}
