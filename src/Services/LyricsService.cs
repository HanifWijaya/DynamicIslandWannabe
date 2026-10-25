using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public class LyricsService : ILyricsService
    {
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(6)
        };

        private static readonly Regex LrcLineRegex = new(
            @"^\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\](.*)$",
            RegexOptions.Compiled);

        private readonly Dictionary<string, SongLyrics> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _cacheKeys = new();
        private const int MaxCacheSize = 5;
        private readonly object _cacheLock = new();

        static LyricsService()
        {
            if (!HttpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                HttpClient.DefaultRequestHeaders.Add("User-Agent", "DynamicIslandWindows/1.0 (https://github.com/test-dynamicisland)");
            }
        }

        public async Task<SongLyrics?> GetLyricsAsync(string title, string artist, TimeSpan duration, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;

            string cacheKey = $"{artist.Trim()} - {title.Trim()}";

            lock (_cacheLock)
            {
                if (_cache.TryGetValue(cacheKey, out var cached))
                {
                    return cached;
                }
            }

            try
            {
                // 1. Try exact match query
                var lyrics = await QueryLrclibAsync(title, artist, (int)duration.TotalSeconds, cancellationToken);

                // 2. Fallback: Clean title (e.g. remove " - Remastered", "(feat. ...)") and retry
                if (lyrics == null)
                {
                    string cleanedTitle = CleanTitle(title);
                    if (!string.Equals(cleanedTitle, title, StringComparison.OrdinalIgnoreCase))
                    {
                        lyrics = await QueryLrclibAsync(cleanedTitle, artist, (int)duration.TotalSeconds, cancellationToken);
                    }
                }

                if (lyrics != null)
                {
                    lock (_cacheLock)
                    {
                        if (!_cache.ContainsKey(cacheKey))
                        {
                            if (_cacheKeys.Count >= MaxCacheSize)
                            {
                                var oldestKey = _cacheKeys.First?.Value;
                                if (oldestKey != null)
                                {
                                    _cache.Remove(oldestKey);
                                    _cacheKeys.RemoveFirst();
                                }
                            }
                            _cache[cacheKey] = lyrics;
                            _cacheKeys.AddLast(cacheKey);
                        }
                    }
                }

                return lyrics;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LyricsService] Error fetching lyrics: {ex.Message}");
                return null;
            }
        }

        private static async Task<SongLyrics?> QueryLrclibAsync(string title, string artist, int durationSeconds, CancellationToken ct)
        {
            try
            {
                string url = $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
                if (durationSeconds > 0)
                {
                    url += $"&duration={durationSeconds}";
                }

                using var response = await HttpClient.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var jsonDoc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                var root = jsonDoc.RootElement;

                bool instrumental = root.TryGetProperty("instrumental", out var instProp) && instProp.GetBoolean();
                string syncedLyrics = root.TryGetProperty("syncedLyrics", out var syncedProp) ? syncedProp.GetString() ?? "" : "";
                string plainLyrics = root.TryGetProperty("plainLyrics", out var plainProp) ? plainProp.GetString() ?? "" : "";

                var lines = ParseLrcLyrics(syncedLyrics, plainLyrics);

                return new SongLyrics
                {
                    TrackTitle = title,
                    ArtistName = artist,
                    IsInstrumental = instrumental,
                    Lines = lines
                };
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LyricsService] Query Error: {ex.Message}");
                return null;
            }
        }

        private static IReadOnlyList<LyricLine> ParseLrcLyrics(string syncedLyrics, string plainLyrics)
        {
            var lines = new List<LyricLine>();

            if (!string.IsNullOrWhiteSpace(syncedLyrics))
            {
                var rawLines = syncedLyrics.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rawLine in rawLines)
                {
                    var match = LrcLineRegex.Match(rawLine.Trim());
                    if (match.Success)
                    {
                        int min = int.Parse(match.Groups[1].Value);
                        int sec = int.Parse(match.Groups[2].Value);
                        int ms = 0;
                        if (match.Groups[3].Success)
                        {
                            string msStr = match.Groups[3].Value.PadRight(3, '0')[..3];
                            ms = int.Parse(msStr);
                        }

                        var timestamp = new TimeSpan(0, 0, min, sec, ms);
                        string text = match.Groups[4].Value.Trim();
                        lines.Add(new LyricLine(timestamp, text));
                    }
                }
            }

            // Fallback to plain lyrics if syncedLyrics were empty or not timestamped
            if (lines.Count == 0 && !string.IsNullOrWhiteSpace(plainLyrics))
            {
                var plainLines = plainLyrics.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < plainLines.Length; i++)
                {
                    lines.Add(new LyricLine(TimeSpan.FromSeconds(i * 4), plainLines[i].Trim()));
                }
            }

            return lines;
        }

        private static string CleanTitle(string title)
        {
            // Remove " - Remastered...", "(feat. ...)", "[...]"
            int featIdx = title.IndexOf("(feat", StringComparison.OrdinalIgnoreCase);
            if (featIdx > 0) title = title[..featIdx].Trim();

            int dashIdx = title.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx > 0) title = title[..dashIdx].Trim();

            int bracketIdx = title.IndexOf('[', StringComparison.Ordinal);
            if (bracketIdx > 0) title = title[..bracketIdx].Trim();

            return title;
        }
    }
}
