using System.Windows;
using DynamicIsland.Services;
using DynamicIsland.ViewModels;

namespace DynamicIsland
{
    public partial class App : Application
    {
        private async void Application_Startup(object sender, StartupEventArgs e)
        {
            var mediaService = new SpotifyMediaService();
            var viewModel = new IslandViewModel(mediaService);

            var mainWindow = new MainWindow(viewModel);
            mainWindow.Show();

            await viewModel.InitializeAsync();
        }
    }
}
