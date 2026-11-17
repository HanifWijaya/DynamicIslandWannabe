using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class ClipboardWatcherService : IClipboardWatcherService
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        public const int WM_CLIPBOARDUPDATE = 0x031D;

        private readonly IFileTrayService _fileTrayService;
        private readonly ISettingsService _settingsService;
        private IntPtr _hwnd = IntPtr.Zero;
        private DateTime _lastProcessTime = DateTime.MinValue;
        private DateTime _lastCapturedScreenshotTime = DateTime.MinValue;
        private int _lastCapturedPixelWidth = 0;
        private int _lastCapturedPixelHeight = 0;
        private bool _disposed;

        public bool IsListening { get; private set; }
        public bool IsInternalOperation { get; set; }

        public event EventHandler<string>? ScreenshotCaptured;
        public event EventHandler<IReadOnlyList<string>>? FilesCaptured;

        public ClipboardWatcherService(IFileTrayService fileTrayService, ISettingsService settingsService)
        {
            _fileTrayService = fileTrayService ?? throw new ArgumentNullException(nameof(fileTrayService));
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        }

        public void Start(IntPtr windowHandle)
        {
            if (IsListening || windowHandle == IntPtr.Zero) return;

            _hwnd = windowHandle;
            try
            {
                if (AddClipboardFormatListener(_hwnd))
                {
                    IsListening = true;
                    Debug.WriteLine("[ClipboardWatcher] Successfully registered clipboard format listener.");
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    Debug.WriteLine($"[ClipboardWatcher] AddClipboardFormatListener failed with error: {err}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ClipboardWatcher] Start error: {ex.Message}");
            }
        }

        public void Stop()
        {
            if (!IsListening || _hwnd == IntPtr.Zero) return;

            try
            {
                RemoveClipboardFormatListener(_hwnd);
                Debug.WriteLine("[ClipboardWatcher] Unregistered clipboard format listener.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ClipboardWatcher] Stop error: {ex.Message}");
            }
            finally
            {
                IsListening = false;
                _hwnd = IntPtr.Zero;
            }
        }

        public void HandleClipboardUpdate()
        {
            if (!IsListening || IsInternalOperation) return;

            var settings = _settingsService?.Settings;
            bool captureScreenshots = settings?.AutoCaptureScreenshots ?? true;
            bool captureFiles = settings?.AutoCaptureCopiedFiles ?? false;

            if (!captureScreenshots && !captureFiles) return;

            var now = DateTime.UtcNow;
            if ((now - _lastProcessTime).TotalMilliseconds < 250) return;
            _lastProcessTime = now;

            // Dispatch to UI STA thread for safe WPF Clipboard reading
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                if (IsInternalOperation) return;

                // Brief delay so writer app finishes clipboard negotiation
                await Task.Delay(80);

                IDataObject? data = null;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try
                    {
                        data = Clipboard.GetDataObject();
                        if (data != null) break;
                    }
                    catch (ExternalException)
                    {
                        await Task.Delay(50);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ClipboardWatcher] Clipboard access attempt {attempt} failed: {ex.Message}");
                        await Task.Delay(50);
                    }
                }

                if (data == null) return;

                // 1. Screenshot / Bitmap Capture (Win+Shift+S / Snipping Tool / PrtSc)
                if (captureScreenshots && Clipboard.ContainsImage())
                {
                    try
                    {
                        var bitmap = Clipboard.GetImage();
                        if (bitmap != null)
                        {
                            int pw = bitmap.PixelWidth;
                            int ph = bitmap.PixelHeight;

                            if ((now - _lastCapturedScreenshotTime).TotalSeconds < 3.0 &&
                                _lastCapturedPixelWidth == pw &&
                                _lastCapturedPixelHeight == ph)
                            {
                                return; // Ignore identical duplicate event
                            }

                            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "FileShelf");
                            Directory.CreateDirectory(dir);
                            string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                            string fullPath = Path.Combine(dir, fileName);

                            using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                            {
                                var encoder = new PngBitmapEncoder();
                                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                                encoder.Save(fs);
                            }

                            _lastCapturedScreenshotTime = DateTime.UtcNow;
                            _lastCapturedPixelWidth = pw;
                            _lastCapturedPixelHeight = ph;

                            await _fileTrayService.AddFilesAsync(new[] { fullPath });
                            ScreenshotCaptured?.Invoke(this, fullPath);
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ClipboardWatcher] Screenshot capture error: {ex.Message}");
                    }
                }

                // 2. Copied Files from Windows Explorer (Ctrl+C)
                if (captureFiles && Clipboard.ContainsFileDropList())
                {
                    try
                    {
                        var fileDrop = Clipboard.GetFileDropList();
                        if (fileDrop != null && fileDrop.Count > 0)
                        {
                            var validPaths = fileDrop.Cast<string>()
                                .Where(p => File.Exists(p) || Directory.Exists(p))
                                .ToList();

                            if (validPaths.Count > 0)
                            {
                                var newPaths = validPaths
                                    .Where(p => !_fileTrayService.StagedFiles.Any(sf => string.Equals(sf.FilePath, p, StringComparison.OrdinalIgnoreCase)))
                                    .ToArray();

                                if (newPaths.Length > 0)
                                {
                                    await _fileTrayService.AddFilesAsync(newPaths);
                                    FilesCaptured?.Invoke(this, newPaths);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ClipboardWatcher] Files capture error: {ex.Message}");
                    }
                }
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
