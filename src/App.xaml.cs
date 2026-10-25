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
            var mediaService = new SpotifyMediaService();
            var viewModel = new IslandViewModel(mediaService, settingsService: settingsService);

            var mainWindow = new MainWindow(viewModel, settingsService);
            MainWindow = mainWindow;
            mainWindow.Show();

            await viewModel.InitializeAsync();

            DynamicIsland.Helpers.MemoryHelper.TrimMemoryAsync(1000);
        }
    }
}
