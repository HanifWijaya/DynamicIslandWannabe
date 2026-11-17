using System;
using System.Threading.Tasks;

namespace DynamicIsland.Services
{
    public interface IWeatherService : IDisposable
    {
        string TemperatureText { get; }
        string ConditionText { get; }
        string WeatherSummary { get; }
        string LocationName { get; }
        string WeatherIconKey { get; }
        bool IsLoaded { get; }

        event EventHandler? WeatherUpdated;

        void Start();
        void Stop();
        Task RefreshWeatherAsync(bool force = false);
    }
}
