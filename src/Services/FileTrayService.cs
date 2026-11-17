using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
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

        private static readonly string AppDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland");
        private static readonly string PersistentShelfDir = Path.Combine(AppDataDir, "FileShelf");
        private static readonly string ShelfMetadataPath = Path.Combine(AppDataDir, "fileshelf.json");
        private static readonly string TempDownloadDir = Path.Combine(Path.GetTempPath(), "DynamicIsland", "StagedDownloads");

        public IClipboardWatcherService? ClipboardWatcherService { get; set; }

        private ISettingsService? _settingsService;
        public ISettingsService? SettingsService
        {
            get => _settingsService;
            set
            {
                if (_settingsService != null)
                {
                    _settingsService.SettingsChanged -= OnSettingsChanged;
                }
                _settingsService = value;
                if (_settingsService != null)
                {
                    _settingsService.SettingsChanged += OnSettingsChanged;
                }
            }
        }

        private void OnSettingsChanged(object? sender, AppSettings e)
        {
            if (!e.PersistFileTrayItems)
            {
                try
                {
                    if (File.Exists(ShelfMetadataPath))
                    {
                        File.Delete(ShelfMetadataPath);
                    }
                }
                catch { }
            }
            else
            {
                QueueSavePersistentState();
            }
        }

        private string GetStorageDir()
        {
            bool persist = _settingsService?.Settings?.PersistFileTrayItems ?? true;
            string dir = persist ? PersistentShelfDir : TempDownloadDir;
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        private static bool IsInternalShelfFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                string shelfDir = Path.GetFullPath(PersistentShelfDir);
                string tempDir = Path.GetFullPath(TempDownloadDir);
                return fullPath.StartsWith(shelfDir, StringComparison.OrdinalIgnoreCase) ||
                       fullPath.StartsWith(tempDir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private readonly SemaphoreSlim _saveLock = new(1, 1);
        private CancellationTokenSource? _saveCts;

        private void QueueSavePersistentState()
        {
            if (_settingsService?.Settings?.PersistFileTrayItems == false) return;

            _saveCts?.Cancel();
            _saveCts = new CancellationTokenSource();
            var token = _saveCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300, token);
                    if (token.IsCancellationRequested) return;
                    await SavePersistentStateAsync();
                }
                catch (TaskCanceledException) { }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Debounced save error: {ex.Message}");
                }
            });
        }

        public async Task SavePersistentStateAsync()
        {
            if (_settingsService?.Settings?.PersistFileTrayItems == false)
            {
                try
                {
                    if (File.Exists(ShelfMetadataPath))
                    {
                        File.Delete(ShelfMetadataPath);
                    }
                }
                catch { }
                return;
            }

            await _saveLock.WaitAsync();
            try
            {
                List<string> paths = new();
                RunOnUI(() =>
                {
                    paths = StagedFiles.Select(f => f.FilePath).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
                });

                Directory.CreateDirectory(AppDataDir);
                string json = JsonSerializer.Serialize(paths, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(ShelfMetadataPath, json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] SavePersistentStateAsync error: {ex.Message}");
            }
            finally
            {
                _saveLock.Release();
            }
        }

        public async Task LoadPersistentStateAsync()
        {
            if (_settingsService?.Settings?.PersistFileTrayItems == false)
            {
                return;
            }

            if (!File.Exists(ShelfMetadataPath))
            {
                return;
            }

            try
            {
                string json = await File.ReadAllTextAsync(ShelfMetadataPath);
                if (string.IsNullOrWhiteSpace(json)) return;

                var paths = JsonSerializer.Deserialize<List<string>>(json);
                if (paths == null || paths.Count == 0) return;

                var loadedItems = new List<FileTrayItem>();
                foreach (var path in paths)
                {
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    if (!File.Exists(path) && !Directory.Exists(path)) continue;

                    var item = await CreateTrayItemAsync(path);
                    if (item != null)
                    {
                        loadedItems.Add(item);
                    }
                }

                RunOnUI(() =>
                {
                    StagedFiles.Clear();
                    foreach (var item in loadedItems)
                    {
                        StagedFiles.Add(item);
                    }
                    StagedFilesChanged?.Invoke(this, EventArgs.Empty);
                });

                CleanOrphanedStorageFiles(loadedItems.Select(i => i.FilePath));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] LoadPersistentStateAsync error: {ex.Message}");
            }
        }

        private static void CleanOrphanedStorageFiles(IEnumerable<string> activeFilePaths)
        {
            try
            {
                if (!Directory.Exists(PersistentShelfDir)) return;

                var activeSet = new HashSet<string>(activeFilePaths, StringComparer.OrdinalIgnoreCase);
                var dirInfo = new DirectoryInfo(PersistentShelfDir);
                foreach (var file in dirInfo.GetFiles())
                {
                    if (!activeSet.Contains(file.FullName))
                    {
                        try { file.Delete(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] CleanOrphanedStorageFiles error: {ex.Message}");
            }
        }

        private static async Task<FileTrayItem?> CreateTrayItemAsync(string path)
        {
            try
            {
                bool isDir = Directory.Exists(path);
                bool isFile = File.Exists(path);
                if (!isDir && !isFile) return null;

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

                item.ThumbnailOrIcon = await Task.Run(() => LoadPreviewOrIcon(path, isDir, isImage));
                return item;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] Error creating tray item for {path}: {ex.Message}");
                return null;
            }
        }

        private readonly SemaphoreSlim _dropLock = new(1, 1);
        private DateTime _lastDropTime = DateTime.MinValue;
        private string _lastDropSignature = string.Empty;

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
                    // If already present, remove old entry and re-add at front
                    RunOnUI(() =>
                    {
                        var existing = StagedFiles.FirstOrDefault(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase));
                        if (existing != null)
                        {
                            StagedFiles.Remove(existing);
                        }
                    });

                    var item = await CreateTrayItemAsync(path);
                    if (item != null)
                    {
                        RunOnUI(() =>
                        {
                            StagedFiles.Insert(0, item);
                        });
                    }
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

            QueueSavePersistentState();
        }

        private static readonly HttpClient SharedHttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(25)
        };

        private static string? GetStringFromData(IDataObject dataObject, string format)
        {
            try
            {
                if (!dataObject.GetDataPresent(format)) return null;
                var obj = dataObject.GetData(format);
                if (obj is string s && !string.IsNullOrWhiteSpace(s)) return s;
                if (obj is MemoryStream ms)
                {
                    byte[] bytes = ms.ToArray();
                    if (bytes.Length == 0) return null;
                    // First try UTF-8
                    string text = System.Text.Encoding.UTF8.GetString(bytes).Trim('\0', ' ', '\r', '\n');
                    if (string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                    {
                        text = System.Text.Encoding.Unicode.GetString(bytes).Trim('\0', ' ', '\r', '\n');
                    }
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }
                if (obj is byte[] bytesArr && bytesArr.Length > 0)
                {
                    string text = System.Text.Encoding.UTF8.GetString(bytesArr).Trim('\0', ' ', '\r', '\n');
                    if (string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                    {
                        text = System.Text.Encoding.Unicode.GetString(bytesArr).Trim('\0', ' ', '\r', '\n');
                    }
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }
            }
            catch { }
            return null;
        }

        public bool CanHandleDropData(IDataObject? data)
        {
            return IsSupportedDropData(data);
        }

        public static bool IsSupportedDropData(IDataObject? data)
        {
            if (data == null) return false;
            if (data.GetDataPresent(DataFormats.FileDrop)) return true;
            if (data.GetDataPresent("FileContents") || data.GetDataPresent("FileGroupDescriptorW")) return true;
            if (data.GetDataPresent("PNG") || data.GetDataPresent("image/png")) return true;
            if (data.GetDataPresent(DataFormats.Bitmap) || 
                data.GetDataPresent("DeviceIndependentBitmap") || 
                data.GetDataPresent("DeviceIndependentBitmapV5")) return true;
            if (data.GetDataPresent("UniformResourceLocator") || 
                data.GetDataPresent("UniformResourceLocatorW") || 
                data.GetDataPresent("text/uri-list")) return true;

            string? html = GetStringFromData(data, DataFormats.Html) ?? GetStringFromData(data, "text/html");
            if (!string.IsNullOrWhiteSpace(html) && Regex.IsMatch(html, @"<img\s+[^>]*src\s*=", RegexOptions.IgnoreCase))
            {
                return true;
            }

            string? text = GetStringFromData(data, DataFormats.UnicodeText) ?? GetStringFromData(data, DataFormats.Text);
            if (!string.IsNullOrWhiteSpace(text))
            {
                text = text.Trim();
                if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetDropDataSignature(IDataObject dataObject)
        {
            try
            {
                if (dataObject.GetDataPresent(DataFormats.FileDrop))
                {
                    if (dataObject.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                        return "files:" + string.Join(";", files);
                }
                if (dataObject.GetDataPresent("PNG") || dataObject.GetDataPresent("image/png"))
                {
                    if ((dataObject.GetData("PNG") ?? dataObject.GetData("image/png")) is MemoryStream ms)
                        return "png:" + ms.Length;
                }
                if (dataObject.GetDataPresent("FileContents"))
                {
                    if (dataObject.GetData("FileContents") is MemoryStream ms)
                        return "filecontents:" + ms.Length;
                }
                if (dataObject.GetDataPresent(DataFormats.Bitmap))
                {
                    if (dataObject.GetData(DataFormats.Bitmap) is BitmapSource bmp)
                        return $"bmp:{bmp.PixelWidth}x{bmp.PixelHeight}";
                }
                if (dataObject.GetDataPresent(DataFormats.UnicodeText))
                {
                    if (dataObject.GetData(DataFormats.UnicodeText) is string txt)
                        return "text:" + txt.Trim();
                }
            }
            catch { }
            return string.Empty;
        }

        public static ExtractedDropPackage ExtractDropData(IDataObject? dataObject)
        {
            var package = new ExtractedDropPackage();
            if (dataObject == null) return package;

            package.Signature = GetDropDataSignature(dataObject);

            try
            {
                // 1. Native File Drop
                if (dataObject.GetDataPresent(DataFormats.FileDrop))
                {
                    if (dataObject.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                    {
                        package.FileDropPaths = files;
                        return package;
                    }
                }

                // 2. Virtual File Stream (FileContents)
                if (dataObject.GetDataPresent("FileContents"))
                {
                    if (dataObject.GetData("FileContents") is MemoryStream ms && ms.Length > 0)
                    {
                        package.FileContentsBytes = ms.ToArray();
                        return package;
                    }
                }

                // 3. Direct Lossless PNG Stream
                if (dataObject.GetDataPresent("PNG") || dataObject.GetDataPresent("image/png"))
                {
                    if ((dataObject.GetData("PNG") ?? dataObject.GetData("image/png")) is MemoryStream ms && ms.Length > 0)
                    {
                        package.PngBytes = ms.ToArray();
                        return package;
                    }
                }

                // 4. Direct Bitmap Source Drop / Paste
                if (dataObject.GetDataPresent(DataFormats.Bitmap))
                {
                    if (dataObject.GetData(DataFormats.Bitmap) is BitmapSource bmp)
                    {
                        if (!bmp.IsFrozen && bmp.CanFreeze)
                        {
                            bmp.Freeze();
                        }
                        package.Bitmap = bmp;
                        return package;
                    }
                }

                // 5. Device Independent Bitmap (DIB / CF_DIB)
                if (dataObject.GetDataPresent("DeviceIndependentBitmap"))
                {
                    if (dataObject.GetData("DeviceIndependentBitmap") is MemoryStream ms && ms.Length > 0)
                    {
                        package.DibBytes = ms.ToArray();
                        return package;
                    }
                }

                // 6. Direct URLs / Links / Text
                string? rawUrl = GetStringFromData(dataObject, "UniformResourceLocatorW")
                              ?? GetStringFromData(dataObject, "UniformResourceLocator")
                              ?? GetStringFromData(dataObject, "text/uri-list")
                              ?? GetStringFromData(dataObject, DataFormats.UnicodeText)
                              ?? GetStringFromData(dataObject, DataFormats.Text);

                if (!string.IsNullOrWhiteSpace(rawUrl))
                {
                    var lines = rawUrl.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                        {
                            package.RawUrl = trimmed;
                            return package;
                        }
                    }
                }

                // 7. HTML Format with embedded <img src="...">
                string? html = GetStringFromData(dataObject, DataFormats.Html)
                            ?? GetStringFromData(dataObject, "text/html");

                if (!string.IsNullOrWhiteSpace(html))
                {
                    var match = Regex.Match(html, @"<img\s+[^>]*src\s*=\s*[""'](https?://[^""']+)[""']", RegexOptions.IgnoreCase);
                    if (match.Success)
                    {
                        package.HtmlImgUrl = System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
                        return package;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] ExtractDropData error: {ex.Message}");
            }

            return package;
        }

        public async Task ProcessDropDataAsync(IDataObject dataObject)
        {
            if (dataObject == null) return;
            var package = ExtractDropData(dataObject);
            await ProcessExtractedPackageAsync(package);
        }

        public async Task ProcessExtractedPackageAsync(ExtractedDropPackage package)
        {
            if (package == null || !package.HasData) return;

            await _dropLock.WaitAsync();
            try
            {
                // De-duplicate rapid duplicate drop events (< 750ms) with matching signature
                string signature = package.Signature;
                var now = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(signature) && signature == _lastDropSignature && (now - _lastDropTime).TotalMilliseconds < 750)
                {
                    Debug.WriteLine($"[FileTrayService] Ignored duplicate drop: {signature}");
                    return;
                }
                _lastDropSignature = signature;
                _lastDropTime = now;

                // 1. Native File Drop
                if (package.FileDropPaths != null && package.FileDropPaths.Length > 0)
                {
                    await AddFilesAsync(package.FileDropPaths);
                    return;
                }

                // 2. Virtual File Stream (FileContents)
                if (package.FileContentsBytes != null && package.FileContentsBytes.Length > 0)
                {
                    try
                    {
                        string storageDir = GetStorageDir();
                        string fileName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png";
                        string destPath = Path.Combine(storageDir, fileName);

                        await File.WriteAllBytesAsync(destPath, package.FileContentsBytes);
                        await AddFilesAsync(new string[] { destPath });
                        return;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[FileTrayService] Error saving FileContents: {ex.Message}");
                    }
                }

                // 3. Lossless PNG Stream
                if (package.PngBytes != null && package.PngBytes.Length > 0)
                {
                    try
                    {
                        string storageDir = GetStorageDir();
                        string fileName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png";
                        string destPath = Path.Combine(storageDir, fileName);

                        await File.WriteAllBytesAsync(destPath, package.PngBytes);
                        await AddFilesAsync(new string[] { destPath });
                        return;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[FileTrayService] Error saving PNG stream: {ex.Message}");
                    }
                }

                // 4. Direct Bitmap
                if (package.Bitmap != null)
                {
                    await AddBitmapAsync(package.Bitmap);
                    return;
                }

                // 5. Device Independent Bitmap (DIB)
                if (package.DibBytes != null && package.DibBytes.Length > 0)
                {
                    var dibBmp = DibToBitmapSource(package.DibBytes);
                    if (dibBmp != null)
                    {
                        await AddBitmapAsync(dibBmp);
                        return;
                    }
                }

                // 6. Direct URLs
                if (!string.IsNullOrWhiteSpace(package.RawUrl))
                {
                    await AddUrlAsync(package.RawUrl);
                    return;
                }

                // 7. HTML Image URL
                if (!string.IsNullOrWhiteSpace(package.HtmlImgUrl))
                {
                    await AddUrlAsync(package.HtmlImgUrl);
                    return;
                }
            }
            finally
            {
                _dropLock.Release();
            }
        }

        public static BitmapSource? DibToBitmapSource(byte[] dibBytes)
        {
            if (dibBytes == null || dibBytes.Length < 40) return null;
            try
            {
                int headerSize = BitConverter.ToInt32(dibBytes, 0);
                short bpp = BitConverter.ToInt16(dibBytes, 14);
                int compression = BitConverter.ToInt32(dibBytes, 16);
                int clrUsed = BitConverter.ToInt32(dibBytes, 32);

                int colorTableSize = 0;
                if (clrUsed > 0)
                {
                    colorTableSize = clrUsed * 4;
                }
                else if (bpp <= 8)
                {
                    colorTableSize = (1 << bpp) * 4;
                }
                else if (compression == 3) // BI_BITFIELDS
                {
                    colorTableSize = 12; // 3 DWORD masks
                }

                int offBits = 14 + headerSize + colorTableSize;
                int totalFileSize = 14 + dibBytes.Length;

                byte[] bmpBytes = new byte[totalFileSize];
                // 'BM' magic header
                bmpBytes[0] = 0x42;
                bmpBytes[1] = 0x4D;
                // Total file size
                BitConverter.GetBytes(totalFileSize).CopyTo(bmpBytes, 2);
                // Offset to pixel bits
                BitConverter.GetBytes(offBits).CopyTo(bmpBytes, 10);
                // Copy entire DIB data starting at offset 14
                Buffer.BlockCopy(dibBytes, 0, bmpBytes, 14, dibBytes.Length);

                using var ms = new MemoryStream(bmpBytes);
                var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count > 0)
                {
                    var frame = decoder.Frames[0];
                    frame.Freeze();
                    return frame;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] DIB decode error: {ex.Message}");
            }
            return null;
        }

        public async Task AddBitmapAsync(BitmapSource bitmap, string? preferredName = null)
        {
            if (bitmap == null) return;

            try
            {
                string storageDir = GetStorageDir();
                string fileName = string.IsNullOrWhiteSpace(preferredName)
                    ? $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png"
                    : preferredName;
                string destPath = Path.Combine(storageDir, fileName);

                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    encoder.Save(fs);
                }

                await AddFilesAsync(new string[] { destPath });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] Error saving dropped bitmap: {ex.Message}");
            }
        }

        public async Task AddUrlAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            // Decode HTML entities (e.g. &amp; -> &) so HMAC parameters in Discord URLs don't break
            url = System.Net.WebUtility.HtmlDecode(url).Trim();

            if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var fileUri) && fileUri.IsFile)
                {
                    await AddFilesAsync(new string[] { fileUri.LocalPath });
                    return;
                }
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;

            string storageDir = GetStorageDir();

            // Clean raw file name from URI path (removing any Discord / query parameters)
            string rawName = Path.GetFileName(uri.AbsolutePath);
            string cleanExt = Path.GetExtension(rawName);

            bool looksLikeImage = ImageExtensions.Contains(cleanExt) ||
                                  uri.Host.Contains("discord", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Contains("imgur.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Contains("twimg.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Contains("tenor.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Contains("giphy.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Contains("redd.it", StringComparison.OrdinalIgnoreCase);

            if (looksLikeImage || uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36");
                    request.Headers.Add("Accept", "image/avif,image/webp,image/apng,image/svg+xml,image/*,*/*;q=0.8");

                    using var response = await SharedHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                    if (response.IsSuccessStatusCode)
                    {
                        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
                        bool isActualImage = mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || looksLikeImage;

                        if (isActualImage)
                        {
                            if (string.IsNullOrWhiteSpace(cleanExt))
                            {
                                cleanExt = mediaType.ToLowerInvariant() switch
                                {
                                    "image/png" => ".png",
                                    "image/jpeg" => ".jpg",
                                    "image/jpg" => ".jpg",
                                    "image/gif" => ".gif",
                                    "image/webp" => ".webp",
                                    "image/bmp" => ".bmp",
                                    _ => ".png"
                                };
                            }

                            string baseName = Path.GetFileNameWithoutExtension(rawName);
                            if (string.IsNullOrWhiteSpace(baseName) || baseName.Length < 2)
                            {
                                baseName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}";
                            }

                            foreach (char c in Path.GetInvalidFileNameChars())
                            {
                                baseName = baseName.Replace(c, '_');
                            }

                            string targetFileName = $"{baseName}{cleanExt}";
                            string targetPath = Path.Combine(storageDir, targetFileName);

                            int counter = 1;
                            while (File.Exists(targetPath))
                            {
                                targetPath = Path.Combine(storageDir, $"{baseName}_{counter++}{cleanExt}");
                            }

                            using (var stream = await response.Content.ReadAsStreamAsync())
                            using (var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.Read, 81920, useAsync: true))
                            {
                                await stream.CopyToAsync(fs, 81920);
                            }

                            await AddFilesAsync(new string[] { targetPath });
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Download image error for {url}: {ex.Message}");
                }
            }

            // Never fall back to .url Internet Shortcut if the dragged item was an image
            if (looksLikeImage)
            {
                return;
            }

            // Fallback for generic web pages / non-image links: generate Windows .url Internet Shortcut
            try
            {
                string hostSlug = uri.Host.Replace("www.", "");
                string cleanSlug = Path.GetFileNameWithoutExtension(rawName);
                if (string.IsNullOrWhiteSpace(cleanSlug)) cleanSlug = hostSlug;

                foreach (char c in Path.GetInvalidFileNameChars())
                {
                    cleanSlug = cleanSlug.Replace(c, '_');
                }

                string urlFileName = $"{cleanSlug}.url";
                string urlFilePath = Path.Combine(storageDir, urlFileName);

                int counter = 1;
                while (File.Exists(urlFilePath))
                {
                    urlFilePath = Path.Combine(storageDir, $"{cleanSlug}_{counter++}.url");
                }

                string shortcutContent = $"[InternetShortcut]\r\nURL={url}\r\n";
                File.WriteAllText(urlFilePath, shortcutContent);

                await AddFilesAsync(new string[] { urlFilePath });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] Create .url error for {url}: {ex.Message}");
            }
        }

        public async Task PasteFromClipboardAsync()
        {
            IDataObject? dataObject = null;
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    dataObject = Clipboard.GetDataObject();
                    if (dataObject != null) break;
                }
                catch (ExternalException)
                {
                    await Task.Delay(50);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Clipboard access attempt {i} failed: {ex.Message}");
                }
            }

            if (dataObject != null)
            {
                await ProcessDropDataAsync(dataObject);
                return;
            }

            // Direct fallback in case GetDataObject returns null but standard WPF image is available
            try
            {
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img != null)
                    {
                        await AddBitmapAsync(img);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] Direct clipboard image fallback failed: {ex.Message}");
            }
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
            if (item == null) return;

            string? pathToDelete = null;
            if (IsInternalShelfFile(item.FilePath))
            {
                pathToDelete = item.FilePath;
            }

            RunOnUI(() =>
            {
                if (StagedFiles.Remove(item))
                {
                    StagedFilesChanged?.Invoke(this, EventArgs.Empty);
                }
            });

            if (!string.IsNullOrWhiteSpace(pathToDelete))
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        if (File.Exists(pathToDelete))
                        {
                            File.Delete(pathToDelete);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[FileTrayService] Error deleting removed file {pathToDelete}: {ex.Message}");
                    }
                });
            }

            QueueSavePersistentState();
        }

        public void ClearAll()
        {
            List<string> filesToDelete = new();
            RunOnUI(() =>
            {
                if (StagedFiles.Count > 0)
                {
                    foreach (var item in StagedFiles)
                    {
                        if (IsInternalShelfFile(item.FilePath))
                        {
                            filesToDelete.Add(item.FilePath);
                        }
                    }
                    StagedFiles.Clear();
                    StagedFilesChanged?.Invoke(this, EventArgs.Empty);
                }
            });

            _ = Task.Run(() =>
            {
                foreach (var path in filesToDelete)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                        }
                    }
                    catch { }
                }

                try
                {
                    if (File.Exists(ShelfMetadataPath))
                    {
                        File.Delete(ShelfMetadataPath);
                    }
                }
                catch { }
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

        public async Task<string?> CompressToZipAsync(FileTrayItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return null;

            return await Task.Run(async () =>
            {
                try
                {
                    string sourcePath = item.FilePath;
                    string targetZipPath;

                    if (item.IsDirectory && Directory.Exists(sourcePath))
                    {
                        string parentDir = Path.GetDirectoryName(sourcePath) ?? PersistentShelfDir;
                        string dirName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        targetZipPath = Path.Combine(parentDir, $"{dirName}.zip");
                        if (File.Exists(targetZipPath))
                        {
                            targetZipPath = Path.Combine(parentDir, $"{dirName}_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
                        }
                        ZipFile.CreateFromDirectory(sourcePath, targetZipPath, CompressionLevel.Optimal, false);
                    }
                    else if (File.Exists(sourcePath))
                    {
                        string parentDir = Path.GetDirectoryName(sourcePath) ?? PersistentShelfDir;
                        string baseName = Path.GetFileNameWithoutExtension(sourcePath);
                        targetZipPath = Path.Combine(parentDir, $"{baseName}.zip");
                        if (File.Exists(targetZipPath))
                        {
                            targetZipPath = Path.Combine(parentDir, $"{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
                        }

                        using var zip = ZipFile.Open(targetZipPath, ZipArchiveMode.Create);
                        zip.CreateEntryFromFile(sourcePath, Path.GetFileName(sourcePath), CompressionLevel.Optimal);
                    }
                    else
                    {
                        return null;
                    }

                    // Automatically stage the newly created zip into the shelf!
                    await AddFilesAsync(new[] { targetZipPath });
                    return targetZipPath;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] CompressToZip error: {ex.Message}");
                    return null;
                }
            });
        }

        public void CopyFileToClipboard(FileTrayItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) return;

            try
            {
                if (ClipboardWatcherService != null)
                {
                    ClipboardWatcherService.IsInternalOperation = true;
                }

                var list = new StringCollection { item.FilePath };
                var data = new DataObject();
                data.SetFileDropList(list);
                data.SetData(DataFormats.FileDrop, new string[] { item.FilePath });
                Clipboard.SetDataObject(data, true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FileTrayService] CopyFileToClipboard error: {ex.Message}");
            }
            finally
            {
                if (ClipboardWatcherService != null)
                {
                    Task.Delay(500).ContinueWith(_ =>
                    {
                        ClipboardWatcherService.IsInternalOperation = false;
                    });
                }
            }
        }
    }
}
