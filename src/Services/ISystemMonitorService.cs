using System;

namespace DynamicIsland.Services
{
    public class SystemStatsEventArgs : EventArgs
    {
        public int CpuPercent { get; init; }
        public int RamPercent { get; init; }
        public double RamUsedGb { get; init; }
        public double RamTotalGb { get; init; }
        public string SummaryText => $"⚡ {CpuPercent}%  •  🧠 {RamPercent}%";
    }

    public interface ISystemMonitorService : IDisposable
    {
        int CpuPercent { get; }
        int RamPercent { get; }
        double RamUsedGb { get; }
        double RamTotalGb { get; }
        string SummaryText { get; }

        event EventHandler<SystemStatsEventArgs>? StatsUpdated;

        void Start();
        void Stop();
        void RefreshNow();
    }
}
