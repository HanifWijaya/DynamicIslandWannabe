using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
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

        private static readonly HttpClient SharedHttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        private static readonly string StagedDownloadDir = Path.Combine(Path.GetTempPath(), "DynamicIsland", "StagedDownloads");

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

        public async Task ProcessDropDataAsync(IDataObject dataObject)
        {
            if (dataObject == null) return;

            await _dropLock.WaitAsync();
            try
            {
                // De-duplicate rapid duplicate drop events (< 750ms) with matching signature
                string signature = GetDropDataSignature(dataObject);
                var now = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(signature) && signature == _lastDropSignature && (now - _lastDropTime).TotalMilliseconds < 750)
                {
                    Debug.WriteLine($"[FileTrayService] Ignored duplicate drop: {signature}");
                    return;
                }
                _lastDropSignature = signature;
                _lastDropTime = now;

                await ProcessDropDataInternalAsync(dataObject);
            }
            finally
            {
                _dropLock.Release();
            }
        }

        private async Task ProcessDropDataInternalAsync(IDataObject dataObject)
        {
            if (dataObject == null) return;

            // 1. Native File Drop (dragged files from Windows Explorer or saved files)
            if (dataObject.GetDataPresent(DataFormats.FileDrop))
            {
                if (dataObject.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    await AddFilesAsync(files);
                    return;
                }
            }

            // 2. Virtual File Stream (FileContents e.g. dragging attachment/image from Discord/Outlook)
            if (dataObject.GetDataPresent("FileContents"))
            {
                try
                {
                    if (dataObject.GetData("FileContents") is MemoryStream fileStream && fileStream.Length > 0)
                    {
                        Directory.CreateDirectory(StagedDownloadDir);
                        string fileName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png";
                        string destPath = Path.Combine(StagedDownloadDir, fileName);

                        using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            fileStream.Position = 0;
                            await fileStream.CopyToAsync(fs);
                        }

                        await AddFilesAsync(new string[] { destPath });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error reading FileContents: {ex.Message}");
                }
            }

            // 3. Direct Lossless PNG Stream (Chromium, Discord, Firefox, Telegram, etc. place lossless PNG byte streams)
            if (dataObject.GetDataPresent("PNG") || dataObject.GetDataPresent("image/png"))
            {
                try
                {
                    var rawStream = (dataObject.GetData("PNG") ?? dataObject.GetData("image/png")) as MemoryStream;
                    if (rawStream != null && rawStream.Length > 0)
                    {
                        Directory.CreateDirectory(StagedDownloadDir);
                        string fileName = $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png";
                        string destPath = Path.Combine(StagedDownloadDir, fileName);

                        using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            rawStream.Position = 0;
                            await rawStream.CopyToAsync(fs);
                        }

                        await AddFilesAsync(new string[] { destPath });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error saving raw PNG stream: {ex.Message}");
                }
            }

            // 4. Direct Bitmap Source Drop / Paste
            if (dataObject.GetDataPresent(DataFormats.Bitmap))
            {
                try
                {
                    if (dataObject.GetData(DataFormats.Bitmap) is BitmapSource bmp)
                    {
                        await AddBitmapAsync(bmp);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error extracting DataFormats.Bitmap: {ex.Message}");
                }
            }

            // 5. Device Independent Bitmap (DIB / CF_DIB)
            if (dataObject.GetDataPresent("DeviceIndependentBitmap"))
            {
                try
                {
                    if (dataObject.GetData("DeviceIndependentBitmap") is MemoryStream ms)
                    {
                        byte[] dibBytes = ms.ToArray();
                        var dibBmp = DibToBitmapSource(dibBytes);
                        if (dibBmp != null)
                        {
                            await AddBitmapAsync(dibBmp);
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error decoding DeviceIndependentBitmap: {ex.Message}");
                }
            }

            // 6. Direct URLs / Links / Text (UniformResourceLocatorW, text/uri-list, UnicodeText, Text)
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
                        await AddUrlAsync(trimmed);
                        return;
                    }
                }
            }

            // 7. HTML Format with embedded <img src="..."> (web images, Discord Web, rich pages)
            string? html = GetStringFromData(dataObject, DataFormats.Html)
                        ?? GetStringFromData(dataObject, "text/html");

            if (!string.IsNullOrWhiteSpace(html))
            {
                try
                {
                    var match = Regex.Match(html, @"<img\s+[^>]*src\s*=\s*[""'](https?://[^""']+)[""']", RegexOptions.IgnoreCase);
                    if (match.Success)
                    {
                        string imgUrl = System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
                        await AddUrlAsync(imgUrl);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FileTrayService] Error parsing HTML img src: {ex.Message}");
                }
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
                Directory.CreateDirectory(StagedDownloadDir);
                string fileName = string.IsNullOrWhiteSpace(preferredName)
                    ? $"image_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..4]}.png"
                    : preferredName;
                string destPath = Path.Combine(StagedDownloadDir, fileName);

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

            Directory.CreateDirectory(StagedDownloadDir);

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
                            string targetPath = Path.Combine(StagedDownloadDir, targetFileName);

                            int counter = 1;
                            while (File.Exists(targetPath))
                            {
                                targetPath = Path.Combine(StagedDownloadDir, $"{baseName}_{counter++}{cleanExt}");
                            }

                            using (var stream = await response.Content.ReadAsStreamAsync())
                            using (var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                            {
                                await stream.CopyToAsync(fs);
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
                string urlFilePath = Path.Combine(StagedDownloadDir, urlFileName);

                int counter = 1;
                while (File.Exists(urlFilePath))
                {
                    urlFilePath = Path.Combine(StagedDownloadDir, $"{cleanSlug}_{counter++}.url");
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
