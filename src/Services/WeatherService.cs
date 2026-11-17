using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DynamicIsland.Services
{
    public class WeatherService : IWeatherService
    {
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(5)
        };

        private Timer? _timer;
        private DateTime _lastFetchTime = DateTime.MinValue;
        private double _lat = -6.2088; // Default Jakarta
        private double _lon = 106.8456;
        private string _locationName = "Jakarta";
        private bool _hasLocated;

        public string TemperatureText { get; private set; } = "28°C";
        public string ConditionText { get; private set; } = "Cerah Berawan";
        public string WeatherSummary => $"{GetWeatherEmoji(WeatherCode)} {TemperatureText}";
        public string LocationName => _locationName;
        public string WeatherIconKey { get; private set; } = "CloudSunIconGeometry";
        public int WeatherCode { get; private set; } = 2;
        public bool IsLoaded { get; private set; }

        public event EventHandler? WeatherUpdated;

        public WeatherService()
        {
            if (!HttpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                HttpClient.DefaultRequestHeaders.Add("User-Agent", "DynamicIslandWindows/1.0");
            }
        }

        public void Start()
        {
            if (_timer == null)
            {
                _timer = new Timer(async _ => await RefreshWeatherAsync(), null, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(30));
            }
        }

        public void Stop()
        {
            _timer?.Dispose();
            _timer = null;
        }

        public async Task RefreshWeatherAsync() => await RefreshWeatherAsync(false);

        public async Task RefreshWeatherAsync(bool force)
        {
            if (!force && DateTime.UtcNow - _lastFetchTime < TimeSpan.FromMinutes(10) && IsLoaded)
            {
                return;
            }

            try
            {
                if (!_hasLocated)
                {
                    await EnsureLocationAsync();
                }

                string url = $"https://api.open-meteo.com/v1/forecast?latitude={_lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}&longitude={_lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}&current=temperature_2m,weather_code";
                using var response = await HttpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    using var stream = await response.Content.ReadAsStreamAsync();
                    using var doc = await JsonDocument.ParseAsync(stream);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("current", out var current))
                    {
                        if (current.TryGetProperty("temperature_2m", out var tempProp))
                        {
                            double temp = Math.Round(tempProp.GetDouble());
                            TemperatureText = $"{temp}°C";
                        }

                        if (current.TryGetProperty("weather_code", out var codeProp))
                        {
                            WeatherCode = codeProp.GetInt32();
                            ConditionText = GetConditionDescription(WeatherCode);
                            WeatherIconKey = GetWeatherIconKey(WeatherCode);
                        }

                        IsLoaded = true;
                        _lastFetchTime = DateTime.UtcNow;
                        WeatherUpdated?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WeatherService] Error: {ex.Message}");
            }
        }

        private async Task EnsureLocationAsync()
        {
            if (_hasLocated) return;
            _hasLocated = true;

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var geoJson = await HttpClient.GetStringAsync("http://ip-api.com/json/?fields=lat,lon,city", cts.Token);
                using var doc = JsonDocument.Parse(geoJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("lat", out var latProp) && root.TryGetProperty("lon", out var lonProp))
                {
                    _lat = latProp.GetDouble();
                    _lon = lonProp.GetDouble();
                    if (root.TryGetProperty("city", out var cityProp))
                    {
                        _locationName = cityProp.GetString() ?? _locationName;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WeatherService] Geolocation fetch notice: {ex.Message}");
            }
        }

        private static string GetConditionDescription(int code) => code switch
        {
            0 => "Cerah",
            1 or 2 or 3 => "Sebagian Berawan",
            45 or 48 => "Berkabut",
            51 or 53 or 55 => "Gerimis",
            61 or 63 or 65 => "Hujan",
            71 or 73 or 75 => "Salju",
            80 or 81 or 82 => "Hujan Deras",
            95 or 96 or 99 => "Badai Petir",
            _ => "Cerah Berawan"
        };

        private static string GetWeatherEmoji(int code) => code switch
        {
            0 => "☀️",
            1 or 2 or 3 => "⛅",
            45 or 48 => "🌫️",
            51 or 53 or 55 or 61 or 63 or 65 or 80 or 81 or 82 => "🌧️",
            71 or 73 or 75 => "❄️",
            95 or 96 or 99 => "⛈️",
            _ => "⛅"
        };

        private static string GetWeatherIconKey(int code) => code switch
        {
            0 => "SunIconGeometry",
            1 or 2 or 3 => "CloudSunIconGeometry",
            51 or 53 or 55 or 61 or 63 or 65 or 80 or 81 or 82 => "RainIconGeometry",
            _ => "CloudSunIconGeometry"
        };

        public void Dispose()
        {
            Stop();
        }
    }
}
