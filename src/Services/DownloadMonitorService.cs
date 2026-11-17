using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class DownloadMonitorService : IDownloadMonitorService
    {
        private readonly ISettingsService _settingsService;
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly List<string> _steamLibraryFolders = new();
        private readonly object _lock = new();
        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
        private readonly ConcurrentDictionary<string, bool> _pendingBannerDownloads = new();

        private Timer? _speedPollingTimer;
        private DownloadItem? _activeDownload;
        private long _prevBytes;
        private DateTime _prevSampleTime = DateTime.Now;
        private double _smoothedSpeed;
        private string? _activeSteamAppId;
        private string? _steamInstallPath;
        private string? _steamContentLogPath;
        private long _prevNetworkBytes;
        private DateTime _prevNetworkTime = DateTime.Now;
        private int _idleCounter;

        public event EventHandler<DownloadItem>? DownloadStarted;
        public event EventHandler<DownloadItem>? DownloadUpdated;
        public event EventHandler<DownloadItem>? DownloadCompleted;
        public event EventHandler<DownloadItem>? DownloadCancelled;

        public DownloadItem? ActiveDownload
        {
            get
            {
                lock (_lock)
                {
                    return _activeDownload;
                }
            }
            private set
            {
                lock (_lock)
                {
                    _activeDownload = value;
                }
            }
        }

        public bool HasActiveDownload => ActiveDownload != null;

        public DownloadMonitorService(ISettingsService settingsService)
        {
            _settingsService = settingsService;
        }

        public void Start()
        {
            Stop();

            if (_settingsService?.Settings?.IsDownloadTrackerEnabled == false)
            {
                return;
            }

            // 1. Discover Steam library directories
            _steamLibraryFolders.Clear();
            _steamLibraryFolders.AddRange(DiscoverSteamLibraryFolders());

            // 2. Setup FileSystemWatchers for browser downloads
            var browserFoldersToWatch = GetBrowserDirectoriesToWatch();
            foreach (var folder in browserFoldersToWatch)
            {
                try
                {
                    if (!Directory.Exists(folder)) continue;

                    var watcher = new FileSystemWatcher(folder)
                    {
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                        IncludeSubdirectories = false,
                        EnableRaisingEvents = true
                    };

                    watcher.Created += OnFileCreated;
                    watcher.Renamed += OnFileRenamed;
                    watcher.Deleted += OnFileDeleted;

                    _watchers.Add(watcher);
                    Debug.WriteLine($"[DownloadMonitorService] Watching folder: {folder}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DownloadMonitorService] Failed to watch folder {folder}: {ex.Message}");
                }
            }

            // 3. Setup FileSystemWatchers for Steam libraries
            foreach (var steamFolder in _steamLibraryFolders)
            {
                try
                {
                    if (!Directory.Exists(steamFolder)) continue;

                    var watcher = new FileSystemWatcher(steamFolder)
                    {
                        Filter = "appmanifest_*.acf",
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                        IncludeSubdirectories = false,
                        EnableRaisingEvents = true
                    };

                    watcher.Changed += OnSteamManifestChanged;
                    watcher.Created += OnSteamManifestChanged;

                    _watchers.Add(watcher);
                    Debug.WriteLine($"[DownloadMonitorService] Watching Steam folder: {steamFolder}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DownloadMonitorService] Failed to watch Steam folder {steamFolder}: {ex.Message}");
                }
            }

            // 4. Setup FileSystemWatcher for Steam content log (real-time pause/resume detection)
            if (!string.IsNullOrEmpty(_steamContentLogPath) && File.Exists(_steamContentLogPath))
            {
                try
                {
                    string? logDir = Path.GetDirectoryName(_steamContentLogPath);
                    if (!string.IsNullOrEmpty(logDir) && Directory.Exists(logDir))
                    {
                        var watcher = new FileSystemWatcher(logDir)
                        {
                            Filter = Path.GetFileName(_steamContentLogPath),
                            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                            EnableRaisingEvents = true
                        };
                        watcher.Changed += (_, _) => CheckActiveSteamDownloads();
                        _watchers.Add(watcher);
                        Debug.WriteLine($"[DownloadMonitorService] Watching Steam log: {_steamContentLogPath}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DownloadMonitorService] Failed to watch Steam log: {ex.Message}");
                }
            }

            // Always start background polling timer (handles both Browser and Steam downloads)
            StartPolling();

            // Check if there are already active download files in progress
            CheckExistingDownloadFiles(browserFoldersToWatch);
            CheckActiveSteamDownloads();
        }

        public void Stop()
        {
            foreach (var watcher in _watchers)
            {
                try
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Created -= OnFileCreated;
                    watcher.Renamed -= OnFileRenamed;
                    watcher.Deleted -= OnFileDeleted;
                    watcher.Changed -= OnSteamManifestChanged;
                    watcher.Dispose();
                }
                catch { }
            }
            _watchers.Clear();

            StopPolling();
        }

        public void Refresh()
        {
            Start();
        }

        private List<string> GetBrowserDirectoriesToWatch()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string defaultDownloads = Path.Combine(userProfile, "Downloads");
                if (Directory.Exists(defaultDownloads))
                {
                    result.Add(defaultDownloads);
                }
                string desktop = Path.Combine(userProfile, "Desktop");
                if (Directory.Exists(desktop))
                {
                    result.Add(desktop);
                }
            }
            catch { }

            // Custom folders from AppSettings
            if (_settingsService?.Settings?.WatchedDownloadFolders != null)
            {
                foreach (var folder in _settingsService.Settings.WatchedDownloadFolders)
                {
                    if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                    {
                        result.Add(folder);
                    }
                }
            }

            return result.ToList();
        }

        private List<string> DiscoverSteamLibraryFolders()
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Candidate locations for libraryfolders.vdf
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string defaultSteam = Path.Combine(programFilesX86, "Steam");
            if (Directory.Exists(defaultSteam))
            {
                _steamInstallPath ??= defaultSteam;
                string log = Path.Combine(defaultSteam, "logs", "content_log.txt");
                if (File.Exists(log))
                {
                    _steamContentLogPath ??= log;
                }
            }

            var vdfCandidates = new List<string>
            {
                Path.Combine(programFilesX86, "Steam", "steamapps", "libraryfolders.vdf"),
                @"C:\Steam\steamapps\libraryfolders.vdf",
                @"D:\SteamLibrary\steamapps\libraryfolders.vdf",
                @"D:\Steam\steamapps\libraryfolders.vdf",
                @"E:\SteamLibrary\steamapps\libraryfolders.vdf",
                @"E:\Steam\steamapps\libraryfolders.vdf"
            };

            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                try
                {
                    vdfCandidates.Add(Path.Combine(drive.RootDirectory.FullName, "SteamLibrary", "steamapps", "libraryfolders.vdf"));
                    vdfCandidates.Add(Path.Combine(drive.RootDirectory.FullName, "Steam", "steamapps", "libraryfolders.vdf"));
                }
                catch { }
            }

            foreach (var vdfPath in vdfCandidates)
            {
                if (!File.Exists(vdfPath)) continue;

                try
                {
                    string content = File.ReadAllText(vdfPath);
                    var matches = Regex.Matches(content, @"""path""\s+""(?<path>[^""]+)""", RegexOptions.IgnoreCase);
                    foreach (Match m in matches)
                    {
                        string rawPath = m.Groups["path"].Value.Replace(@"\\", @"\");
                        string steamApps = Path.Combine(rawPath, "steamapps");
                        if (Directory.Exists(steamApps))
                        {
                            result.Add(steamApps);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DownloadMonitorService] Error reading {vdfPath}: {ex.Message}");
                }
            }

            // Fallback direct check for common steamapps folders
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
            {
                try
                {
                    string p1 = Path.Combine(drive.RootDirectory.FullName, "SteamLibrary", "steamapps");
                    if (Directory.Exists(p1)) result.Add(p1);

                    string p2 = Path.Combine(drive.RootDirectory.FullName, "Steam", "steamapps");
                    if (Directory.Exists(p2)) result.Add(p2);
                }
                catch { }
            }

            return result.ToList();
        }

        private void CheckExistingDownloadFiles(IEnumerable<string> folders)
        {
            try
            {
                foreach (var folder in folders)
                {
                    if (!Directory.Exists(folder)) continue;

                    var dir = new DirectoryInfo(folder);
                    var activeFile = dir.GetFiles("*.crdownload")
                        .Concat(dir.GetFiles("*.part"))
                        .OrderByDescending(f => f.LastWriteTime)
                        .FirstOrDefault();

                    if (activeFile != null)
                    {
                        TrackNewDownload(activeFile.FullName);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DownloadMonitorService] CheckExistingDownloadFiles error: {ex.Message}");
            }
        }

        private void OnFileCreated(object sender, FileSystemEventArgs e)
        {
            if (IsDownloadTempFile(e.FullPath))
            {
                TrackNewDownload(e.FullPath);
            }
        }

        private void OnFileRenamed(object sender, RenamedEventArgs e)
        {
            if (IsDownloadTempFile(e.OldFullPath) && !IsDownloadTempFile(e.FullPath))
            {
                HandleDownloadCompleted(e.OldFullPath, e.FullPath);
            }
            else if (IsDownloadTempFile(e.FullPath))
            {
                TrackNewDownload(e.FullPath);
            }
        }

        private void OnFileDeleted(object sender, FileSystemEventArgs e)
        {
            lock (_lock)
            {
                if (_activeDownload != null && string.Equals(_activeDownload.TempFilePath, e.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    var cancelled = _activeDownload;
                    _activeDownload = null;
                    DownloadCancelled?.Invoke(this, cancelled);
                }
            }
        }

        private void OnSteamManifestChanged(object sender, FileSystemEventArgs e)
        {
            CheckActiveSteamDownloads();
        }

        private bool IsDownloadTempFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".crdownload", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".part", StringComparison.OrdinalIgnoreCase);
        }

        private void TrackNewDownload(string tempFilePath)
        {
            try
            {
                string rawFileName = Path.GetFileName(tempFilePath);
                string cleanName = rawFileName;
                string source = "Browser";

                if (rawFileName.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase))
                {
                    cleanName = rawFileName.Substring(0, rawFileName.Length - ".crdownload".Length);
                    bool hasChrome = Process.GetProcessesByName("chrome").Length > 0;
                    bool hasEdge = Process.GetProcessesByName("msedge").Length > 0;
                    if (hasChrome && !hasEdge) source = "Chrome";
                    else if (hasEdge && !hasChrome) source = "Edge";
                    else source = "Chrome";
                }
                else if (rawFileName.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                {
                    cleanName = rawFileName.Substring(0, rawFileName.Length - ".part".Length);
                    source = "Firefox";
                }

                var item = new DownloadItem
                {
                    FileName = cleanName,
                    TempFilePath = tempFilePath,
                    FilePath = Path.Combine(Path.GetDirectoryName(tempFilePath) ?? string.Empty, cleanName),
                    SourceApp = source,
                    StartTime = DateTime.Now
                };

                if (File.Exists(tempFilePath))
                {
                    var fi = new FileInfo(tempFilePath);
                    item.BytesReceived = fi.Length;
                }

                lock (_lock)
                {
                    _activeDownload = item;
                    _activeSteamAppId = null;
                    _prevBytes = item.BytesReceived;
                    _prevSampleTime = DateTime.Now;
                    _smoothedSpeed = 0;
                }

                DownloadStarted?.Invoke(this, item);
                Debug.WriteLine($"[DownloadMonitorService] Browser download started: {cleanName} ({source})");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DownloadMonitorService] TrackNewDownload error: {ex.Message}");
            }
        }

        private void HandleDownloadCompleted(string oldTempPath, string finalPath)
        {
            DownloadItem? completedItem = null;

            lock (_lock)
            {
                if (_activeDownload != null)
                {
                    _activeDownload.FilePath = finalPath;
                    _activeDownload.FileName = Path.GetFileName(finalPath);
                    _activeDownload.IsCompleted = true;
                    _activeDownload.ProgressPercentage = 100;
                    _activeDownload.CompletedTime = DateTime.Now;

                    if (File.Exists(finalPath))
                    {
                        try
                        {
                            var fi = new FileInfo(finalPath);
                            _activeDownload.BytesReceived = fi.Length;
                            _activeDownload.TotalBytes = fi.Length;
                        }
                        catch { }
                    }

                    completedItem = _activeDownload;
                    _activeDownload = null;
                    _activeSteamAppId = null;
                }
                else
                {
                    completedItem = new DownloadItem
                    {
                        FileName = Path.GetFileName(finalPath),
                        FilePath = finalPath,
                        IsCompleted = true,
                        ProgressPercentage = 100,
                        CompletedTime = DateTime.Now
                    };
                }
            }

            if (completedItem != null)
            {
                DownloadCompleted?.Invoke(this, completedItem);
                Debug.WriteLine($"[DownloadMonitorService] Download completed: {completedItem.FileName}");
            }
        }

        private void StartPolling()
        {
            if (_speedPollingTimer == null)
            {
                _speedPollingTimer = new Timer(PollDownloadSpeed, null, 200, 500);
            }
        }

        private void StopPolling()
        {
            _speedPollingTimer?.Dispose();
            _speedPollingTimer = null;
        }

        private void PollDownloadSpeed(object? state)
        {
            // 1. Check if there is an active browser file download
            DownloadItem? currentItem;
            lock (_lock)
            {
                currentItem = _activeDownload;
            }

            if (currentItem != null && currentItem.SourceApp != "Steam")
            {
                _idleCounter = 0;
                PollBrowserDownload(currentItem);
                return;
            }

            // If a Steam download is actively tracked, poll every sample (500ms)
            if (_activeSteamAppId != null)
            {
                _idleCounter = 0;
                CheckActiveSteamDownloads();
                return;
            }

            // 2. Otherwise idle: check Steam at relaxed 10-second interval (every 20 ticks of 500ms) only if Steam is running
            if (++_idleCounter >= 20)
            {
                _idleCounter = 0;
                try
                {
                    if (Process.GetProcessesByName("steam").Length > 0)
                    {
                        CheckActiveSteamDownloads();
                    }
                }
                catch { }
            }
        }

        private void PollBrowserDownload(DownloadItem item)
        {
            if (item.IsCompleted) return;

            try
            {
                if (!File.Exists(item.TempFilePath))
                {
                    return;
                }

                long currentBytes = 0;
                using (var fs = new FileStream(item.TempFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    currentBytes = fs.Length;
                }

                var now = DateTime.Now;
                double seconds = (now - _prevSampleTime).TotalSeconds;

                if (seconds > 0.1)
                {
                    long deltaBytes = currentBytes - _prevBytes;
                    double instantSpeed = deltaBytes > 0 ? deltaBytes / seconds : 0;

                    _smoothedSpeed = (_smoothedSpeed * 0.65) + (instantSpeed * 0.35);

                    item.BytesReceived = currentBytes;
                    item.TransferSpeedBytesPerSec = _smoothedSpeed;
                    item.SpeedText = DownloadItem.FormatSpeed(_smoothedSpeed);

                    if (item.TotalBytes > 0)
                    {
                        item.ProgressPercentage = Math.Clamp((double)currentBytes / item.TotalBytes * 100.0, 0, 100);
                    }

                    _prevBytes = currentBytes;
                    _prevSampleTime = now;

                    DownloadUpdated?.Invoke(this, item);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DownloadMonitorService] PollBrowserDownload exception: {ex.Message}");
            }
        }

        private void CheckActiveSteamDownloads()
        {
            // Only proceed if there is NO active browser download taking precedence
            lock (_lock)
            {
                if (_activeDownload != null && _activeDownload.SourceApp != "Steam")
                {
                    return;
                }
            }

            // Quick check: if we are not actively tracking a Steam download, ensure steam.exe is alive
            if (_activeSteamAppId == null)
            {
                try
                {
                    if (Process.GetProcessesByName("steam").Length == 0)
                    {
                        return;
                    }
                }
                catch { }
            }

            SteamAppDownloadInfo? activeSteamApp = null;

            foreach (var steamFolder in _steamLibraryFolders)
            {
                if (!Directory.Exists(steamFolder)) continue;

                string downloadingDir = Path.Combine(steamFolder, "downloading");
                if (!Directory.Exists(downloadingDir)) continue;

                try
                {
                    var acfFiles = Directory.GetFiles(steamFolder, "appmanifest_*.acf");
                    foreach (var acfPath in acfFiles)
                    {
                        var info = ParseSteamManifest(acfPath, downloadingDir);
                        if (info != null && info.IsDownloading)
                        {
                            activeSteamApp = info;
                            break;
                        }
                    }

                    if (activeSteamApp != null) break;
                }
                catch { }
            }

            if (activeSteamApp != null)
            {
                UpdateSteamDownloadState(activeSteamApp);
            }
            else
            {
                // If Steam was previously tracked and now finished or stopped
                lock (_lock)
                {
                    if (_activeDownload != null && _activeDownload.SourceApp == "Steam")
                    {
                        var finishedItem = _activeDownload;
                        _activeDownload = null;
                        _activeSteamAppId = null;

                        if (finishedItem.BytesReceived >= finishedItem.TotalBytes && finishedItem.TotalBytes > 0)
                        {
                            finishedItem.IsCompleted = true;
                            finishedItem.ProgressPercentage = 100;
                            finishedItem.CompletedTime = DateTime.Now;
                            DownloadCompleted?.Invoke(this, finishedItem);
                        }
                        else
                        {
                            DownloadCancelled?.Invoke(this, finishedItem);
                        }
                    }
                }
            }
        }

        private double GetActiveNetworkSpeed()
        {
            try
            {
                long currentNetBytes = 0;
                var interfaces = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                foreach (var ni in interfaces)
                {
                    if (ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                        ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    {
                        currentNetBytes += ni.GetIPv4Statistics().BytesReceived;
                    }
                }

                var now = DateTime.Now;
                double seconds = (now - _prevNetworkTime).TotalSeconds;
                double speed = 0;
                if (seconds > 0.2 && _prevNetworkBytes > 0)
                {
                    long delta = currentNetBytes - _prevNetworkBytes;
                    if (delta > 0)
                    {
                        speed = delta / seconds;
                    }
                }

                _prevNetworkBytes = currentNetBytes;
                _prevNetworkTime = now;
                return speed;
            }
            catch
            {
                return 0;
            }
        }

        private (bool isRunning, bool isPaused, double? rateBytesPerSec, long? bytesDownloaded, long? bytesToDownload) ParseSteamContentLog(string appId)
        {
            if (string.IsNullOrEmpty(_steamContentLogPath) || !File.Exists(_steamContentLogPath))
            {
                return (false, false, null, null, null);
            }

            try
            {
                using var fs = new FileStream(_steamContentLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long seekPos = Math.Max(0, fs.Length - 16384);
                fs.Seek(seekPos, SeekOrigin.Begin);
                using var reader = new StreamReader(fs);
                string text = reader.ReadToEnd();

                var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                bool? isRunning = null;
                double? rateBytes = null;
                long? dlBytes = null;
                long? totalBytes = null;

                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    string line = lines[i];

                    if (!rateBytes.HasValue && line.Contains("Current download rate:", StringComparison.OrdinalIgnoreCase))
                    {
                        var rateMatch = Regex.Match(line, @"Current download rate:\s*(?<r>[\d\.]+)\s*Mbps", RegexOptions.IgnoreCase);
                        if (rateMatch.Success && double.TryParse(rateMatch.Groups["r"].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double mbps))
                        {
                            rateBytes = mbps * 1_000_000 / 8.0;
                        }
                    }

                    if (line.Contains($"AppID {appId}", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!isRunning.HasValue)
                        {
                            if (line.Contains("Running Update,Downloading", StringComparison.OrdinalIgnoreCase) ||
                                line.Contains("Update Running", StringComparison.OrdinalIgnoreCase) ||
                                line.Contains("update started : download", StringComparison.OrdinalIgnoreCase))
                            {
                                isRunning = true;
                            }
                            else if (line.Contains("(Suspended)", StringComparison.OrdinalIgnoreCase) ||
                                     line.Contains("update canceled", StringComparison.OrdinalIgnoreCase) ||
                                     line.Contains("result Suspended", StringComparison.OrdinalIgnoreCase))
                            {
                                isRunning = false;
                            }
                        }

                        if (!dlBytes.HasValue && line.Contains("update started : download", StringComparison.OrdinalIgnoreCase))
                        {
                            var match = Regex.Match(line, @"update started\s*:\s*download\s+(?<dl>\d+)/(?<total>\d+)", RegexOptions.IgnoreCase);
                            if (match.Success)
                            {
                                if (long.TryParse(match.Groups["dl"].Value, out long dl)) dlBytes = dl;
                                if (long.TryParse(match.Groups["total"].Value, out long tot)) totalBytes = tot;
                            }
                        }

                        if (isRunning.HasValue && rateBytes.HasValue && dlBytes.HasValue)
                        {
                            break;
                        }
                    }
                }

                return (isRunning == true, isRunning == false, rateBytes, dlBytes, totalBytes);
            }
            catch
            {
                return (false, false, null, null, null);
            }
        }

        private void UpdateSteamDownloadState(SteamAppDownloadInfo info)
        {
            bool isNew = false;
            DownloadItem item;

            lock (_lock)
            {
                if (_activeDownload == null || _activeDownload.SourceApp != "Steam" || _activeSteamAppId != info.AppId)
                {
                    isNew = true;
                    _activeSteamAppId = info.AppId;
                    string? bannerPath = FindSteamGameBanner(info.AppId);
                    ImageSource? bannerSource = LoadBannerImage(bannerPath, info.AppId);

                    _activeDownload = new DownloadItem
                    {
                        FileName = info.Name,
                        FilePath = info.InstallDir,
                        TempFilePath = info.DownloadingPath,
                        SourceApp = "Steam",
                        BannerImagePath = bannerPath,
                        BannerImage = bannerSource,
                        TotalBytes = info.BytesToDownload,
                        BytesReceived = info.BytesDownloaded,
                        ProgressPercentage = info.ProgressPercentage,
                        StartTime = DateTime.Now
                    };
                    _prevBytes = info.BytesDownloaded;
                    _prevSampleTime = DateTime.Now;
                    _smoothedSpeed = 0;
                }
                else if (_activeDownload.BannerImage == null && !string.IsNullOrEmpty(info.AppId))
                {
                    string? bannerPath = FindSteamGameBanner(info.AppId);
                    if (!string.IsNullOrEmpty(bannerPath))
                    {
                        _activeDownload.BannerImagePath = bannerPath;
                        _activeDownload.BannerImage = LoadBannerImage(bannerPath, info.AppId);
                    }
                }

                item = _activeDownload;

                var now = DateTime.Now;
                double seconds = (now - _prevSampleTime).TotalSeconds;

                if (seconds > 0.1)
                {
                    double netSpeed = GetActiveNetworkSpeed();
                    long deltaBytes = info.BytesDownloaded - _prevBytes;
                    double manifestSpeed = (deltaBytes > 0) ? (deltaBytes / seconds) : 0;
                    double activeInstantSpeed = manifestSpeed > 0 ? manifestSpeed : netSpeed;

                    if (activeInstantSpeed > 30_000)
                    {
                        // Active data is flowing - cannot be paused!
                        info.IsPaused = false;
                        _smoothedSpeed = (_smoothedSpeed * 0.65) + (activeInstantSpeed * 0.35);

                        // If manifest hasn't updated on disk yet, extrapolate bytes received
                        if (manifestSpeed <= 0 && deltaBytes <= 0 && netSpeed > 0)
                        {
                            long estAddedBytes = (long)(netSpeed * seconds);
                            if (item.BytesReceived + estAddedBytes <= item.TotalBytes)
                            {
                                item.BytesReceived += estAddedBytes;
                                if (item.TotalBytes > 0)
                                {
                                    item.ProgressPercentage = Math.Clamp((double)item.BytesReceived / item.TotalBytes * 100.0, 0, 100);
                                }
                            }
                        }
                        else
                        {
                            item.BytesReceived = info.BytesDownloaded;
                            item.ProgressPercentage = info.ProgressPercentage;
                        }
                    }
                    else if (info.IsPaused)
                    {
                        _smoothedSpeed = 0;
                        item.BytesReceived = info.BytesDownloaded;
                        item.ProgressPercentage = info.ProgressPercentage;
                    }
                    else
                    {
                        _smoothedSpeed = Math.Max(0, _smoothedSpeed * 0.85);
                        item.BytesReceived = info.BytesDownloaded;
                        item.ProgressPercentage = info.ProgressPercentage;
                    }

                    item.TotalBytes = info.BytesToDownload;
                    item.TransferSpeedBytesPerSec = _smoothedSpeed;

                    if (_smoothedSpeed > 1024)
                    {
                        item.SpeedText = DownloadItem.FormatSpeed(_smoothedSpeed);
                    }
                    else if (info.IsPaused)
                    {
                        item.SpeedText = "0 KB/s (Dijeda)";
                    }
                    else
                    {
                        item.SpeedText = "Mengunduh...";
                    }

                    _prevBytes = info.BytesDownloaded;
                    _prevSampleTime = now;
                }
            }

            if (isNew)
            {
                DownloadStarted?.Invoke(this, item);
                Debug.WriteLine($"[DownloadMonitorService] Steam download detected: {info.Name} ({info.ProgressPercentage:F1}%)");
            }
            else
            {
                DownloadUpdated?.Invoke(this, item);
            }
        }

        private SteamAppDownloadInfo? ParseSteamManifest(string acfPath, string downloadingDir)
        {
            try
            {
                string text;
                using (var fs = new FileStream(acfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs))
                {
                    text = reader.ReadToEnd();
                }

                string appId = Regex.Match(text, @"""appid""\s+""(?<v>\d+)""").Groups["v"].Value;
                if (string.IsNullOrEmpty(appId)) return null;

                string name = Regex.Match(text, @"""name""\s+""(?<v>[^""]+)""").Groups["v"].Value;
                if (string.IsNullOrEmpty(name)) name = $"Steam App {appId}";

                long.TryParse(Regex.Match(text, @"""BytesToDownload""\s+""(?<v>\d+)""").Groups["v"].Value, out long toDownload);
                long.TryParse(Regex.Match(text, @"""BytesDownloaded""\s+""(?<v>\d+)""").Groups["v"].Value, out long downloaded);
                int.TryParse(Regex.Match(text, @"""StateFlags""\s+""(?<v>\d+)""").Groups["v"].Value, out int stateFlags);

                string installDir = Regex.Match(text, @"""installdir""\s+""(?<v>[^""]+)""").Groups["v"].Value;
                string launcherPath = Regex.Match(text, @"""LauncherPath""\s+""(?<v>[^""]+)""").Groups["v"].Value;
                if (!string.IsNullOrEmpty(launcherPath))
                {
                    string steamDir = Path.GetDirectoryName(launcherPath.Replace(@"\\", @"\")) ?? string.Empty;
                    if (!string.IsNullOrEmpty(steamDir) && Directory.Exists(steamDir))
                    {
                        _steamInstallPath ??= steamDir;
                        string logPath = Path.Combine(steamDir, "logs", "content_log.txt");
                        if (File.Exists(logPath))
                        {
                            _steamContentLogPath ??= logPath;
                        }
                    }
                }

                string appDownloadingFolder = Path.Combine(downloadingDir, appId);
                bool hasDownloadingFolder = Directory.Exists(appDownloadingFolder) ||
                                            Directory.GetFiles(downloadingDir, $"*{appId}*").Length > 0;

                bool isRunningFlag = (stateFlags & 512) != 0;
                bool isPausedFlag = (stateFlags & 1024) != 0 && !isRunningFlag;
                bool isDownloading = toDownload > 0 && downloaded < toDownload && (hasDownloadingFolder || stateFlags != 4);

                if (!isDownloading) return null;

                bool isPaused = isPausedFlag;
                if (!string.IsNullOrEmpty(_steamContentLogPath))
                {
                    var logStatus = ParseSteamContentLog(appId);
                    if (logStatus.isRunning)
                    {
                        isPaused = false;
                    }
                    else if (logStatus.isPaused)
                    {
                        isPaused = true;
                    }

                    if (logStatus.bytesDownloaded.HasValue && logStatus.bytesDownloaded.Value > downloaded)
                    {
                        downloaded = logStatus.bytesDownloaded.Value;
                    }
                    if (logStatus.bytesToDownload.HasValue && logStatus.bytesToDownload.Value > 0)
                    {
                        toDownload = logStatus.bytesToDownload.Value;
                    }
                }

                double progress = toDownload > 0 ? (downloaded / (double)toDownload) * 100.0 : 0.0;

                return new SteamAppDownloadInfo
                {
                    AppId = appId,
                    Name = name,
                    BytesToDownload = toDownload,
                    BytesDownloaded = downloaded,
                    StateFlags = stateFlags,
                    IsPaused = isPaused,
                    IsDownloading = isDownloading,
                    ProgressPercentage = Math.Clamp(progress, 0, 100),
                    DownloadingPath = appDownloadingFolder,
                    InstallDir = installDir
                };
            }
            catch
            {
                return null;
            }
        }

        public string? FindSteamGameBanner(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return null;

            var candidates = new List<string>();

            if (!string.IsNullOrEmpty(_steamInstallPath))
            {
                candidates.Add(Path.Combine(_steamInstallPath, "appcache", "librarycache", appId, "header.jpg"));
                candidates.Add(Path.Combine(_steamInstallPath, "appcache", "librarycache", appId, "library_hero.jpg"));
                candidates.Add(Path.Combine(_steamInstallPath, "appcache", "librarycache", appId, "library_600x900.jpg"));
            }

            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            candidates.Add(Path.Combine(pf86, "Steam", "appcache", "librarycache", appId, "header.jpg"));
            candidates.Add(Path.Combine(pf86, "Steam", "appcache", "librarycache", appId, "library_hero.jpg"));
            candidates.Add(Path.Combine(pf86, "Steam", "appcache", "librarycache", appId, "library_600x900.jpg"));
            candidates.Add(@"C:\Steam\appcache\librarycache\" + appId + @"\header.jpg");
            candidates.Add(@"D:\Steam\appcache\librarycache\" + appId + @"\header.jpg");
            candidates.Add(@"E:\Steam\appcache\librarycache\" + appId + @"\header.jpg");

            foreach (var folder in _steamLibraryFolders)
            {
                try
                {
                    string? steamRoot = Directory.GetParent(folder)?.FullName;
                    if (!string.IsNullOrEmpty(steamRoot))
                    {
                        candidates.Add(Path.Combine(steamRoot, "appcache", "librarycache", appId, "header.jpg"));
                    }
                }
                catch { }
            }

            foreach (var path in candidates)
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            // Fallback: Official Steam CDN URL
            return $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg";
        }

        private ImageSource? LoadBannerImage(string? pathOrUrl, string? appId = null)
        {
            if (string.IsNullOrEmpty(pathOrUrl)) return null;

            try
            {
                if (File.Exists(pathOrUrl))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.DecodePixelWidth = 240;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(pathOrUrl, UriKind.Absolute);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
                else if (Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    string safeId = !string.IsNullOrEmpty(appId) ? appId : Math.Abs(pathOrUrl.GetHashCode()).ToString();
                    string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "Cache", "SteamBanners");
                    string cachedFile = Path.Combine(cacheDir, $"{safeId}.jpg");

                    if (File.Exists(cachedFile))
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.DecodePixelWidth = 240;
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.UriSource = new Uri(cachedFile, UriKind.Absolute);
                        bitmap.EndInit();
                        bitmap.Freeze();
                        return bitmap;
                    }

                    // Not cached yet: fetch asynchronously from CDN without blocking
                    FetchAndCacheBannerAsync(pathOrUrl, cachedFile);
                    return null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DownloadMonitorService] LoadBannerImage error: {ex.Message}");
            }
            return null;
        }

        private void FetchAndCacheBannerAsync(string url, string cachedFile)
        {
            if (!_pendingBannerDownloads.TryAdd(url, true))
            {
                return; // Already in flight!
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    byte[] data = await _httpClient.GetByteArrayAsync(url);
                    string? dir = Path.GetDirectoryName(cachedFile);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    await File.WriteAllBytesAsync(cachedFile, data);

                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.DecodePixelWidth = 240;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    using (var ms = new MemoryStream(data))
                    {
                        bitmap.StreamSource = ms;
                        bitmap.EndInit();
                    }
                    bitmap.Freeze();

                    DownloadItem? itemToNotify = null;
                    lock (_lock)
                    {
                        if (_activeDownload != null && _activeDownload.BannerImagePath == url)
                        {
                            _activeDownload.BannerImage = bitmap;
                            itemToNotify = _activeDownload;
                        }
                    }

                    if (itemToNotify != null)
                    {
                        DownloadUpdated?.Invoke(this, itemToNotify);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DownloadMonitorService] FetchAndCacheBannerAsync error: {ex.Message}");
                }
                finally
                {
                    _pendingBannerDownloads.TryRemove(url, out _);
                }
            });
        }

        public void OpenDownloadedFile(DownloadItem item)
        {
            if (item == null) return;

            try
            {
                if (item.SourceApp == "Steam")
                {
                    // Open Steam downloads page directly via Steam URI protocol!
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "steam://open/downloads",
                        UseShellExecute = true
                    });
                    return;
                }

                string targetPath = !string.IsNullOrEmpty(item.FilePath) ? item.FilePath : item.TempFilePath;

                if (File.Exists(targetPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{targetPath}\"",
                        UseShellExecute = true
                    });
                }
                else
                {
                    string? dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = dir,
                            UseShellExecute = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DownloadMonitorService] OpenDownloadedFile error: {ex.Message}");
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private class SteamAppDownloadInfo
        {
            public string AppId { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public long BytesToDownload { get; set; }
            public long BytesDownloaded { get; set; }
            public int StateFlags { get; set; }
            public bool IsPaused { get; set; }
            public bool IsDownloading { get; set; }
            public double ProgressPercentage { get; set; }
            public string DownloadingPath { get; set; } = string.Empty;
            public string InstallDir { get; set; } = string.Empty;
        }
    }
}
