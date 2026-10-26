using System;
using System.Media;
using System.Windows;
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
        private int _customDurationMinutes = 25;

        public bool IsActive => _isActive;
        public bool IsRunning => _isRunning;
        public bool IsFinished => _isFinished;
        public TimerMode Mode => _mode;
        public TimeSpan Remaining => _remaining;
        public TimeSpan Elapsed => _elapsed;
        public TimeSpan TotalDuration => _configuredDuration;
        public int CustomDurationMinutes
        {
            get => _customDurationMinutes;
            set
            {
                if (value <= 0) value = 1;
                _customDurationMinutes = value;
            }
        }

        public double Progress
        {
            get
            {
                if (_mode == TimerMode.Countdown)
                {
                    if (_configuredDuration.TotalSeconds <= 0) return 0.0;
                    double elapsedFraction = 1.0 - (_remaining.TotalSeconds / _configuredDuration.TotalSeconds);
                    return Math.Clamp(elapsedFraction, 0.0, 1.0);
                }
                return 0.0;
            }
        }

        public double RemainingFraction
        {
            get
            {
                if (_mode == TimerMode.Countdown)
                {
                    if (_configuredDuration.TotalSeconds <= 0) return 0.0;
                    double fraction = _remaining.TotalSeconds / _configuredDuration.TotalSeconds;
                    return Math.Clamp(fraction, 0.0, 1.0);
                }
                return 0.0;
            }
        }

        public string FormattedTime
        {
            get
            {
                var time = _mode == TimerMode.Countdown ? _remaining : _elapsed;
                if (time < TimeSpan.Zero) time = TimeSpan.Zero;

                if (_mode == TimerMode.Countdown && time.TotalSeconds > 0 && time.Milliseconds > 0)
                {
                    time = TimeSpan.FromSeconds(Math.Ceiling(time.TotalSeconds));
                }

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
            var dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, OnTimerTick, dispatcher);
            _timer.Stop();
        }

        public void StartCountdown(TimeSpan duration)
        {
            if (duration <= TimeSpan.Zero)
            {
                duration = TimeSpan.FromMinutes(_customDurationMinutes > 0 ? _customDurationMinutes : 25);
            }

            _mode = TimerMode.Countdown;
            _configuredDuration = duration;
            _remaining = duration;
            _elapsed = TimeSpan.Zero;
            _customDurationMinutes = (int)Math.Max(1, Math.Round(duration.TotalMinutes));
            _isFinished = false;
            _isActive = true;
            _isRunning = true;
            _lastTickTime = DateTime.UtcNow;

            _timer.Start();
            NotifyStateChanged();
            NotifyTick();
        }

        public void SetDuration(TimeSpan duration)
        {
            if (duration <= TimeSpan.Zero)
            {
                duration = TimeSpan.FromSeconds(5);
            }

            _mode = TimerMode.Countdown;
            _configuredDuration = duration;
            _remaining = duration;
            _customDurationMinutes = (int)Math.Max(1, Math.Round(duration.TotalMinutes));
            _isFinished = false;
            _isActive = true;
            _isRunning = false;
            _timer.Stop();
            _lastTickTime = DateTime.UtcNow;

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
                StartCountdown(TimeSpan.FromMinutes(_customDurationMinutes > 0 ? _customDurationMinutes : 25));
                return;
            }

            if (_isRunning)
            {
                _isRunning = false;
                _timer.Stop();
            }
            else
            {
                if (_isFinished || _remaining <= TimeSpan.Zero)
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
            var extra = TimeSpan.FromMinutes(minutes);

            if (!_isRunning)
            {
                // In Ready / Paused / Inactive state, adjusting minutes configures the target duration!
                var newTime = _remaining + extra;
                if (newTime < TimeSpan.FromSeconds(5)) newTime = TimeSpan.FromSeconds(5);
                _remaining = newTime;
                _configuredDuration = newTime; // Baseline matches adjusted time
                _customDurationMinutes = (int)Math.Max(1, Math.Round(newTime.TotalMinutes));
                _isFinished = false;
                _isActive = true;
                _lastTickTime = DateTime.UtcNow;
                NotifyStateChanged();
                NotifyTick();
                return;
            }

            if (_mode == TimerMode.Countdown)
            {
                var newRemaining = _remaining + extra;
                if (newRemaining < TimeSpan.Zero) newRemaining = TimeSpan.Zero;
                _remaining = newRemaining;

                if (_remaining > _configuredDuration)
                {
                    _configuredDuration = _remaining;
                }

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
                    NotifyStateChanged();
                    NotifyTick();
                    Finished?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    _isFinished = false;
                }
            }
            else
            {
                _elapsed += extra;
                if (_elapsed < TimeSpan.Zero) _elapsed = TimeSpan.Zero;
            }

            NotifyTick();
            NotifyStateChanged();
        }

        public void AddSeconds(int seconds)
        {
            var extra = TimeSpan.FromSeconds(seconds);

            if (!_isRunning)
            {
                // In Ready / Paused / Inactive state, adjusting seconds configures the target duration!
                var newTime = _remaining + extra;
                if (newTime < TimeSpan.FromSeconds(5)) newTime = TimeSpan.FromSeconds(5);
                _remaining = newTime;
                _configuredDuration = newTime; // Baseline matches adjusted time
                _customDurationMinutes = (int)Math.Max(1, Math.Round(newTime.TotalMinutes));
                _isFinished = false;
                _isActive = true;
                _lastTickTime = DateTime.UtcNow;
                NotifyStateChanged();
                NotifyTick();
                return;
            }

            if (_mode == TimerMode.Countdown)
            {
                var newRemaining = _remaining + extra;
                if (newRemaining < TimeSpan.Zero) newRemaining = TimeSpan.Zero;
                _remaining = newRemaining;

                if (_remaining > _configuredDuration)
                {
                    _configuredDuration = _remaining;
                }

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
                    NotifyStateChanged();
                    NotifyTick();
                    Finished?.Invoke(this, EventArgs.Empty);
                }
                else
                {
                    _isFinished = false;
                }
            }
            else
            {
                _elapsed += extra;
                if (_elapsed < TimeSpan.Zero) _elapsed = TimeSpan.Zero;
            }

            NotifyTick();
            NotifyStateChanged();
        }

        public void Reset()
        {
            if (!_isActive) return;

            if (_mode == TimerMode.Countdown)
            {
                if (_configuredDuration <= TimeSpan.Zero)
                {
                    _configuredDuration = TimeSpan.FromMinutes(_customDurationMinutes > 0 ? _customDurationMinutes : 25);
                }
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
            _remaining = _configuredDuration > TimeSpan.Zero ? _configuredDuration : TimeSpan.FromMinutes(25);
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

                    NotifyStateChanged();
                    NotifyTick();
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
                Progress = Progress,
                RemainingFraction = RemainingFraction,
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
