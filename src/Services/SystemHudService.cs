using System;
using System.Diagnostics;
using Windows.System.Power;

namespace DynamicIsland.Services
{
    public enum HudType
    {
        Volume,
        Brightness,
        BatteryCharging,
        BatteryUnplugged,
        BatteryLow,
        CapsLock
    }

    public class HudNotificationEventArgs : EventArgs
    {
        public HudType Type { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public int ValuePercent { get; }
        public bool IsMuted { get; }
        public bool IsActive { get; }
        public TimeSpan Duration { get; }

        public HudNotificationEventArgs(
            HudType type,
            string title,
            string subtitle,
            int valuePercent = 0,
            bool isMuted = false,
            bool isActive = false,
            TimeSpan? duration = null)
        {
            Type = type;
            Title = title;
            Subtitle = subtitle;
            ValuePercent = valuePercent;
            IsMuted = isMuted;
            IsActive = isActive;
            Duration = duration ?? TimeSpan.FromMilliseconds(1800);
        }
    }

    public class SystemHudService : IDisposable
    {
        private readonly AudioEndpointService _audioService;
        private readonly KeyboardHookService _keyboardHook;
        private BatteryStatus _lastBatteryStatus;
        private int _simulatedBrightness = 70;
        private bool _disposed;

        public AudioEndpointService Audio => _audioService;
        public event EventHandler<HudNotificationEventArgs>? HudNotificationRequested;

        public SystemHudService(AudioEndpointService? audioService = null)
        {
            _audioService = audioService ?? new AudioEndpointService();
            _keyboardHook = new KeyboardHookService();

            _audioService.VolumeChanged += AudioService_VolumeChanged;
            _keyboardHook.CapsLockChanged += KeyboardHook_CapsLockChanged;

            InitializePowerMonitoring();
        }

        private void AudioService_VolumeChanged(object? sender, VolumeChangedEventArgs e)
        {
            string title = e.IsMuted ? "MUTED" : $"{e.VolumePercent}%";
            string subtitle = e.IsMuted ? "Volume Muted" : "Volume";

            HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                HudType.Volume,
                title,
                subtitle,
                valuePercent: e.VolumePercent,
                isMuted: e.IsMuted,
                duration: TimeSpan.FromMilliseconds(1800)
            ));
        }

        private void KeyboardHook_CapsLockChanged(object? sender, bool isCapsLockOn)
        {
            string title = isCapsLockOn ? "CAPS LOCK ON" : "CAPS LOCK OFF";
            string subtitle = isCapsLockOn ? "Capital letters enabled" : "Standard lowercase";

            HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                HudType.CapsLock,
                title,
                subtitle,
                isActive: isCapsLockOn,
                duration: TimeSpan.FromMilliseconds(1600)
            ));
        }

        private void InitializePowerMonitoring()
        {
            try
            {
                _lastBatteryStatus = PowerManager.BatteryStatus;

                PowerManager.BatteryStatusChanged += PowerManager_BatteryStatusChanged;
                PowerManager.RemainingChargePercentChanged += PowerManager_RemainingChargePercentChanged;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SystemHudService] PowerManager init error: {ex.Message}");
            }
        }

        private void PowerManager_BatteryStatusChanged(object? sender, object e)
        {
            try
            {
                var currentStatus = PowerManager.BatteryStatus;
                int percent = PowerManager.RemainingChargePercent;

                if (currentStatus == BatteryStatus.Charging && _lastBatteryStatus != BatteryStatus.Charging)
                {
                    HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                        HudType.BatteryCharging,
                        $"CHARGING {percent}%",
                        "Power connected",
                        valuePercent: percent,
                        isActive: true,
                        duration: TimeSpan.FromMilliseconds(2600)
                    ));
                }
                else if (currentStatus == BatteryStatus.Discharging && _lastBatteryStatus == BatteryStatus.Charging)
                {
                    HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                        HudType.BatteryUnplugged,
                        $"ON BATTERY {percent}%",
                        "Power disconnected",
                        valuePercent: percent,
                        isActive: false,
                        duration: TimeSpan.FromMilliseconds(2600)
                    ));
                }

                _lastBatteryStatus = currentStatus;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SystemHudService] BatteryStatus error: {ex.Message}");
            }
        }

        private void PowerManager_RemainingChargePercentChanged(object? sender, object e)
        {
            try
            {
                int percent = PowerManager.RemainingChargePercent;
                var status = PowerManager.BatteryStatus;

                if (status == BatteryStatus.Discharging && percent <= 20)
                {
                    HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                        HudType.BatteryLow,
                        $"LOW BATTERY {percent}%",
                        "Connect charger soon",
                        valuePercent: percent,
                        isActive: true,
                        duration: TimeSpan.FromMilliseconds(3000)
                    ));
                }
            }
            catch { }
        }

        public void TriggerBrightnessStep(bool increase)
        {
            _simulatedBrightness = increase
                ? Math.Min(100, _simulatedBrightness + 5)
                : Math.Max(0, _simulatedBrightness - 5);

            HudNotificationRequested?.Invoke(this, new HudNotificationEventArgs(
                HudType.Brightness,
                $"{_simulatedBrightness}%",
                "Brightness",
                valuePercent: _simulatedBrightness,
                duration: TimeSpan.FromMilliseconds(1800)
            ));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                PowerManager.BatteryStatusChanged -= PowerManager_BatteryStatusChanged;
                PowerManager.RemainingChargePercentChanged -= PowerManager_RemainingChargePercentChanged;
            }
            catch { }

            _audioService?.Dispose();
            _keyboardHook?.Dispose();
        }
    }
}