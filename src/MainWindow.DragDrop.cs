using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using DynamicIsland.Helpers;
using DynamicIsland.Models;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class MainWindow
    {
        private Point _dragStartPoint;
        private bool _isDraggingOut;
        private IslandState? _preDragState = IslandState.Idle;
        private bool _isDragOverActive;

        private void IslandBorder_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Handled || _isDraggingOut) return;
            e.Handled = true;

            if (FileTrayService.IsSupportedDropData(e.Data))
            {
                e.Effects = DragDropEffects.Copy;

                // If already in FileTray, do NOT morph or shrink to DropZone! Stay in FileTray.
                if (_viewModel.IsFileTrayActive || _currentState == IslandState.FileTray)
                {
                    _isDragOverActive = true;
                    ResetFileTrayIdleTimer();
                    return;
                }

                if (!_isDragOverActive)
                {
                    _isDragOverActive = true;
                    _preDragState = _currentState;
                    ShowDropZone(true);
                }
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void IslandBorder_DragOver(object sender, DragEventArgs e)
        {
            if (e.Handled || _isDraggingOut) return;
            e.Handled = true;

            if (FileTrayService.IsSupportedDropData(e.Data))
            {
                e.Effects = DragDropEffects.Copy;
                if (_viewModel.IsFileTrayActive || _currentState == IslandState.FileTray)
                {
                    ResetFileTrayIdleTimer();
                }
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private void IslandBorder_DragLeave(object sender, DragEventArgs e)
        {
            if (e.Handled || _isDraggingOut) return;
            e.Handled = true;

            Point pt = e.GetPosition(this);
            if (pt.X < 0 || pt.Y < 0 || pt.X > ActualWidth || pt.Y > ActualHeight)
            {
                if (_isDragOverActive)
                {
                    _isDragOverActive = false;
                    IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");

                    if (_viewModel.IsFileTrayActive || _preDragState == IslandState.FileTray)
                    {
                        ResetFileTrayIdleTimer();
                    }
                    else
                    {
                        ShowDropZone(false);
                        AnimateToState(_preDragState ?? IslandState.Idle);
                    }
                }
            }
        }

        private async void IslandBorder_Drop(object sender, DragEventArgs e)
        {
            if (e.Handled || _isDraggingOut)
            {
                e.Handled = true;
                return;
            }
            e.Handled = true;

            _isDragOverActive = false;
            IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
            bool wasInFileTray = _viewModel.IsFileTrayActive || _currentState == IslandState.FileTray;

            if (!wasInFileTray)
            {
                ShowDropZone(false);
            }

            if (FileTrayService.IsSupportedDropData(e.Data))
            {
                // Synchronously extract all data before leaving OLE Drop context
                var dropPackage = FileTrayService.ExtractDropData(e.Data);
                _viewModel.CurrentViewMode = ActiveViewMode.FileTray;
                _isExpanded = true;
                AnimateToState(IslandState.FileTray);
                ResetFileTrayIdleTimer();

                await _viewModel.FileTrayService.ProcessExtractedPackageAsync(dropPackage);
            }
            else if (!wasInFileTray)
            {
                AnimateToState(_preDragState ?? IslandState.Idle);
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                // Only intercept clipboard paste if user isn't typing in an input field
                if (!(FocusManager.GetFocusedElement(this) is TextBox))
                {
                    try
                    {
                        var data = Clipboard.GetDataObject();
                        if (data != null && _viewModel.FileTrayService.CanHandleDropData(data))
                        {
                            _ = _viewModel.FileTrayService.PasteFromClipboardAsync();
                            _viewModel.CurrentViewMode = ActiveViewMode.FileTray;
                            _isExpanded = true;
                            AnimateToState(IslandState.FileTray);
                            ResetFileTrayIdleTimer();
                            e.Handled = true;
                        }
                    }
                    catch { }
                }
            }
        }

        private void ShowDropZone(bool show)
        {
            if (show)
            {
                IdleView.Visibility = Visibility.Collapsed;
                CompactView.Visibility = Visibility.Collapsed;
                ExpandedView.Visibility = Visibility.Collapsed;
                PomodoroView.Visibility = Visibility.Collapsed;
                PomodoroExpandedView.Visibility = Visibility.Collapsed;
                LauncherTrayView.Visibility = Visibility.Collapsed;
                FileTrayView.Visibility = Visibility.Collapsed;
                ScheduleView.Visibility = Visibility.Collapsed;

                DropZoneView.Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180));
                DropZoneView.BeginAnimation(OpacityProperty, fadeIn);

                double targetWidth = Math.Max(310, IslandBorder.ActualWidth > 0 ? IslandBorder.ActualWidth : 310);
                double targetHeight = Math.Max(52, IslandBorder.ActualHeight > 0 ? IslandBorder.ActualHeight : 52);

                var widthAnim = new DoubleAnimation(IslandBorder.ActualWidth, targetWidth, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };
                var heightAnim = new DoubleAnimation(IslandBorder.ActualHeight, targetHeight, TimeSpan.FromMilliseconds(240))
                {
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };
                var cornerAnim = new CornerRadiusAnimation
                {
                    From = IslandBorder.CornerRadius,
                    To = new CornerRadius(Math.Min(26, targetHeight / 2)),
                    Duration = TimeSpan.FromMilliseconds(240),
                    EasingFunction = new BackEase { Amplitude = 0.2, EasingMode = EasingMode.EaseOut }
                };

                IslandBorder.BeginAnimation(WidthProperty, widthAnim);
                IslandBorder.BeginAnimation(HeightProperty, heightAnim);
                IslandBorder.BeginAnimation(Border.CornerRadiusProperty, cornerAnim);
            }
            else
            {
                DropZoneView.Visibility = Visibility.Collapsed;
                DropZoneView.Opacity = 0.0;
            }
        }

        private void FileCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(this);
            _isDraggingOut = false;
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();
        }

        private void FileCard_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isDraggingOut && sender is FrameworkElement elem && elem.Tag is FileTrayItem item)
            {
                if (e.OriginalSource is DependencyObject dep)
                {
                    DependencyObject? curr = dep;
                    while (curr != null && curr != elem)
                    {
                        if (curr is Button) return;
                        curr = System.Windows.Media.VisualTreeHelper.GetParent(curr);
                    }
                }

                Point currentPoint = e.GetPosition(this);
                Vector diff = _dragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    _isDraggingOut = true;
                    try
                    {
                        if (Mouse.Captured != null)
                        {
                            Mouse.Capture(null);
                        }

                        var fileList = new System.Collections.Specialized.StringCollection { item.FilePath };
                        var data = new DataObject();
                        data.SetFileDropList(fileList);
                        data.SetData(DataFormats.FileDrop, new string[] { item.FilePath });

                        var effects = DragDrop.DoDragDrop(elem, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                        if (effects != DragDropEffects.None && (_settingsService?.Settings?.AutoRemoveFileOnDragOut ?? false))
                        {
                            _viewModel.FileTrayService.RemoveFile(item);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[FileTray] DragDrop error: {ex.Message}");
                    }
                    finally
                    {
                        _isDraggingOut = false;
                        _lastFileTrayActivity = DateTime.UtcNow;
                        ResetFileTrayIdleTimer();
                        IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
                    }
                    e.Handled = true;
                }
            }
        }

        private void FileCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();

            if (e.ClickCount == 2 && sender is FrameworkElement elem && elem.Tag is FileTrayItem item)
            {
                _viewModel.FileTrayService.OpenFile(item);
                e.Handled = true;
            }
        }

        private void DragAllButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStartPoint = e.GetPosition(this);
            _isDraggingOut = false;
            _lastFileTrayActivity = DateTime.UtcNow;
            ResetFileTrayIdleTimer();
        }

        private void DragAllButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isDraggingOut && sender is FrameworkElement elem)
            {
                Point currentPoint = e.GetPosition(this);
                Vector diff = _dragStartPoint - currentPoint;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    var paths = _viewModel.FileTrayService.StagedFiles
                        .Select(f => f.FilePath)
                        .Where(p => !string.IsNullOrWhiteSpace(p))
                        .ToArray();

                    if (paths.Length > 0)
                    {
                        _isDraggingOut = true;
                        try
                        {
                            if (Mouse.Captured != null)
                            {
                                Mouse.Capture(null);
                            }

                            var fileList = new System.Collections.Specialized.StringCollection();
                            fileList.AddRange(paths);

                            var data = new DataObject();
                            data.SetFileDropList(fileList);
                            data.SetData(DataFormats.FileDrop, paths);

                            var effects = DragDrop.DoDragDrop(elem, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                            if (effects != DragDropEffects.None && (_settingsService?.Settings?.AutoRemoveFileOnDragOut ?? false))
                            {
                                _viewModel.FileTrayService.ClearAll();
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[FileTray] DragAll error: {ex.Message}");
                        }
                        finally
                        {
                            _isDraggingOut = false;
                            _lastFileTrayActivity = DateTime.UtcNow;
                            ResetFileTrayIdleTimer();
                            IslandBorder.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");
                        }
                        e.Handled = true;
                    }
                }
            }
        }

        private void FileTrayScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is ScrollViewer sv)
            {
                // Convert vertical mouse wheel delta to smooth horizontal scroll
                double targetOffset = sv.HorizontalOffset - (e.Delta * 0.75);
                sv.ScrollToHorizontalOffset(Math.Max(0, Math.Min(sv.ScrollableWidth, targetOffset)));
                e.Handled = true;
                _lastFileTrayActivity = DateTime.UtcNow;
                ResetFileTrayIdleTimer();
            }
        }

        private void FileTrayView_MouseMove(object sender, MouseEventArgs e)
        {
            if (_viewModel.IsFileTrayActive)
            {
                _lastFileTrayActivity = DateTime.UtcNow;
                ResetFileTrayIdleTimer();
            }
        }

        private void ResetFileTrayIdleTimer()
        {
            _fileTrayIdleTimer.Stop();

            if (!_viewModel.IsFileTrayActive) return;

            int timeoutSeconds = _settingsService.Settings.FileTrayAutoCloseSeconds;
            if (timeoutSeconds <= 0)
            {
                return;
            }

            _fileTrayIdleTimer.Interval = TimeSpan.FromSeconds(timeoutSeconds);
            _fileTrayIdleTimer.Start();
        }

        private void FileTrayIdleTimer_Tick(object? sender, EventArgs e)
        {
            _fileTrayIdleTimer.Stop();

            if (!_viewModel.IsFileTrayActive) return;

            if (_isDraggingOut || _isDragOverActive)
            {
                ResetFileTrayIdleTimer();
                return;
            }

            int timeoutSeconds = _settingsService.Settings.FileTrayAutoCloseSeconds;
            if (timeoutSeconds <= 0) return;

            var elapsed = DateTime.UtcNow - _lastFileTrayActivity;
            if (IslandBorder.IsMouseOver && elapsed < TimeSpan.FromSeconds(timeoutSeconds))
            {
                ResetFileTrayIdleTimer();
                return;
            }

            _viewModel.CloseFileTrayCommand.Execute(null);
        }
    }
}
