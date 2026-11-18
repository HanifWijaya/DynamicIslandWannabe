using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace DynamicIsland.Helpers
{
    public static class MemoryHelper
    {
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern int EmptyWorkingSet(IntPtr hwProc);

        public static void TrimWorkingSet(bool forceEmptyWorkingSet = true)
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);

                if (forceEmptyWorkingSet)
                {
                    IntPtr handle = GetCurrentProcess();
                    SetProcessWorkingSetSize(handle, (IntPtr)(-1), (IntPtr)(-1));
                    EmptyWorkingSet(handle);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MemoryHelper] TrimWorkingSet error: {ex.Message}");
            }
        }

        public static void TrimMemoryAsync(int delayMs = 250)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    if (delayMs > 0)
                    {
                        await Task.Delay(delayMs).ConfigureAwait(false);
                    }
                    TrimWorkingSet();
                }
                catch
                {
                    // Ignore task cancellation
                }
            });
        }
    }
}
