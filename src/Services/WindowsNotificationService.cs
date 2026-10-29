using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class WindowsNotificationService : IWindowsNotificationService
    {
        private bool _isListening;
        private UserNotificationListener? _listener;
        private readonly ConcurrentDictionary<uint, bool> _knownNotificationIds = new();
        private readonly ConcurrentDictionary<string, DateTime> _recentNotificationDedupe = new();
        private CancellationTokenSource? _pollingCts;

        // Native WinEvent Hook for Accessibility fallback (unpackaged Win32 support)
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        private WinEventDelegate? _winEventDelegate;
        private IntPtr _winEventHook = IntPtr.Zero;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private const uint EVENT_OBJECT_SHOW = 0x8002;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        private const int OBJID_WINDOW = 0;

        public event EventHandler<WindowsNotification>? NotificationReceived;

        public void Start()
        {
            if (_isListening) return;
            _isListening = true;

            // 1. Attempt official WinRT listener (active when packaged or sparse package)
            _ = InitializeWinRTListenerAsync();

            // 2. Start Accessibility Fallback listener (works 100% in unpackaged Win32)
            StartAccessibilityListener();
        }

        public void Stop()
        {
            if (!_isListening) return;
            _isListening = false;

            _pollingCts?.Cancel();
            _pollingCts?.Dispose();
            _pollingCts = null;

            if (_listener != null)
            {
                try
                {
                    _listener.NotificationChanged -= Listener_NotificationChanged;
                }
                catch { }
            }

            StopAccessibilityListener();
        }

        private void StartAccessibilityListener()
        {
            try
            {
                _winEventDelegate = new WinEventDelegate(WinEventProc);
                _winEventHook = SetWinEventHook(
                    EVENT_OBJECT_SHOW,
                    EVENT_OBJECT_SHOW,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

                if (_winEventHook == IntPtr.Zero)
                {
                    Debug.WriteLine($"[NotificationService] SetWinEventHook failed with error: {Marshal.GetLastWin32Error()}");
                }
                else
                {
                    Debug.WriteLine("[NotificationService] Accessibility hook active for desktop notifications.");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] StartAccessibilityListener error: {ex.Message}");
            }
        }

        private void StopAccessibilityListener()
        {
            try
            {
                if (_winEventHook != IntPtr.Zero)
                {
                    UnhookWinEvent(_winEventHook);
                    _winEventHook = IntPtr.Zero;
                }
                _winEventDelegate = null;
            }
            catch { }
        }

        private void WinEventProc(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (!_isListening || idObject != OBJID_WINDOW || hwnd == IntPtr.Zero) return;

            try
            {
                var sbClass = new StringBuilder(256);
                GetClassName(hwnd, sbClass, 256);
                string className = sbClass.ToString();

                // Candidate toast notification host windows in Windows 10 & Windows 11
                bool isToastCandidate = className.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                                       className.Contains("Toast", StringComparison.OrdinalIgnoreCase) ||
                                       className.Contains("Notification", StringComparison.OrdinalIgnoreCase);

                if (!isToastCandidate) return;

                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0 || pid == (uint)Environment.ProcessId) return;

                // Offload UI Automation traversal to background task to keep OS event hook non-blocking
                Task.Run(() => TryExtractNotificationFromHwnd(hwnd, pid));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] WinEventProc error: {ex.Message}");
            }
        }

        private void TryExtractNotificationFromHwnd(IntPtr hwnd, uint pid)
        {
            try
            {
                string procName = "";
                try
                {
                    using var proc = Process.GetProcessById((int)pid);
                    procName = proc.ProcessName;
                }
                catch { }

                bool isShell = procName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                               procName.Equals("explorer", StringComparison.OrdinalIgnoreCase);

                if (!isShell) return;

                // Allow 60ms for toast XAML child controls to finish laying out
                Thread.Sleep(60);

                var element = AutomationElement.FromHandle(hwnd);
                if (element == null) return;

                var textCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
                var textNodes = element.FindAll(TreeScope.Subtree, textCondition);
                if (textNodes == null || textNodes.Count == 0) return;

                var textList = new List<string>();
                for (int i = 0; i < textNodes.Count; i++)
                {
                    try
                    {
                        string t = textNodes[i].Current.Name;
                        if (!string.IsNullOrWhiteSpace(t) && !textList.Contains(t))
                        {
                            textList.Add(t.Trim());
                        }
                    }
                    catch { }
                }

                if (textList.Count == 0) return;

                // Skip static action center chrome or empty headers
                if (textList.All(t => t.Equals("Notification", StringComparison.OrdinalIgnoreCase) ||
                                      t.Equals("Action center", StringComparison.OrdinalIgnoreCase) ||
                                      t.Equals("No new notifications", StringComparison.OrdinalIgnoreCase) ||
                                      t.Equals("Pemberitahuan", StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                string appName = "Windows";
                string title = "";
                string message = "";

                if (textList.Count == 1)
                {
                    title = textList[0];
                    message = "Notifikasi baru";
                }
                else if (textList.Count == 2)
                {
                    title = textList[0];
                    message = textList[1];
                }
                else
                {
                    appName = textList[0];
                    title = textList[1];
                    message = string.Join(" ", textList.Skip(2));
                }

                if (appName.Equals("Notification", StringComparison.OrdinalIgnoreCase) ||
                    appName.Equals("New notification", StringComparison.OrdinalIgnoreCase) ||
                    appName.Equals("Pemberitahuan baru", StringComparison.OrdinalIgnoreCase))
                {
                    appName = "Sistem";
                }

                PostNotification(appName, title, message);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] Accessibility extraction error: {ex.Message}");
            }
        }

        public void PostNotification(string appName, string title, string message)
        {
            if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.InvokeAsync(() => PostNotification(appName, title, message));
                return;
            }

            var notif = CreateNotification(appName, title, message);
            PostNotification(notif);
        }

        public void PostNotification(WindowsNotification notification)
        {
            if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.InvokeAsync(() => PostNotification(notification));
                return;
            }

            // Deduplication (prevents double firing if both WinRT and Accessibility pick it up)
            string dedupeKey = $"{notification.AppName?.Trim().ToLowerInvariant()}|{notification.Title?.Trim().ToLowerInvariant()}|{notification.Message?.Trim().ToLowerInvariant()}";
            var now = DateTime.UtcNow;
            if (_recentNotificationDedupe.TryGetValue(dedupeKey, out var lastTime) && (now - lastTime).TotalSeconds < 6.0)
            {
                return;
            }
            _recentNotificationDedupe[dedupeKey] = now;

            // Prune old entries
            if (_recentNotificationDedupe.Count > 50)
            {
                var cutoff = now.AddSeconds(-20);
                foreach (var kvp in _recentNotificationDedupe)
                {
                    if (kvp.Value < cutoff)
                    {
                        _recentNotificationDedupe.TryRemove(kvp.Key, out _);
                    }
                }
            }

            NotificationReceived?.Invoke(this, notification);
        }

        private static WindowsNotification CreateNotification(string appName, string title, string message)
        {
            var (brush, geom) = ResolveAppBranding(appName);
            return new WindowsNotification
            {
                AppName = appName,
                Title = title,
                Message = message,
                Timestamp = DateTime.Now,
                AccentBrush = brush,
                IconGeometry = geom
            };
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static (Brush Accent, Geometry? Icon) ResolveAppBranding(string appName)
        {
            string lower = appName.ToLowerInvariant();
            Application? app = Application.Current;

            Geometry? GetGeometry(string resourceKey)
            {
                if (app == null) return null;
                return app.TryFindResource(resourceKey) as Geometry;
            }

            if (lower.Contains("discord"))
            {
                return (CreateFrozenBrush(0x58, 0x65, 0xF2), GetGeometry("ChatBubbleIconGeometry"));
            }
            if (lower.Contains("whatsapp") || lower.Contains("wa"))
            {
                return (CreateFrozenBrush(0x25, 0xD3, 0x66), GetGeometry("ChatBubbleIconGeometry"));
            }
            if (lower.Contains("telegram"))
            {
                return (CreateFrozenBrush(0x2A, 0xAB, 0xEE), GetGeometry("ChatBubbleIconGeometry"));
            }
            if (lower.Contains("calendar") || lower.Contains("kalender") || lower.Contains("jadwal"))
            {
                return (CreateFrozenBrush(0xFF, 0x95, 0x00), GetGeometry("CalendarIconGeometry"));
            }
            if (lower.Contains("mail") || lower.Contains("outlook") || lower.Contains("email"))
            {
                return (CreateFrozenBrush(0x00, 0x78, 0xD4), GetGeometry("ChatBubbleIconGeometry"));
            }
            if (lower.Contains("spotify"))
            {
                return (CreateFrozenBrush(0x1D, 0xB9, 0x54), GetGeometry("SpotifyIconGeometry"));
            }
            if (lower.Contains("youtube"))
            {
                return (CreateFrozenBrush(0xFF, 0x00, 0x00), GetGeometry("YouTubeIconGeometry"));
            }
            if (lower.Contains("chrome") || lower.Contains("edge") || lower.Contains("browser") || lower.Contains("firefox"))
            {
                return (CreateFrozenBrush(0x00, 0x99, 0xFF), GetGeometry("GlobeBrowserIconGeometry"));
            }
            if (lower.Contains("snipping") || lower.Contains("snip") || lower.Contains("screenshot"))
            {
                return (CreateFrozenBrush(0x9E, 0x54, 0xD4), GetGeometry("ClipboardIconGeometry"));
            }
            if (lower.Contains("security") || lower.Contains("defender") || lower.Contains("antivirus") || lower.Contains("firewall"))
            {
                return (CreateFrozenBrush(0x00, 0xCC, 0x6A), GetGeometry("NotificationBellIconGeometry"));
            }

            // Default System Notification
            return (CreateFrozenBrush(0x00, 0x78, 0xD7), GetGeometry("NotificationBellIconGeometry"));
        }

        private async Task InitializeWinRTListenerAsync()
        {
            try
            {
                _listener = UserNotificationListener.Current;
                if (_listener == null)
                {
                    Debug.WriteLine("[NotificationService] UserNotificationListener not supported on this OS.");
                    return;
                }

                UserNotificationListenerAccessStatus accessStatus;
                if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.CheckAccess())
                {
                    accessStatus = await Application.Current.Dispatcher.InvokeAsync(async () =>
                    {
                        return await _listener.RequestAccessAsync();
                    }).Task.Unwrap();
                }
                else
                {
                    accessStatus = await _listener.RequestAccessAsync();
                }

                Debug.WriteLine($"[NotificationService] Notification access status: {accessStatus}");

                if (accessStatus == UserNotificationListenerAccessStatus.Allowed)
                {
                    // 1. Pre-populate existing notifications currently in Action Center
                    try
                    {
                        var initialNotifs = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
                        if (initialNotifs != null)
                        {
                            foreach (var n in initialNotifs)
                            {
                                _knownNotificationIds.TryAdd(n.Id, true);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[NotificationService] Initial notification query: {ex.Message}");
                    }

                    // 2. Try subscribing to NotificationChanged
                    try
                    {
                        _listener.NotificationChanged += Listener_NotificationChanged;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[NotificationService] NotificationChanged event registration: {ex.Message}");
                    }

                    // 3. Start polling loop
                    StartNotificationPolling();
                }
                else
                {
                    Debug.WriteLine($"[NotificationService] WinRT notification access denied/unspecified (Falling back to Accessibility hook): {accessStatus}");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] WinRT listener initialization error: {ex.Message}");
            }
        }

        private void StartNotificationPolling()
        {
            _pollingCts?.Cancel();
            _pollingCts = new CancellationTokenSource();
            var ct = _pollingCts.Token;

            _ = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(800));
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        if (!await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                        {
                            break;
                        }

                        if (!_isListening || _listener == null) break;

                        await PollNotificationsAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[NotificationService] Polling loop error: {ex.Message}");
                    }
                }
            }, ct);
        }

        private async Task PollNotificationsAsync()
        {
            if (!_isListening || _listener == null) return;

            try
            {
                var notifs = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
                if (notifs == null || notifs.Count == 0) return;

                var activeIds = new HashSet<uint>();

                foreach (var userNotif in notifs)
                {
                    uint id = userNotif.Id;
                    activeIds.Add(id);

                    if (_knownNotificationIds.TryAdd(id, true))
                    {
                        ProcessUserNotification(userNotif);
                    }
                }

                if (_knownNotificationIds.Count > activeIds.Count + 40)
                {
                    foreach (var key in _knownNotificationIds.Keys.ToList())
                    {
                        if (!activeIds.Contains(key))
                        {
                            _knownNotificationIds.TryRemove(key, out _);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] Poll error: {ex.Message}");
            }
        }

        private void Listener_NotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
        {
            if (!_isListening) return;

            try
            {
                if (args.ChangeKind != UserNotificationChangedKind.Added)
                {
                    return;
                }

                uint id = args.UserNotificationId;
                if (_knownNotificationIds.TryAdd(id, true))
                {
                    var userNotif = sender.GetNotification(id);
                    if (userNotif != null)
                    {
                        ProcessUserNotification(userNotif);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] Error in Listener_NotificationChanged: {ex.Message}");
            }
        }

        private void ProcessUserNotification(UserNotification userNotif)
        {
            try
            {
                string appName = userNotif.AppInfo?.DisplayInfo?.DisplayName ?? string.Empty;
                string appId = userNotif.AppInfo?.AppUserModelId ?? string.Empty;

                if (appName.Contains("DynamicIsland", StringComparison.OrdinalIgnoreCase) ||
                    appId.Contains("DynamicIsland", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(appName))
                {
                    appName = string.IsNullOrWhiteSpace(appId) ? "Windows" : appId;
                }

                var binding = userNotif.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                if (binding == null)
                {
                    PostNotification(appName, appName, "Notifikasi baru");
                    return;
                }

                var textElements = binding.GetTextElements();
                if (textElements == null || textElements.Count == 0)
                {
                    PostNotification(appName, appName, "Notifikasi baru");
                    return;
                }

                string title = textElements[0]?.Text ?? string.Empty;
                string message = textElements.Count > 1
                    ? string.Join(" ", textElements.Skip(1).Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)))
                    : string.Empty;

                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(message))
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(title))
                {
                    title = appName;
                }

                Debug.WriteLine($"[NotificationService] Captured toast: App='{appName}', Title='{title}', Message='{message}'");
                PostNotification(appName, title, message);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] ProcessUserNotification error: {ex.Message}");
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
