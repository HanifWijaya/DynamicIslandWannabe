using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface IScheduleService
    {
        ObservableCollection<ScheduleItem> Items { get; }
        ObservableCollection<ScheduleItem> TodayItems { get; }
        ScheduleItem? NextUpcomingItem { get; }

        event EventHandler? ItemsChanged;
        event EventHandler<ScheduleItem>? EventReminderTriggered;

        void AddItem(ScheduleItem item);
        void RemoveItem(string id);
        void ToggleComplete(string id);
        void UpdateItem(ScheduleItem item);
        void ClearCompleted();
        void Load();
        void Save();
        Task SyncICalFeedAsync(string feedUrl);
    }
}
