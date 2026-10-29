using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Services
{
    public static class FontService
    {
        public const string DefaultFontName = "Coolvetica";

        public static readonly string[] CuratedFonts = new[]
        {
            "Coolvetica",
            "Segoe UI",
            "Bahnschrift",
            "Cascadia Code"
        };

        public static event EventHandler<string>? FontChanged;

        public static string CurrentFontName { get; private set; } = DefaultFontName;

        private static FontFamily? _cachedCoolvetica;

        public static FontFamily GetCoolveticaFont()
        {
            if (_cachedCoolvetica != null) return _cachedCoolvetica;

            try
            {
                // 1. Check local directory (Development / Debug / Local run)
                string localFonts = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Fonts");
                if (!Directory.Exists(localFonts))
                {
                    string devFonts = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "Resources", "Fonts");
                    if (Directory.Exists(devFonts)) localFonts = Path.GetFullPath(devFonts);
                }

                if (Directory.Exists(localFonts) && (File.Exists(Path.Combine(localFonts, "coolvetica.ttf")) || File.Exists(Path.Combine(localFonts, "Coolvetica Rg.otf"))))
                {
                    var baseUri = new Uri(localFonts.Replace('\\', '/').TrimEnd('/') + "/");
                    _cachedCoolvetica = new FontFamily(baseUri, "./#Coolvetica");
                    return _cachedCoolvetica;
                }

                // 2. Check and extract embedded fonts to %APPDATA%\DynamicIsland\Fonts for Single-File Publish support
                string appDataFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "Fonts");
                Directory.CreateDirectory(appDataFonts);

                string ttfDest = Path.Combine(appDataFonts, "coolvetica.ttf");
                string otfDest = Path.Combine(appDataFonts, "Coolvetica Rg.otf");

                if (!File.Exists(ttfDest) && !File.Exists(otfDest))
                {
                    ExtractEmbeddedFont("coolvetica.ttf", ttfDest);
                    ExtractEmbeddedFont("Coolvetica Rg.otf", otfDest);
                }

                if (File.Exists(ttfDest) || File.Exists(otfDest))
                {
                    var baseUri = new Uri(appDataFonts.Replace('\\', '/').TrimEnd('/') + "/");
                    _cachedCoolvetica = new FontFamily(baseUri, "./#Coolvetica");
                    return _cachedCoolvetica;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FontService] Error resolving Coolvetica: {ex.Message}");
            }

            // Fallback to pack URI and system Segoe UI if all else fails
            _cachedCoolvetica = new FontFamily("Coolvetica, Segoe UI, sans-serif");
            return _cachedCoolvetica;
        }

        private static void ExtractEmbeddedFont(string resourceName, string targetPath)
        {
            try
            {
                var uri = new Uri($"pack://application:,,,/Resources/Fonts/{resourceName}");
                var sri = Application.GetResourceStream(uri);
                if (sri?.Stream != null)
                {
                    using var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write);
                    sri.Stream.CopyTo(fs);
                    return;
                }
            }
            catch { }

            try
            {
                var uri = new Uri($"pack://application:,,,/DynamicIsland;component/Resources/Fonts/{resourceName}");
                var sri = Application.GetResourceStream(uri);
                if (sri?.Stream != null)
                {
                    using var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write);
                    sri.Stream.CopyTo(fs);
                }
            }
            catch { }
        }

        public static FontFamily GetFontFamily(string? fontName)
        {
            if (string.IsNullOrWhiteSpace(fontName) || string.Equals(fontName, DefaultFontName, StringComparison.OrdinalIgnoreCase))
            {
                return GetCoolveticaFont();
            }

            if (string.Equals(fontName, "Segoe UI", StringComparison.OrdinalIgnoreCase))
            {
                return new FontFamily("Segoe UI, Segoe UI Variable Text, Segoe UI Variable Display, sans-serif");
            }

            if (string.Equals(fontName, "Bahnschrift", StringComparison.OrdinalIgnoreCase))
            {
                return new FontFamily("Bahnschrift, DIN Alternate, Segoe UI, sans-serif");
            }

            if (string.Equals(fontName, "Cascadia Code", StringComparison.OrdinalIgnoreCase))
            {
                return new FontFamily("Cascadia Code, Consolas, Courier New, monospace");
            }

            return new FontFamily($"{fontName}, Segoe UI, sans-serif");
        }

        public static void ApplyFont(string? fontName)
        {
            string targetFont = string.IsNullOrWhiteSpace(fontName) ? DefaultFontName : fontName.Trim();
            CurrentFontName = targetFont;

            var app = Application.Current;
            if (app == null) return;

            Action updateAction = () =>
            {
                app.Resources["AppFontFamily"] = GetFontFamily(targetFont);
                FontChanged?.Invoke(null, targetFont);
            };

            if (app.Dispatcher != null && !app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.Invoke(updateAction);
            }
            else
            {
                updateAction();
            }
        }

        public static Task<List<string>> GetAvailableSystemFontsAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var font in Fonts.SystemFontFamilies)
                    {
                        string name = font.Source;
                        if (string.IsNullOrWhiteSpace(name)) continue;

                        // Exclude vertical typography fonts (starts with @ in Windows)
                        if (name.StartsWith("@")) continue;

                        names.Add(name);
                    }

                    var sorted = names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                    return sorted;
                }
                catch
                {
                    return new List<string> { "Segoe UI", "Arial", "Consolas", "Bahnschrift" };
                }
            });
        }
    }
}
