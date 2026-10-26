using System;
using System.Media;
using System.Windows.Threading;

namespace DynamicIsland.Services
{
    public class FocusTimerService : IFocusTimerService
    {
        private readonly DispatcherTimer _timer;
        private DateTime _lastTickTime;
        private TimeSpan _configuredDuration = TimeSpan.FromMinutes(25);
        private TimeSpan _remaining = TimeSpan.FromMinutes(25);
        private TimeSpan _elapsed = TimeSpan.Zero;
        private bool _isActive;
        private bool _isRunning;
        private bool _isFinished;
        private TimerMode _mode = TimerMode.Countdown;

        public bool IsActive => _isActive;
        public bool IsRunning => _isRunning;
        public bool IsFinished => _isFinished;
        public TimerMode Mode => _mode;
        public TimeSpan Remaining => _remaining;
        public TimeSpan Elapsed => _elapsed;
        public TimeSpan TotalDuration => _configuredDuration;

        public string FormattedTime
        {
            get
            {
                var time = _mode == TimerMode.Countdown ? _remaining : _elapsed;
                if (time < TimeSpan.Zero) time = TimeSpan.Zero;
                return time.TotalHours >= 1 
                    ? time.ToString(@"h\:mm\:ss") 
                    : time.ToString(@"mm\:ss");
            }
        }

        public event EventHandler<TimerTickEventArgs>? Tick;
        public event EventHandler? Finished;
        public event EventHandler? StateChanged;

        public FocusTimerService()
        {
            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _timer.Tick += OnTimerTick;
        }

        public void StartCountdown(TimeSpan duration)
        {
            if (duration <= TimeSpan.Zero) duration = TimeSpan.FromMinutes(25);

            _mode = TimerMode.Countdown;
            _configuredDuration = duration;
            _remaining = duration;
            _elapsed = TimeSpan.Zero;
            _isFinished = false;
            _isActive = true;
            _isRunning = true;
            _lastTickTime = DateTime.UtcNow;

            _timer.Start();
            NotifyStateChanged();
            NotifyTick();
        }

        public void StartStopwatch()
        {
            _mode = TimerMode.Stopwatch;
            _elapsed = TimeSpan.Zero;
            _remaining = TimeSpan.Zero;
            _configuredDuration = TimeSpan.Zero;
            _isFinished = false;
            _isActive = true;
            _isRunning = true;
            _lastTickTime = DateTime.UtcNow;

            _timer.Start();
            NotifyStateChanged();
            NotifyTick();
        }

        public void TogglePlayPause()
        {
            if (!_isActive)
            {
                StartCountdown(TimeSpan.FromMinutes(25));
                return;
            }

            if (_isRunning)
            {
                _isRunning = false;
                _timer.Stop();
            }
            else
            {
                if (_isFinished)
                {
                    Reset();
                }
                _isRunning = true;
                _lastTickTime = DateTime.UtcNow;
                _timer.Start();
            }

            NotifyStateChanged();
        }

        public void AddMinutes(int minutes)
        {
            if (!_isActive)
            {
                StartCountdown(TimeSpan.FromMinutes(minutes));
                return;
            }

            var extra = TimeSpan.FromMinutes(minutes);
            if (_mode == TimerMode.Countdown)
            {
                _remaining += extra;
                _configuredDuration += extra;
                _isFinished = false;
            }
            else
            {
                // In stopwatch, fast-forward or add
                _elapsed += extra;
            }

            NotifyTick();
            NotifyStateChanged();
        }

        public void Reset()
        {
            if (!_isActive) return;

            if (_mode == TimerMode.Countdown)
            {
                _remaining = _configuredDuration;
                _isFinished = false;
            }
            else
            {
                _elapsed = TimeSpan.Zero;
            }

            _lastTickTime = DateTime.UtcNow;
            NotifyTick();
            NotifyStateChanged();
        }

        public void Stop()
        {
            _timer.Stop();
            _isActive = false;
            _isRunning = false;
            _isFinished = false;
            _remaining = TimeSpan.Zero;
            _elapsed = TimeSpan.Zero;

            NotifyStateChanged();
            NotifyTick();
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            if (!_isRunning) return;

            var now = DateTime.UtcNow;
            var delta = now - _lastTickTime;
            _lastTickTime = now;

            if (delta <= TimeSpan.Zero) return;

            if (_mode == TimerMode.Countdown)
            {
                _remaining -= delta;
                if (_remaining <= TimeSpan.Zero)
                {
                    _remaining = TimeSpan.Zero;
                    _isRunning = false;
                    _isFinished = true;
                    _timer.Stop();

                    try
                    {
                        SystemSounds.Asterisk.Play();
                    }
                    catch { }

                    Finished?.Invoke(this, EventArgs.Empty);
                }
            }
            else
            {
                _elapsed += delta;
            }

            NotifyTick();
        }

        private void NotifyTick()
        {
            Tick?.Invoke(this, new TimerTickEventArgs
            {
                Mode = _mode,
                Remaining = _remaining,
                Elapsed = _elapsed,
                TotalDuration = _configuredDuration,
                FormattedTime = FormattedTime,
                IsRunning = _isRunning,
                IsFinished = _isFinished
            });
        }

        private void NotifyStateChanged()
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
