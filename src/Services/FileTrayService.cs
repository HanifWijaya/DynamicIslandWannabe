using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class FileTrayService : IFileTrayService
    {
        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(
            string pszPath,
            uint dwFileAttributes,
            ref SHFILEINFO psfi,
            uint cbFileInfo,
            uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".ico"
        };

        public ObservableCollection<FileTrayItem> StagedFiles { get; } = new();

        public int Count => StagedFiles.Count;
        public bool HasFiles => StagedFiles.Count > 0;

        public event EventHandler? StagedFilesChanged;

        private static void RunOnUI(Action action)
        {
            if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(action);
            }
            else
            {
                action();
            }
        }

        public async Task AddFilesAsync(string[] paths)
        {
            if (paths == null || paths.Length == 0) return;

            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;

                try
                {
                    bool isDir = Directory.Exists(path);
                    bool isFile = File.Exists(path);
                    if (!isDir && !isFile) continue;

                    // If already present, remove old entry and re-add at front
                    RunOnUI(() =>
                    {
                        var existing = StagedFiles.FirstOrDefault(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase));
                        if (existing != null)
                        {
                            StagedFiles.Remove(existing);
                        }
                    });

                    string name = isDir ? Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : Path.GetFileName(path);
                    if (string.IsNullOrWhiteSpace(name)) name = path;

                    string ext = isDir ? "" : Path.GetExtension(path);
                    long sizeBytes = 0;
                    if (isFile)
                    {
                        try { sizeBytes = new FileInfo(path).Length; } catch { }
                    }

                    bool isImage = !isDir && ImageExtensions.Contains(ext);

                    var item = new FileTrayItem
                    {
                        FilePath = path,
                        FileName = name,
                        Extension = ext,
                        FileSizeBytes = sizeBytes,
                        FormattedSize = isDir ? "Folder" : FileTrayItem.FormatFileSize(sizeBytes),
                        IsDirectory = isDir,
                        IsImage = isImage
                    };

                    // Load icon / thumbnail asynchronously
                    item.ThumbnailOrIcon = await Task.Run(() => LoadPreviewOrIcon(path, isDir, isImage));

                    RunOnUI(() =>
                    {
                        StagedFiles.Insert(0, item);
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error adding file {path}: {ex.Message}");
                }
            }

            RunOnUI(() =>
            {
                StagedFilesChanged?.Invoke(this, EventArgs.Empty);
            });
        }

        private static BitmapSource? LoadPreviewOrIcon(string path, bool isDir, bool isImage)
        {
            if (isImage)
            {
                try
                {
                    // Zero-lock thumbnail loading: copy into memory stream immediately so file is never locked
                    byte[] bytes;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        bytes = new byte[fs.Length];
                        int read = 0;
                        while (read < bytes.Length)
                        {
                            int r = fs.Read(bytes, read, bytes.Length - read);
                            if (r <= 0) break;
                            read += r;
                        }
                    }

                    using var ms = new MemoryStream(bytes);
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.StreamSource = ms;
                    bmp.DecodePixelWidth = 140; // Lean memory footprint
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
                catch
                {
                    // Fall back to shell icon if image decode fails
                }
            }

            return GetShellIcon(path, isDir);
        }

        private static BitmapSource? GetShellIcon(string path, bool isDir)
        {
            try
            {
                var shinfo = new SHFILEINFO();
                uint flags = SHGFI_ICON | SHGFI_LARGEICON;

                IntPtr res = SHGetFileInfo(path, isDir ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL, ref shinfo, (uint)Marshal.SizeOf(shinfo), flags);
                if (res != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        var src = Imaging.CreateBitmapSourceFromHIcon(
                            shinfo.hIcon,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                    finally
                    {
                        DestroyIcon(shinfo.hIcon);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] GetShellIcon error: {ex.Message}");
            }

            return null;
        }

        public void RemoveFile(FileTrayItem item)
        {
            RunOnUI(() =>
            {
                if (item != null && StagedFiles.Remove(item))
                {
                    StagedFilesChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void ClearAll()
        {
            RunOnUI(() =>
            {
                if (StagedFiles.Count > 0)
                {
                    StagedFiles.Clear();
                    StagedFilesChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void OpenFile(FileTrayItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = item.FilePath,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] OpenFile error: {ex.Message}");
            }
        }

        public void ShowInExplorer(FileTrayItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;

            try
            {
                Process.Start("explorer.exe", $"/select,\"{item.FilePath}\"");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] ShowInExplorer error: {ex.Message}");
            }
        }
    }
}
