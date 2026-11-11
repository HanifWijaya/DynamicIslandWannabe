using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class MainWindow
    {
        private bool _isCommittingSeek = false;

        private async Task CommitSeekAsync(double percentage)
        {
            if (_isCommittingSeek) return;
            _isCommittingSeek = true;
            try
            {
                await _viewModel.SeekToPercentageAsync(percentage);
                // Allow media subsystem to synchronize the sought position before releasing seek lock
                await Task.Delay(400);
            }
            finally
            {
                _viewModel.IsSeeking = false;
                _isCommittingSeek = false;
            }
        }

        private void TrackSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _viewModel.IsSeeking = true;
            _collapseTimer.Stop();
            if (TrackSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(TrackSlider);
                double ratio = Math.Clamp(pt.X / TrackSlider.ActualWidth, 0.0, 1.0);
                TrackSlider.Value = TrackSlider.Minimum + ratio * (TrackSlider.Maximum - TrackSlider.Minimum);
            }
            TrackSlider.CaptureMouse();
            e.Handled = true;
        }

        private void TrackSlider_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (TrackSlider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed && _viewModel.IsSeeking && TrackSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(TrackSlider);
                double ratio = Math.Clamp(pt.X / TrackSlider.ActualWidth, 0.0, 1.0);
                TrackSlider.Value = TrackSlider.Minimum + ratio * (TrackSlider.Maximum - TrackSlider.Minimum);
                e.Handled = true;
            }
        }

        private void TrackSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (TrackSlider.IsMouseCaptured)
            {
                TrackSlider.ReleaseMouseCapture();
            }
            if (_viewModel.IsSeeking)
            {
                double targetVal = TrackSlider.Value;
                _ = CommitSeekAsync(targetVal);
                e.Handled = true;
            }
        }

        private void TrackSlider_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_viewModel.IsSeeking && !_isCommittingSeek)
            {
                _ = CommitSeekAsync(TrackSlider.Value);
            }
        }

        private void VolumeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            // Instantly close/dismiss any active notification so it never collides or overlaps with volume slider
            if (_isShowingNotification || _viewModel.ActiveNotification != null)
            {
                HideNotificationBanner();
            }

            _viewModel.IsDraggingVolume = true;
            _collapseTimer.Stop();
            if (VolumeSlider.ActualWidth > 0)
            {
                Point pt = e.GetPosition(VolumeSlider);
                double ratio = Math.Clamp(pt.X / VolumeSlider.ActualWidth, 0.0, 1.0);
                int val = (int)Math.Round(VolumeSlider.Minimum + ratio * (VolumeSlider.Maximum - VolumeSlider.Minimum));
                VolumeSlider.Value = val;
                _viewModel.SetVolume(val);
            }
            VolumeSlider.CaptureMouse();
            e.Handled = true;
        }

        private void VolumeSlider_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (VolumeSlider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed && _viewModel.IsDraggingVolume && VolumeSlider.ActualWidth > 0)
            {
                if (_isShowingNotification || _viewModel.ActiveNotification != null)
                {
                    HideNotificationBanner();
                }

                Point pt = e.GetPosition(VolumeSlider);
                double ratio = Math.Clamp(pt.X / VolumeSlider.ActualWidth, 0.0, 1.0);
                int val = (int)Math.Round(VolumeSlider.Minimum + ratio * (VolumeSlider.Maximum - VolumeSlider.Minimum));
                if (Math.Abs(VolumeSlider.Value - val) >= 1)
                {
                    VolumeSlider.Value = val;
                    _viewModel.SetVolume(val);
                }
                e.Handled = true;
            }
        }

        private void VolumeSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (VolumeSlider.IsMouseCaptured)
            {
                VolumeSlider.ReleaseMouseCapture();
            }
            _viewModel.IsDraggingVolume = false;
            int val = (int)Math.Round(VolumeSlider.Value);
            _viewModel.SetVolume(val);
            e.Handled = true;
        }

        private void VolumeSlider_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _viewModel.IsDraggingVolume = false;
        }
    }
}
