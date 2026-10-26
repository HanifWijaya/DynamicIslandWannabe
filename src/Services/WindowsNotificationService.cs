using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class WindowsNotificationService : IWindowsNotificationService
    {
        private bool _isListening;
        public event EventHandler<WindowsNotification>? NotificationReceived;

        public void Start()
        {
            if (_isListening) return;
            _isListening = true;

            // Attempt to hook WinRT UserNotificationListener in background if supported
            _ = Task.Run(async () =>
            {
                try
                {
                    await InitializeWinRTListenerAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[NotificationService] WinRT listener not available on this environment: {ex.Message}");
                }
            });
        }

        public void Stop()
        {
            _isListening = false;
        }

        public void PostNotification(string appName, string title, string message)
        {
            var notif = CreateNotification(appName, title, message);
            PostNotification(notif);
        }

        public void PostNotification(WindowsNotification notification)
        {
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

        public static (Brush Accent, Geometry? Icon) ResolveAppBranding(string appName)
        {
            string lower = appName.ToLowerInvariant();
            Application app = Application.Current;

            if (lower.Contains("discord"))
            {
                return (new SolidColorBrush(Color.FromRgb(0x58, 0x65, 0xF2)), app?.TryFindResource("ChatBubbleIconGeometry") as Geometry);
            }
            if (lower.Contains("whatsapp") || lower.Contains("wa"))
            {
                return (new SolidColorBrush(Color.FromRgb(0x25, 0xD3, 0x66)), app?.TryFindResource("ChatBubbleIconGeometry") as Geometry);
            }
            if (lower.Contains("telegram"))
            {
                return (new SolidColorBrush(Color.FromRgb(0x2A, 0xAB, 0xEE)), app?.TryFindResource("ChatBubbleIconGeometry") as Geometry);
            }
            if (lower.Contains("calendar") || lower.Contains("kalender") || lower.Contains("jadwal"))
            {
                return (new SolidColorBrush(Color.FromRgb(0xFF, 0x95, 0x00)), app?.TryFindResource("CalendarIconGeometry") as Geometry);
            }
            if (lower.Contains("mail") || lower.Contains("outlook") || lower.Contains("email"))
            {
                return (new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)), app?.TryFindResource("ChatBubbleIconGeometry") as Geometry);
            }
            if (lower.Contains("spotify"))
            {
                return (new SolidColorBrush(Color.FromRgb(0x1D, 0xB9, 0x54)), app?.TryFindResource("SpotifyIconGeometry") as Geometry);
            }

            // Default System Notification
            return (new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7)), app?.TryFindResource("NotificationBellIconGeometry") as Geometry);
        }

        private async Task InitializeWinRTListenerAsync()
        {
            try
            {
                // WinRT UserNotificationListener reflection / dynamic check for compatibility
                var listenerType = Type.GetType("Windows.UI.Notifications.Management.UserNotificationListener, Windows, ContentType=WindowsRuntime");
                if (listenerType == null) return;

                var currentProp = listenerType.GetProperty("Current", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var listener = currentProp?.GetValue(null);
                if (listener == null) return;

                var requestMethod = listenerType.GetMethod("RequestAccessAsync");
                if (requestMethod != null)
                {
                    var task = requestMethod.Invoke(listener, null);
                    // If access granted, can subscribe to NotificationChanged
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NotificationService] WinRT init note: {ex.Message}");
            }
            await Task.CompletedTask;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
