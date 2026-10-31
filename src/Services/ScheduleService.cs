using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class ScheduleService : IScheduleService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly string _scheduleFilePath;
        private readonly DispatcherTimer _reminderTimer;
        private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(15) };

        public ObservableCollection<ScheduleItem> Items { get; } = new();
        public ObservableCollection<ScheduleItem> TodayItems { get; } = new();
        public ScheduleItem? NextUpcomingItem { get; private set; }

        public event EventHandler? ItemsChanged;
        public event EventHandler<ScheduleItem>? EventReminderTriggered;

        public ScheduleService(string? customPath = null)
        {
            if (!string.IsNullOrWhiteSpace(customPath))
            {
                _scheduleFilePath = customPath;
            }
            else
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string folder = Path.Combine(appData, "DynamicIsland");
                _scheduleFilePath = Path.Combine(folder, "schedules.json");
            }

            Load();

            // Timer to evaluate upcoming reminders and refresh timeline every 30 seconds
            _reminderTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            _reminderTimer.Tick += (_, _) => CheckRemindersAndRefresh();
            _reminderTimer.Start();
        }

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

        public void Load()
        {
            try
            {
                if (File.Exists(_scheduleFilePath))
                {
                    string json = File.ReadAllText(_scheduleFilePath);
                    var loaded = JsonSerializer.Deserialize<List<ScheduleItem>>(json, JsonOptions);
                    if (loaded != null && loaded.Count > 0)
                    {
                        RunOnUI(() =>
                        {
                            Items.Clear();
                            foreach (var item in loaded.OrderBy(i => i.StartTime))
                            {
                                Items.Add(item);
                            }
                            RefreshTodayItems();
                        });
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ScheduleService] Load error: {ex.Message}");
            }

            // Seed initial sample events if fresh
            RunOnUI(() =>
            {
                Items.Clear();
                var today = DateTime.Today;
                var sample1 = new ScheduleItem
                {
                    Title = "Review Tasks & Plan Day",
                    StartTime = today.AddHours(9).AddMinutes(0),
                    EndTime = today.AddHours(9).AddMinutes(30),
                    Category = "Work",
                    ColorHex = "#0A84FF",
                    IsCompleted = true
                };
                var sample2 = new ScheduleItem
                {
                    Title = "Team Standup Meeting",
                    StartTime = today.AddHours(14).AddMinutes(0),
                    EndTime = today.AddHours(14).AddMinutes(45),
                    Category = "Meeting",
                    ColorHex = "#FF9F0A",
                    IsCompleted = false
                };
                var sample3 = new ScheduleItem
                {
                    Title = "Deep Work Session",
                    StartTime = today.AddHours(16).AddMinutes(0),
                    EndTime = today.AddHours(17).AddMinutes(30),
                    Category = "Focus",
                    ColorHex = "#30D158",
                    IsCompleted = false
                };
                Items.Add(sample1);
                Items.Add(sample2);
                Items.Add(sample3);
                RefreshTodayItems();
                Save();
            });
        }

        public void Save()
        {
            try
            {
                string? dir = Path.GetDirectoryName(_scheduleFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonSerializer.Serialize(Items.ToList(), JsonOptions);
                File.WriteAllText(_scheduleFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ScheduleService] Save error: {ex.Message}");
            }
        }

        public void AddItem(ScheduleItem item)
        {
            RunOnUI(() =>
            {
                Items.Add(item);
                RefreshTodayItems();
                Save();
                ItemsChanged?.Invoke(this, EventArgs.Empty);
            });
        }

        public void RemoveItem(string id)
        {
            RunOnUI(() =>
            {
                var existing = Items.FirstOrDefault(i => i.Id == id);
                if (existing != null)
                {
                    Items.Remove(existing);
                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void ToggleComplete(string id)
        {
            RunOnUI(() =>
            {
                var existing = Items.FirstOrDefault(i => i.Id == id);
                if (existing != null)
                {
                    existing.IsCompleted = !existing.IsCompleted;
                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void UpdateItem(ScheduleItem item)
        {
            RunOnUI(() =>
            {
                var existing = Items.FirstOrDefault(i => i.Id == item.Id);
                if (existing != null)
                {
                    existing.Title = item.Title;
                    existing.Description = item.Description;
                    existing.StartTime = item.StartTime;
                    existing.EndTime = item.EndTime;
                    existing.Category = item.Category;
                    existing.ColorHex = item.ColorHex;
                    existing.IsCompleted = item.IsCompleted;
                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }

        public void ClearCompleted()
        {
            RunOnUI(() =>
            {
                var completed = Items.Where(i => i.IsCompleted && i.IsToday).ToList();
                foreach (var item in completed)
                {
                    Items.Remove(item);
                }
                RefreshTodayItems();
                Save();
                ItemsChanged?.Invoke(this, EventArgs.Empty);
            });
        }

        private void RefreshTodayItems()
        {
            TodayItems.Clear();
            var todayList = Items
                .Where(i => i.StartTime.Date == DateTime.Today)
                .OrderBy(i => i.StartTime)
                .ToList();

            foreach (var item in todayList)
            {
                TodayItems.Add(item);
            }

            // Find next upcoming non-completed item for today
            var now = DateTime.Now;
            NextUpcomingItem = TodayItems
                .FirstOrDefault(i => !i.IsCompleted && (i.EndTime ?? i.StartTime.AddMinutes(30)) >= now);
        }

        private void CheckRemindersAndRefresh()
        {
            RefreshTodayItems();

            var now = DateTime.Now;
            var reminderThresholdMinutes = 10;

            foreach (var item in TodayItems)
            {
                if (!item.IsCompleted && !item.HasReminded)
                {
                    var timeUntil = item.StartTime - now;
                    // Trigger reminder when between 0 and 10 minutes before event start
                    if (timeUntil.TotalMinutes <= reminderThresholdMinutes && timeUntil.TotalMinutes >= -5)
                    {
                        item.HasReminded = true;
                        Save();
                        EventReminderTriggered?.Invoke(this, item);
                    }
                }
            }
        }

        public async Task SyncICalFeedAsync(string feedUrl)
        {
            if (string.IsNullOrWhiteSpace(feedUrl)) return;

            try
            {
                // Normalize webcal:// to https://
                string url = feedUrl.Trim();
                if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "https://" + url.Substring(9);
                }

                string icsContent = await HttpClient.GetStringAsync(url);
                var parsedEvents = ParseIcsContent(icsContent);

                RunOnUI(() =>
                {
                    // Remove previously synced external events
                    var externalItems = Items.Where(i => i.IsExternal).ToList();
                    foreach (var old in externalItems)
                    {
                        Items.Remove(old);
                    }

                    // Add freshly parsed external events
                    foreach (var item in parsedEvents)
                    {
                        Items.Add(item);
                    }

                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ScheduleService] iCal sync error: {ex.Message}");
            }
        }

        private static List<ScheduleItem> ParseIcsContent(string ics)
        {
            var result = new List<ScheduleItem>();
            if (string.IsNullOrWhiteSpace(ics)) return result;

            var lines = ics.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            bool inEvent = false;
            string title = string.Empty;
            string description = string.Empty;
            DateTime startTime = DateTime.MinValue;
            DateTime? endTime = null;

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    inEvent = true;
                    title = "Scheduled Event";
                    description = string.Empty;
                    startTime = DateTime.MinValue;
                    endTime = null;
                }
                else if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (inEvent && startTime != DateTime.MinValue)
                    {
                        result.Add(new ScheduleItem
                        {
                            Title = title,
                            Description = description,
                            StartTime = startTime,
                            EndTime = endTime,
                            Category = "Calendar",
                            ColorHex = "#BF5AF2",
                            IsExternal = true,
                            IsCompleted = false
                        });
                    }
                    inEvent = false;
                }
                else if (inEvent)
                {
                    if (line.StartsWith("SUMMARY:", StringComparison.OrdinalIgnoreCase))
                    {
                        title = line.Substring(8).Trim();
                    }
                    else if (line.StartsWith("DESCRIPTION:", StringComparison.OrdinalIgnoreCase))
                    {
                        description = line.Substring(12).Trim();
                    }
                    else if (line.StartsWith("DTSTART", StringComparison.OrdinalIgnoreCase))
                    {
                        var parts = line.Split(':');
                        if (parts.Length > 1 && TryParseIcsDate(parts[1], out var dt))
                        {
                            startTime = dt;
                        }
                    }
                    else if (line.StartsWith("DTEND", StringComparison.OrdinalIgnoreCase))
                    {
                        var parts = line.Split(':');
                        if (parts.Length > 1 && TryParseIcsDate(parts[1], out var dt))
                        {
                            endTime = dt;
                        }
                    }
                }
            }

            return result;
        }

        private static bool TryParseIcsDate(string raw, out DateTime date)
        {
            date = DateTime.MinValue;
            raw = raw.Trim().Replace("Z", "");
            if (DateTime.TryParseExact(raw, "yyyyMMddTHHmmss", null, System.Globalization.DateTimeStyles.AssumeLocal, out date))
            {
                return true;
            }
            if (DateTime.TryParseExact(raw, "yyyyMMdd", null, System.Globalization.DateTimeStyles.AssumeLocal, out date))
            {
                return true;
            }
            return DateTime.TryParse(raw, out date);
        }
    }
}
