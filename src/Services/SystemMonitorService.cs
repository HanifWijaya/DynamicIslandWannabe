using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

namespace DynamicIsland.Services
{
    public class SystemMonitorService : ISystemMonitorService
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        private Timer? _timer;
        private ulong _prevIdleTime;
        private ulong _prevKernelTime;
        private ulong _prevUserTime;
        private bool _isFirstSample = true;
        private readonly MEMORYSTATUSEX _memStatus = new();

        public int CpuPercent { get; private set; }
        public int RamPercent { get; private set; }
        public double RamUsedGb { get; private set; }
        public double RamTotalGb { get; private set; }
        public string SummaryText => $"⚡ {CpuPercent}%  •  🧠 {RamPercent}%";

        public event EventHandler<SystemStatsEventArgs>? StatsUpdated;

        public SystemMonitorService()
        {
            // Initial sample
            Sample();
        }

        public void Start()
        {
            if (_timer == null)
            {
                _timer = new Timer(_ => Sample(), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2));
            }
        }

        public void Stop()
        {
            _timer?.Dispose();
            _timer = null;
        }

        public void RefreshNow()
        {
            Sample();
        }

        private void Sample()
        {
            try
            {
                // 1. Sample RAM
                if (GlobalMemoryStatusEx(_memStatus))
                {
                    RamPercent = (int)Math.Clamp(_memStatus.dwMemoryLoad, 0, 100);
                    RamTotalGb = Math.Round(_memStatus.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    double usedBytes = _memStatus.ullTotalPhys > _memStatus.ullAvailPhys ? _memStatus.ullTotalPhys - _memStatus.ullAvailPhys : 0;
                    RamUsedGb = Math.Round(usedBytes / (1024.0 * 1024.0 * 1024.0), 1);
                }

                // 2. Sample CPU
                if (GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
                {
                    ulong idle = FileTimeToUInt64(idleFt);
                    ulong kernel = FileTimeToUInt64(kernelFt);
                    ulong user = FileTimeToUInt64(userFt);

                    if (!_isFirstSample)
                    {
                        ulong dIdle = idle > _prevIdleTime ? idle - _prevIdleTime : 0;
                        ulong dKernel = kernel > _prevKernelTime ? kernel - _prevKernelTime : 0;
                        ulong dUser = user > _prevUserTime ? user - _prevUserTime : 0;
                        ulong dTotal = dKernel + dUser; // Note: In Windows GetSystemTimes, dKernel already includes dIdle!

                        if (dTotal > 0)
                        {
                            ulong active = dTotal > dIdle ? dTotal - dIdle : 0;
                            CpuPercent = (int)Math.Clamp((active * 100) / dTotal, 0, 100);
                        }
                    }

                    _prevIdleTime = idle;
                    _prevKernelTime = kernel;
                    _prevUserTime = user;
                    _isFirstSample = false;
                }

                StatsUpdated?.Invoke(this, new SystemStatsEventArgs
                {
                    CpuPercent = CpuPercent,
                    RamPercent = RamPercent,
                    RamUsedGb = RamUsedGb,
                    RamTotalGb = RamTotalGb
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SystemMonitorService] Error: {ex.Message}");
            }
        }

        private static ulong FileTimeToUInt64(FILETIME ft)
        {
            return ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
