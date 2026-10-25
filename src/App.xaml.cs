using System;
using System.IO;
using System.Windows;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
            {
                try
                {
                    File.AppendAllText("crash.log", $"[{DateTime.Now}] Domain Unhandled: {ev.ExceptionObject}\n");
                }
                catch { }
            };

            DispatcherUnhandledException += (s, ev) =>
            {
                try
                {
                    File.AppendAllText("crash.log", $"[{DateTime.Now}] Dispatcher Unhandled: {ev.Exception}\n");
                }
                catch { }
                ev.Handled = true;
            };
        }

        private async void Application_Startup(object sender, StartupEventArgs e)
        {
            var settingsService = new SettingsService();
            ThemeService.ApplyTheme(settingsService.Settings.Theme);

            var mediaService = new SpotifyMediaService();
            var viewModel = new IslandViewModel(mediaService, settingsService: settingsService);

            var mainWindow = new MainWindow(viewModel, settingsService);
            MainWindow = mainWindow;
            mainWindow.Show();

            if (Array.Exists(e.Args, a => a.Equals("--benchmark-lyrics", StringComparison.OrdinalIgnoreCase)))
            {
                var lines = new System.Collections.Generic.List<DynamicIsland.Models.LyricLine>();
                for (int i = 0; i < 150; i++)
                {
                    lines.Add(new DynamicIsland.Models.LyricLine(TimeSpan.FromSeconds(i * 2), $"Benchmark line {i:D3} - Dynamic Island Lyrics karaoke performance test"));
                }
                var benchmarkLyrics = new DynamicIsland.Models.SongLyrics
                {
                    TrackTitle = "Benchmark Song",
                    ArtistName = "Benchmark Artist",
                    Lines = lines
                };

                viewModel.CurrentTrack = new DynamicIsland.Models.MediaTrackInfo
                {
                    Title = "Benchmark Song",
                    Artist = "Benchmark Artist",
                    IsPlaying = true,
                    Duration = TimeSpan.FromMinutes(5)
                };
                viewModel.IsLyricsModeActive = true;
                viewModel.CurrentLyrics = benchmarkLyrics;
                mainWindow.SetExpandedForTesting(true);

                for (int i = 0; i < 25; i++)
                {
                    await Task.Delay(80);
                    viewModel.ActiveLyricIndex = i;
                }

                DynamicIsland.Helpers.MemoryHelper.TrimWorkingSet();
                await Task.Delay(400);
                DynamicIsland.Helpers.MemoryHelper.TrimWorkingSet();

                var p = System.Diagnostics.Process.GetCurrentProcess();
                double wsMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 2);
                double privMb = Math.Round(p.PrivateMemorySize64 / (1024.0 * 1024.0), 2);
                long gcHeap = GC.GetTotalMemory(false) / (1024 * 1024);

                File.WriteAllText("benchmark_result.txt", $"WS_MB={wsMb};Private_MB={privMb};GC_Heap_MB={gcHeap}");
                Shutdown(0);
                return;
            }

            await viewModel.InitializeAsync();

            DynamicIsland.Helpers.MemoryHelper.TrimMemoryAsync(1000);
        }
    }
}
