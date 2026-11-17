using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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
        private DispatcherTimer? _periodicSyncTimer;
        private Func<string>? _feedUrlProvider;

        private static readonly HttpClient HttpClient;

        static ScheduleService()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
            };
            HttpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(20)
            };
            HttpClient.DefaultRequestHeaders.UserAgent.ParseAdd("DynamicIsland/2.0 (Windows NT 10.0; Win64; x64) ProductivitySuite/1.0");
        }

        public ObservableCollection<ScheduleItem> Items { get; } = new();
        public ObservableCollection<ScheduleItem> TodayItems { get; } = new();
        public ScheduleItem? NextUpcomingItem { get; private set; }
        public ScheduleItem? CurrentOngoingItem { get; private set; }

        public bool IsSyncing { get; private set; }
        public DateTime? LastSyncTime { get; private set; }
        public string? LastSyncStatus { get; private set; }
        public int ExternalEventsCount => Items.Count(i => i.IsExternal);

        public event EventHandler? ItemsChanged;
        public event EventHandler<ScheduleItem>? EventReminderTriggered;
        public event EventHandler? SyncStatusChanged;

        public IGoogleCalendarApiService? GoogleApiService { get; set; }
        public ISettingsService? SettingsService { get; set; }

        public ScheduleService(string? customPath = null, ISettingsService? settingsService = null, IGoogleCalendarApiService? googleApiService = null)
        {
            SettingsService = settingsService;
            GoogleApiService = googleApiService;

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

        public void StartPeriodicSync(int intervalMinutes, Func<string> getFeedUrl)
        {
            _feedUrlProvider = getFeedUrl;
            StopPeriodicSync();

            if (intervalMinutes <= 0) return;

            _periodicSyncTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(intervalMinutes)
            };
            _periodicSyncTimer.Tick += async (_, _) =>
            {
                if (GoogleApiService != null && SettingsService?.Settings?.IsGoogleCalendarEnabled == true)
                {
                    await SyncGoogleCalendarAsync();
                }

                string url = _feedUrlProvider?.Invoke() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(url))
                {
                    await SyncICalFeedAsync(url);
                }
            };
            _periodicSyncTimer.Start();
        }

        public void StopPeriodicSync()
        {
            if (_periodicSyncTimer != null)
            {
                _periodicSyncTimer.Stop();
                _periodicSyncTimer = null;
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

            // Asynchronously push to Google Calendar if enabled
            if (GoogleApiService != null &&
                SettingsService?.Settings?.IsGoogleCalendarEnabled == true &&
                SettingsService?.Settings?.AutoPushNewEventsToGoogle == true &&
                !item.IsExternal &&
                string.IsNullOrEmpty(item.GoogleEventId))
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        string? googleId = await GoogleApiService.PushEventAsync(item);
                        if (!string.IsNullOrEmpty(googleId))
                        {
                            RunOnUI(() =>
                            {
                                item.GoogleEventId = googleId;
                                item.IsSyncedToGoogle = true;
                                item.CloudSource = "Google Calendar";
                                Save();
                            });
                            LastSyncStatus = $"Event '{item.Title}' terkirim ke Google Calendar!";
                            SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                        }
                        else if (!string.IsNullOrEmpty(GoogleApiService.LastApiError))
                        {
                            LastSyncStatus = $"Gagal kirim ke Google: {GoogleApiService.LastApiError}";
                            SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[ScheduleService] Background Google push error: {ex.Message}");
                        LastSyncStatus = $"Gagal kirim ke Google: {ex.Message}";
                        SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }

        public void RemoveItem(string id)
        {
            ScheduleItem? existing = null;
            RunOnUI(() =>
            {
                existing = Items.FirstOrDefault(i => i.Id == id);
                if (existing != null)
                {
                    Items.Remove(existing);
                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
            });

            if (existing != null && !string.IsNullOrEmpty(existing.GoogleEventId) && GoogleApiService != null)
            {
                string googleId = existing.GoogleEventId;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await GoogleApiService.DeleteEventAsync(googleId);
                    }
                    catch { }
                });
            }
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
                    existing.Location = item.Location;
                    existing.GoogleEventId = item.GoogleEventId;
                    existing.IsSyncedToGoogle = item.IsSyncedToGoogle;
                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
            });

            if (!string.IsNullOrEmpty(item.GoogleEventId) && GoogleApiService != null)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await GoogleApiService.UpdateEventAsync(item);
                    }
                    catch { }
                });
            }
        }

        public async Task<bool> SyncGoogleCalendarAsync()
        {
            if (GoogleApiService == null || SettingsService?.Settings?.IsGoogleCalendarEnabled != true)
            {
                return false;
            }

            IsSyncing = true;
            LastSyncStatus = "Menyinkronkan Google Calendar...";
            SyncStatusChanged?.Invoke(this, EventArgs.Empty);

            try
            {
                // 1. Two-way sync: Push any local unsynced items to Google Calendar
                // Matches non-completed user items that haven't been pushed yet (including today and upcoming)
                var unsyncedLocalItems = Items
                    .Where(i => !i.IsExternal && string.IsNullOrEmpty(i.GoogleEventId) && !i.IsCompleted && i.StartTime >= DateTime.Today.AddDays(-3))
                    .ToList();

                int pushedCount = 0;
                string? pushError = null;

                foreach (var item in unsyncedLocalItems)
                {
                    try
                    {
                        string? googleId = await GoogleApiService.PushEventAsync(item);
                        if (!string.IsNullOrEmpty(googleId))
                        {
                            RunOnUI(() =>
                            {
                                item.GoogleEventId = googleId;
                                item.IsSyncedToGoogle = true;
                                item.CloudSource = "Google Calendar";
                            });
                            pushedCount++;
                        }
                        else if (!string.IsNullOrEmpty(GoogleApiService.LastApiError))
                        {
                            pushError = GoogleApiService.LastApiError;
                            System.Diagnostics.Debug.WriteLine($"[ScheduleService] Gagal push item '{item.Title}': {pushError}");
                        }
                    }
                    catch (Exception ex)
                    {
                        pushError = ex.Message;
                        System.Diagnostics.Debug.WriteLine($"[ScheduleService] Exception push item '{item.Title}': {ex.Message}");
                    }
                }

                // 2. Fetch upcoming events from Google Calendar
                var today = DateTime.Today;
                var events = await GoogleApiService.FetchUpcomingEventsAsync(today.AddDays(-7), today.AddDays(30));

                RunOnUI(() =>
                {
                    var completedIds = new HashSet<string>(
                        Items.Where(i => i.IsCompleted && (!string.IsNullOrEmpty(i.GoogleEventId) || !string.IsNullOrEmpty(i.Uid)))
                             .Select(i => !string.IsNullOrEmpty(i.GoogleEventId) ? i.GoogleEventId! : i.Uid));

                    // Remove existing external Google items to refresh
                    var toRemove = Items.Where(i => i.CloudSource == "Google Calendar" || (!string.IsNullOrEmpty(i.GoogleEventId) && i.IsExternal)).ToList();
                    foreach (var r in toRemove)
                    {
                        Items.Remove(r);
                    }

                    foreach (var item in events)
                    {
                        // Deduplication: if an item with this GoogleEventId was created locally and pushed, update it
                        var localMatch = Items.FirstOrDefault(i => !string.IsNullOrEmpty(i.GoogleEventId) && i.GoogleEventId == item.GoogleEventId);
                        if (localMatch != null)
                        {
                            localMatch.Title = item.Title;
                            localMatch.StartTime = item.StartTime;
                            localMatch.EndTime = item.EndTime;
                            localMatch.Location = item.Location;
                            localMatch.IsSyncedToGoogle = true;
                            localMatch.CloudSource = "Google Calendar";
                            continue;
                        }

                        if ((!string.IsNullOrEmpty(item.GoogleEventId) && completedIds.Contains(item.GoogleEventId)) ||
                            (!string.IsNullOrEmpty(item.Uid) && completedIds.Contains(item.Uid)))
                        {
                            item.IsCompleted = true;
                        }

                        Items.Add(item);
                    }

                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                });

                LastSyncTime = DateTime.Now;
                string syncTime = ScheduleItem.Use24HourFormat ? $"{LastSyncTime:HH:mm}" : $"{LastSyncTime:h:mm tt}";

                if (!string.IsNullOrEmpty(pushError) && pushedCount == 0 && unsyncedLocalItems.Count > 0)
                {
                    LastSyncStatus = $"Gagal kirim ke Google: {pushError}";
                    IsSyncing = false;
                    SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                    return false;
                }

                string pushMsg = pushedCount > 0 ? $", {pushedCount} event terkirim" : "";
                LastSyncStatus = $"Google Calendar tersinkron{pushMsg}! ({syncTime})";
                IsSyncing = false;
                SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ScheduleService] SyncGoogleCalendar error: {ex.Message}");
                LastSyncStatus = $"Gagal sync Google Calendar: {ex.Message}";
                IsSyncing = false;
                SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                return false;
            }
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

        public void SnoozeItem(string id, int minutes = 5)
        {
            RunOnUI(() =>
            {
                var existing = Items.FirstOrDefault(i => i.Id == id);
                if (existing != null)
                {
                    existing.SnoozedUntil = DateTime.Now.AddMinutes(minutes);
                    existing.HasReminded = false;
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                }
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

            // Find ongoing and next upcoming non-completed item for today
            var now = DateTime.Now;
            CurrentOngoingItem = TodayItems
                .FirstOrDefault(i => i.IsHappeningNow);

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
                if (item.IsCompleted) continue;

                // Check snoozed item
                if (item.SnoozedUntil.HasValue)
                {
                    if (now >= item.SnoozedUntil.Value)
                    {
                        item.SnoozedUntil = null;
                        item.HasReminded = true;
                        Save();
                        EventReminderTriggered?.Invoke(this, item);
                    }
                    continue;
                }

                if (!item.HasReminded)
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

        public async Task<bool> SyncICalFeedAsync(string feedUrl)
        {
            if (string.IsNullOrWhiteSpace(feedUrl))
            {
                LastSyncStatus = "URL kalender belum dikonfigurasi.";
                SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                return false;
            }

            IsSyncing = true;
            LastSyncStatus = "Menghubungkan ke server kalender...";
            SyncStatusChanged?.Invoke(this, EventArgs.Empty);

            try
            {
                string url = feedUrl.Trim();
                if (url.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "https://" + url.Substring(9);
                }
                else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.Contains("localhost"))
                {
                    // Prefer https if possible
                    url = "https://" + url.Substring(7);
                }

                using var response = await HttpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                string icsContent = await response.Content.ReadAsStringAsync();
                var parsedEvents = ParseIcsContent(icsContent);

                RunOnUI(() =>
                {
                    // Retain completed state of previously synced items matching same UID or Title+Time
                    var existingCompletedUids = Items
                        .Where(i => i.IsExternal && i.IsCompleted)
                        .Select(i => !string.IsNullOrEmpty(i.Uid) ? i.Uid : $"{i.Title}_{i.StartTime:s}")
                        .ToHashSet();

                    // Remove previously synced external events
                    var externalItems = Items.Where(i => i.IsExternal).ToList();
                    foreach (var old in externalItems)
                    {
                        Items.Remove(old);
                    }

                    // Add freshly parsed external events
                    foreach (var item in parsedEvents)
                    {
                        string key = !string.IsNullOrEmpty(item.Uid) ? item.Uid : $"{item.Title}_{item.StartTime:s}";
                        if (existingCompletedUids.Contains(key))
                        {
                            item.IsCompleted = true;
                        }
                        Items.Add(item);
                    }

                    RefreshTodayItems();
                    Save();
                    ItemsChanged?.Invoke(this, EventArgs.Empty);
                });

                LastSyncTime = DateTime.Now;
                string syncTime = ScheduleItem.Use24HourFormat ? $"{LastSyncTime:HH:mm}" : $"{LastSyncTime:h:mm tt}";
                LastSyncStatus = $"Berhasil! {parsedEvents.Count} event dimuat ({syncTime})";
                IsSyncing = false;
                SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ScheduleService] iCal sync error: {ex.Message}");
                LastSyncStatus = $"Gagal: {ex.Message}";
                IsSyncing = false;
                SyncStatusChanged?.Invoke(this, EventArgs.Empty);
                return false;
            }
        }

        /// <summary>
        /// RFC 5545 iCalendar format parser with line unfolding and recurrence rule evaluation.
        /// </summary>
        public static List<ScheduleItem> ParseIcsContent(string ics)
        {
            var result = new List<ScheduleItem>();
            if (string.IsNullOrWhiteSpace(ics)) return result;

            // 1. Unfold lines according to RFC 5545 (lines beginning with space or tab continue previous line)
            string unfolded = Regex.Replace(ics, @"(\r\n|\r|\n)[ \t]", "");
            var lines = unfolded.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            bool inEvent = false;
            string title = string.Empty;
            string description = string.Empty;
            string location = string.Empty;
            string uid = string.Empty;
            string status = string.Empty;
            string rrule = string.Empty;
            DateTime rawStartTime = DateTime.MinValue;
            DateTime? rawEndTime = null;
            bool isAllDay = false;

            var today = DateTime.Today;

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();

                if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    inEvent = true;
                    title = "Scheduled Event";
                    description = string.Empty;
                    location = string.Empty;
                    uid = string.Empty;
                    status = string.Empty;
                    rrule = string.Empty;
                    rawStartTime = DateTime.MinValue;
                    rawEndTime = null;
                    isAllDay = false;
                }
                else if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    if (inEvent && rawStartTime != DateTime.MinValue && !status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase))
                    {
                        var eventInstances = EvaluateEventInstances(
                            title, description, location, uid, rrule, rawStartTime, rawEndTime, isAllDay, today);

                        foreach (var inst in eventInstances)
                        {
                            result.Add(inst);
                        }
                    }
                    inEvent = false;
                }
                else if (inEvent)
                {
                    if (line.StartsWith("SUMMARY", StringComparison.OrdinalIgnoreCase))
                    {
                        title = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("DESCRIPTION", StringComparison.OrdinalIgnoreCase))
                    {
                        description = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("LOCATION", StringComparison.OrdinalIgnoreCase))
                    {
                        location = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("UID", StringComparison.OrdinalIgnoreCase))
                    {
                        uid = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("STATUS", StringComparison.OrdinalIgnoreCase))
                    {
                        status = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("RRULE", StringComparison.OrdinalIgnoreCase))
                    {
                        rrule = ExtractPropertyValue(line);
                    }
                    else if (line.StartsWith("DTSTART", StringComparison.OrdinalIgnoreCase))
                    {
                        if (TryParseIcsDateTime(line, out var dt, out bool allDay))
                        {
                            rawStartTime = dt;
                            isAllDay = allDay;
                        }
                    }
                    else if (line.StartsWith("DTEND", StringComparison.OrdinalIgnoreCase))
                    {
                        if (TryParseIcsDateTime(line, out var dt, out _))
                        {
                            rawEndTime = dt;
                        }
                    }
                }
            }

            return result;
        }

        private static string ExtractPropertyValue(string line)
        {
            int colonIndex = line.IndexOf(':');
            if (colonIndex < 0 || colonIndex >= line.Length - 1) return string.Empty;

            string value = line.Substring(colonIndex + 1).Trim();
            // Unescape iCalendar characters
            return value
                .Replace(@"\,", ",")
                .Replace(@"\;", ";")
                .Replace(@"\\", @"\")
                .Replace(@"\n", Environment.NewLine)
                .Replace(@"\N", Environment.NewLine);
        }

        private static bool TryParseIcsDateTime(string line, out DateTime date, out bool isAllDay)
        {
            date = DateTime.MinValue;
            isAllDay = false;

            int colonIndex = line.IndexOf(':');
            if (colonIndex < 0 || colonIndex >= line.Length - 1) return false;

            string header = line.Substring(0, colonIndex).ToUpperInvariant();
            string raw = line.Substring(colonIndex + 1).Trim();

            if (header.Contains("VALUE=DATE") || raw.Length == 8)
            {
                isAllDay = true;
                if (DateTime.TryParseExact(raw, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                {
                    date = d;
                    return true;
                }
            }

            if (raw.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            {
                string utcString = raw.TrimEnd('Z', 'z');
                if (DateTime.TryParseExact(utcString, "yyyyMMddTHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dtUtc))
                {
                    date = DateTime.SpecifyKind(dtUtc, DateTimeKind.Utc).ToLocalTime();
                    return true;
                }
            }

            if (DateTime.TryParseExact(raw, "yyyyMMddTHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dtLocal))
            {
                date = dtLocal;
                return true;
            }

            return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out date);
        }

        private static List<ScheduleItem> EvaluateEventInstances(
            string title,
            string description,
            string location,
            string uid,
            string rrule,
            DateTime startTime,
            DateTime? endTime,
            bool isAllDay,
            DateTime today)
        {
            var list = new List<ScheduleItem>();
            TimeSpan duration = endTime.HasValue && endTime > startTime ? endTime.Value - startTime : TimeSpan.FromMinutes(30);

            // 1. Single non-recurring event
            if (string.IsNullOrWhiteSpace(rrule))
            {
                // Accept event if it's for today, or upcoming within the current week
                if (startTime.Date >= today && startTime.Date <= today.AddDays(7))
                {
                    list.Add(CreateScheduleItem(title, description, location, uid, startTime, endTime, isAllDay));
                }
                return list;
            }

            // 2. Recurring event with RRULE
            var ruleMap = ParseRrule(rrule);
            if (!ruleMap.TryGetValue("FREQ", out string? freq)) return list;

            // Check UNTIL date if defined
            if (ruleMap.TryGetValue("UNTIL", out string? untilRaw))
            {
                if (TryParseIcsDateTime("UNTIL:" + untilRaw, out var untilDate, out _))
                {
                    if (untilDate < today)
                    {
                        // Recurrence has already ended
                        return list;
                    }
                }
            }

            bool occursToday = false;
            string freqUpper = freq.ToUpperInvariant();

            if (freqUpper == "DAILY")
            {
                occursToday = startTime.Date <= today;
            }
            else if (freqUpper == "WEEKLY")
            {
                if (ruleMap.TryGetValue("BYDAY", out string? byDay))
                {
                    string currentDayAbbr = GetDayOfWeekAbbr(today.DayOfWeek);
                    occursToday = startTime.Date <= today && byDay.ToUpperInvariant().Contains(currentDayAbbr);
                }
                else
                {
                    occursToday = startTime.Date <= today && startTime.DayOfWeek == today.DayOfWeek;
                }
            }
            else if (freqUpper == "MONTHLY")
            {
                occursToday = startTime.Date <= today && startTime.Day == today.Day;
            }

            if (occursToday)
            {
                DateTime projectedStart = isAllDay ? today : today.Add(startTime.TimeOfDay);
                DateTime projectedEnd = projectedStart.Add(duration);
                list.Add(CreateScheduleItem(title, description, location, uid, projectedStart, projectedEnd, isAllDay));
            }

            return list;
        }

        private static ScheduleItem CreateScheduleItem(
            string title,
            string description,
            string location,
            string uid,
            DateTime start,
            DateTime? end,
            bool isAllDay)
        {
            string color = "#BF5AF2"; // iOS / Mac calendar purple
            if (title.IndexOf("Meeting", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("Sync", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                color = "#FF9F0A"; // Meeting amber
            }
            else if (title.IndexOf("Deadline", StringComparison.OrdinalIgnoreCase) >= 0 || title.IndexOf("Quiz", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                color = "#FF453A"; // Coral Red
            }

            return new ScheduleItem
            {
                Title = title,
                Description = description,
                Location = location,
                Uid = uid,
                StartTime = start,
                EndTime = end,
                Category = isAllDay ? "All-Day" : "Calendar",
                ColorHex = color,
                IsExternal = true,
                CloudSource = "Cloud Calendar",
                IsCompleted = false
            };
        }

        private static Dictionary<string, string> ParseRrule(string rrule)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var pairs = rrule.Split(';');
            foreach (var pair in pairs)
            {
                var kv = pair.Split('=');
                if (kv.Length == 2)
                {
                    dict[kv[0].Trim()] = kv[1].Trim();
                }
            }
            return dict;
        }

        private static string GetDayOfWeekAbbr(DayOfWeek day)
        {
            return day switch
            {
                DayOfWeek.Monday => "MO",
                DayOfWeek.Tuesday => "TU",
                DayOfWeek.Wednesday => "WE",
                DayOfWeek.Thursday => "TH",
                DayOfWeek.Friday => "FR",
                DayOfWeek.Saturday => "SA",
                DayOfWeek.Sunday => "SU",
                _ => ""
            };
        }

        public void Dispose()
        {
            try
            {
                _reminderTimer?.Stop();
                StopPeriodicSync();
            }
            catch { }
        }
    }
}
