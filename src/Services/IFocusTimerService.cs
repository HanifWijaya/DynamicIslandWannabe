using System;

namespace DynamicIsland.Services
{
    public enum TimerMode
    {
        Countdown = 0,
        Stopwatch = 1
    }

    public class TimerTickEventArgs : EventArgs
    {
        public TimerMode Mode { get; set; }
        public TimeSpan Remaining { get; set; }
        public TimeSpan Elapsed { get; set; }
        public TimeSpan TotalDuration { get; set; }
        public double Progress { get; set; }
        public double RemainingFraction { get; set; }
        public string FormattedTime { get; set; } = string.Empty;
        public bool IsRunning { get; set; }
        public bool IsFinished { get; set; }
    }

    public interface IFocusTimerService
    {
        bool IsActive { get; }
        bool IsRunning { get; }
        bool IsFinished { get; }
        TimerMode Mode { get; }
        TimeSpan Remaining { get; }
        TimeSpan Elapsed { get; }
        TimeSpan TotalDuration { get; }
        double Progress { get; }
        double RemainingFraction { get; }
        int CustomDurationMinutes { get; set; }
        string FormattedTime { get; }

        event EventHandler<TimerTickEventArgs>? Tick;
        event EventHandler? Finished;
        event EventHandler? StateChanged;

        void StartCountdown(TimeSpan duration);
        void SetDuration(TimeSpan duration);
        void StartStopwatch();
        void TogglePlayPause();
        void AddMinutes(int minutes);
        void AddSeconds(int seconds);
        void Reset();
        void Stop();
    }
}
