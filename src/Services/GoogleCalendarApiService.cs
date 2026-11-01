using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class GoogleCalendarApiService : IGoogleCalendarApiService
    {
        private const string BaseApiUrl = "https://www.googleapis.com/calendar/v3/calendars";

        private readonly IGoogleCalendarAuthService _authService;
        private readonly ISettingsService _settingsService;
        private readonly HttpClient _httpClient;

        public GoogleCalendarApiService(
            IGoogleCalendarAuthService authService,
            ISettingsService settingsService,
            HttpClient? httpClient = null)
        {
            _authService = authService ?? throw new ArgumentNullException(nameof(authService));
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        }

        private string GetCalendarId()
        {
            string id = _settingsService.Settings.GoogleCalendarId;
            return string.IsNullOrWhiteSpace(id) ? "primary" : id.Trim();
        }

        public async Task<string?> PushEventAsync(ScheduleItem item, CancellationToken cancellationToken = default)
        {
            if (item == null) return null;

            string? accessToken = await _authService.GetValidAccessTokenAsync(cancellationToken);
            if (string.IsNullOrEmpty(accessToken))
            {
                Debug.WriteLine("[GoogleCalendarApiService] PushEventAsync: No valid access token available.");
                return null;
            }

            string calendarId = Uri.EscapeDataString(GetCalendarId());
            string url = $"{BaseApiUrl}/{calendarId}/events";

            var payload = new Dictionary<string, object?>
            {
                ["summary"] = item.Title,
                ["description"] = string.IsNullOrWhiteSpace(item.Description)
                    ? "Dibuat via Dynamic Island for Windows"
                    : item.Description,
                ["start"] = new Dictionary<string, string>
                {
                    ["dateTime"] = item.StartTime.ToString("yyyy-MM-ddTHH:mm:sszzz")
                },
                ["end"] = new Dictionary<string, string>
                {
                    ["dateTime"] = (item.EndTime ?? item.StartTime.AddMinutes(45)).ToString("yyyy-MM-ddTHH:mm:sszzz")
                }
            };

            if (!string.IsNullOrWhiteSpace(item.Location))
            {
                payload["location"] = item.Location;
            }

            try
            {
                string jsonPayload = JsonSerializer.Serialize(payload);
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                string responseBody = await resp.Content.ReadAsStringAsync(cancellationToken);

                if (!resp.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[GoogleCalendarApiService] PushEventAsync failed ({resp.StatusCode}): {responseBody}");
                    return null;
                }

                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("id", out var idProp))
                {
                    string? googleEventId = idProp.GetString();
                    Debug.WriteLine($"[GoogleCalendarApiService] PushEventAsync succeeded: Google Event ID = {googleEventId}");
                    return googleEventId;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarApiService] PushEventAsync exception: {ex.Message}");
            }

            return null;
        }

        public async Task<bool> UpdateEventAsync(ScheduleItem item, CancellationToken cancellationToken = default)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.GoogleEventId)) return false;

            string? accessToken = await _authService.GetValidAccessTokenAsync(cancellationToken);
            if (string.IsNullOrEmpty(accessToken)) return false;

            string calendarId = Uri.EscapeDataString(GetCalendarId());
            string eventId = Uri.EscapeDataString(item.GoogleEventId);
            string url = $"{BaseApiUrl}/{calendarId}/events/{eventId}";

            var payload = new Dictionary<string, object?>
            {
                ["summary"] = item.Title,
                ["description"] = item.Description,
                ["start"] = new Dictionary<string, string>
                {
                    ["dateTime"] = item.StartTime.ToString("yyyy-MM-ddTHH:mm:sszzz")
                },
                ["end"] = new Dictionary<string, string>
                {
                    ["dateTime"] = (item.EndTime ?? item.StartTime.AddMinutes(45)).ToString("yyyy-MM-ddTHH:mm:sszzz")
                }
            };

            if (!string.IsNullOrWhiteSpace(item.Location))
            {
                payload["location"] = item.Location;
            }

            try
            {
                string jsonPayload = JsonSerializer.Serialize(payload);
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"), url)
                {
                    Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                return resp.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarApiService] UpdateEventAsync exception: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> DeleteEventAsync(string googleEventId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(googleEventId)) return false;

            string? accessToken = await _authService.GetValidAccessTokenAsync(cancellationToken);
            if (string.IsNullOrEmpty(accessToken)) return false;

            string calendarId = Uri.EscapeDataString(GetCalendarId());
            string eventId = Uri.EscapeDataString(googleEventId);
            string url = $"{BaseApiUrl}/{calendarId}/events/{eventId}";

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Delete, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                // 204 No Content, 404 Not Found, or 410 Gone means the event is no longer on Google Calendar
                return resp.IsSuccessStatusCode ||
                       resp.StatusCode == HttpStatusCode.NotFound ||
                       resp.StatusCode == HttpStatusCode.Gone;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarApiService] DeleteEventAsync exception: {ex.Message}");
                return false;
            }
        }

        public async Task<List<ScheduleItem>> FetchUpcomingEventsAsync(DateTime timeMin, DateTime timeMax, CancellationToken cancellationToken = default)
        {
            var results = new List<ScheduleItem>();

            string? accessToken = await _authService.GetValidAccessTokenAsync(cancellationToken);
            if (string.IsNullOrEmpty(accessToken)) return results;

            string calendarId = Uri.EscapeDataString(GetCalendarId());
            string timeMinIso = timeMin.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");
            string timeMaxIso = timeMax.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");

            string url = $"{BaseApiUrl}/{calendarId}/events?timeMin={Uri.EscapeDataString(timeMinIso)}&timeMax={Uri.EscapeDataString(timeMaxIso)}&singleEvents=true&orderBy=startTime&maxResults=100";

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                if (!resp.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[GoogleCalendarApiService] FetchUpcomingEventsAsync failed ({resp.StatusCode})");
                    return results;
                }

                string json = await resp.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("items", out var itemsElement) &&
                    itemsElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var itemElem in itemsElement.EnumerateArray())
                    {
                        // Skip cancelled events
                        if (itemElem.TryGetProperty("status", out var statusProp) &&
                            statusProp.GetString()?.Equals("cancelled", StringComparison.OrdinalIgnoreCase) == true)
                        {
                            continue;
                        }

                        string id = itemElem.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                        string summary = itemElem.TryGetProperty("summary", out var sumProp) ? sumProp.GetString() ?? "(Tanpa Judul)" : "(Tanpa Judul)";
                        string description = itemElem.TryGetProperty("description", out var descProp) ? descProp.GetString() ?? "" : "";
                        string location = itemElem.TryGetProperty("location", out var locProp) ? locProp.GetString() ?? "" : "";

                        string meetingLink = "";
                        if (itemElem.TryGetProperty("hangoutLink", out var hgProp))
                        {
                            meetingLink = hgProp.GetString() ?? "";
                        }

                        DateTime start = DateTime.MinValue;
                        DateTime? end = null;

                        if (itemElem.TryGetProperty("start", out var startObj))
                        {
                            if (startObj.TryGetProperty("dateTime", out var dtProp) && DateTime.TryParse(dtProp.GetString(), out var parsedStart))
                            {
                                start = parsedStart.ToLocalTime();
                            }
                            else if (startObj.TryGetProperty("date", out var dProp) && DateTime.TryParse(dProp.GetString(), out var parsedDate))
                            {
                                start = parsedDate.Date;
                            }
                        }

                        if (itemElem.TryGetProperty("end", out var endObj))
                        {
                            if (endObj.TryGetProperty("dateTime", out var dtProp) && DateTime.TryParse(dtProp.GetString(), out var parsedEnd))
                            {
                                end = parsedEnd.ToLocalTime();
                            }
                            else if (endObj.TryGetProperty("date", out var dProp) && DateTime.TryParse(dProp.GetString(), out var parsedDate))
                            {
                                end = parsedDate.Date;
                            }
                        }

                        if (start == DateTime.MinValue) continue;

                        string category = "General";
                        string titleLower = summary.ToLowerInvariant();
                        if (titleLower.Contains("meet") || titleLower.Contains("zoom") || titleLower.Contains("sync") || !string.IsNullOrEmpty(meetingLink))
                        {
                            category = "Meeting";
                        }
                        else if (titleLower.Contains("work") || titleLower.Contains("kerja") || titleLower.Contains("task"))
                        {
                            category = "Work";
                        }
                        else if (titleLower.Contains("focus") || titleLower.Contains("fokus"))
                        {
                            category = "Focus";
                        }

                        string colorHex = category switch
                        {
                            "Meeting" => "#FF9F0A",
                            "Work" => "#0A84FF",
                            "Focus" => "#30D158",
                            _ => "#0A84FF"
                        };

                        var scheduleItem = new ScheduleItem
                        {
                            Title = summary,
                            Description = description,
                            Location = location,
                            StartTime = start,
                            EndTime = end ?? start.AddMinutes(45),
                            Category = category,
                            ColorHex = colorHex,
                            GoogleEventId = id,
                            Uid = id,
                            IsExternal = true,
                            CloudSource = "Google Calendar",
                            IsSyncedToGoogle = true
                        };

                        results.Add(scheduleItem);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleCalendarApiService] FetchUpcomingEventsAsync exception: {ex.Message}");
            }

            return results;
        }
    }
}
