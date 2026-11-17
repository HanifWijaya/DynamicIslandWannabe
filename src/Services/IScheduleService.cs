using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IScheduleService : IDisposable
    {
        ObservableCollection<ScheduleItem> Items { get; }
        ObservableCollection<ScheduleItem> TodayItems { get; }
        ScheduleItem? NextUpcomingItem { get; }
        ScheduleItem? CurrentOngoingItem { get; }

        bool IsSyncing { get; }
        DateTime? LastSyncTime { get; }
        string? LastSyncStatus { get; }
        int ExternalEventsCount { get; }

        event EventHandler? ItemsChanged;
        event EventHandler<ScheduleItem>? EventReminderTriggered;
        event EventHandler? SyncStatusChanged;

        void AddItem(ScheduleItem item);
        void RemoveItem(string id);
        void ToggleComplete(string id);
        void UpdateItem(ScheduleItem item);
        void ClearCompleted();
        void SnoozeItem(string id, int minutes = 5);
        void Load();
        void Save();
        ISettingsService? SettingsService { get; set; }
        IGoogleCalendarApiService? GoogleApiService { get; set; }
        Task<bool> SyncGoogleCalendarAsync();
        Task<bool> SyncICalFeedAsync(string feedUrl);
        void StartPeriodicSync(int intervalMinutes, Func<string> getFeedUrl);
        void StopPeriodicSync();
    }
}
