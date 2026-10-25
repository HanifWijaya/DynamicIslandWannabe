using System.Windows.Media;

namespace DynamicIsland.Models
{
    public class RunningAppInfo
    {
        public string ProcessName { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public bool IsSelected { get; set; }
        public ImageSource? Icon { get; set; }

        public string DisplayName => string.IsNullOrWhiteSpace(WindowTitle)
            ? ProcessName
            : $"{ProcessName} - ({WindowTitle})";
    }
}
