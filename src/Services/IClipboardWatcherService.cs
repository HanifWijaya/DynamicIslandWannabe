using System;
using System.Collections.Generic;

namespace DynamicIsland.Services
{
    public interface IClipboardWatcherService : IDisposable
    {
        bool IsListening { get; }
        bool IsInternalOperation { get; set; }

        event EventHandler<string>? ScreenshotCaptured;
        event EventHandler<IReadOnlyList<string>>? FilesCaptured;

        void Start(IntPtr windowHandle);
        void Stop();
        void HandleClipboardUpdate();
    }
}
