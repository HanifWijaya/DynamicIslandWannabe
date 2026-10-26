using System;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IWindowsNotificationService : IDisposable
    {
        event EventHandler<WindowsNotification>? NotificationReceived;

        void Start();
        void Stop();
        void PostNotification(string appName, string title, string message);
        void PostNotification(WindowsNotification notification);
    }
}
