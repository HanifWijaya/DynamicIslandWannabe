using System;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public static class ThemeService
    {
        public static event EventHandler<ThemePreset>? ThemeChanged;

        public static ThemePreset CurrentTheme { get; private set; } = ThemePreset.DarkObsidian;

        public static void ApplyTheme(ThemePreset preset)
        {
            CurrentTheme = preset;

            var app = Application.Current;
            if (app == null) return;

            switch (preset)
            {
                case ThemePreset.AppleLight:
                    app.Resources["IslandBackgroundBrush"] = new SolidColorBrush(Color.FromArgb(0xF4, 0xF6, 0xF6, 0xF9));
                    app.Resources["IslandBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x24, 0x00, 0x00, 0x00));
                    app.Resources["IslandPrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandSecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x4A));
                    app.Resources["IslandMutedTextBrush"] = new SolidColorBrush(Color.FromRgb(0x86, 0x86, 0x8B));
                    app.Resources["IslandAccentBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandShadowColor"] = Color.FromArgb(0x28, 0x00, 0x00, 0x00);
                    app.Resources["IslandProgressTrackBrush"] = new SolidColorBrush(Color.FromRgb(0xD1, 0xD1, 0xD6));
                    app.Resources["IslandHudProgressFillBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandPlayPauseForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandGlassOverlayVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassSheenVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassFrostVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassFrostBrush"] = Brushes.Transparent;
                    break;

                case ThemePreset.FrostedGlass:
                    // Multi-stop authentic Translucent Dark Obsidian Glass (shows desktop blur while staying sleek and dark)
                    var frostedBg = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(0, 1)
                    };
                    frostedBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0x12, 0x13, 0x18), 0.0));
                    frostedBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xB4, 0x0E, 0x0F, 0x14), 0.5));
                    frostedBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0x08, 0x09, 0x0D), 1.0));

                    // Specular crystal border (crisp 1px light catch on top rim, restrained refraction below)
                    var frostedBorder = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(0, 1)
                    };
                    frostedBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF), 0.0));
                    frostedBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF), 0.4));
                    frostedBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), 1.0));

                    // Subtle diffuse dark satin frost sheen with 25px blur
                    var frostedFrost = new RadialGradientBrush
                    {
                        Center = new Point(0.5, 0.0),
                        GradientOrigin = new Point(0.5, 0.0),
                        RadiusX = 0.85,
                        RadiusY = 0.95
                    };
                    frostedFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF), 0.0));
                    frostedFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x0E, 0xFF, 0xFF, 0xFF), 0.45));
                    frostedFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 1.0));

                    app.Resources["IslandBackgroundBrush"] = frostedBg;
                    app.Resources["IslandBorderBrush"] = frostedBorder;
                    app.Resources["IslandGlassFrostBrush"] = frostedFrost;
                    app.Resources["IslandPrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandSecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xC2));
                    app.Resources["IslandMutedTextBrush"] = new SolidColorBrush(Color.FromRgb(0x82, 0x82, 0x8C));
                    app.Resources["IslandAccentBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandShadowColor"] = Color.FromArgb(0x95, 0x00, 0x00, 0x00);
                    app.Resources["IslandProgressTrackBrush"] = new SolidColorBrush(Color.FromArgb(0x35, 0xFF, 0xFF, 0xFF));
                    app.Resources["IslandHudProgressFillBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandPlayPauseForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandGlassOverlayVisibility"] = Visibility.Visible;
                    app.Resources["IslandGlassSheenVisibility"] = Visibility.Visible;
                    app.Resources["IslandGlassFrostVisibility"] = Visibility.Visible;
                    break;

                case ThemePreset.PureGlass:
                    // White / Light Frosted Glass (Luminous white crystal ice with frosted diffuse mist)
                    var pureGlassBg = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(0, 1)
                    };
                    pureGlassBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xEB, 0xFF, 0xFF, 0xFF), 0.0));
                    pureGlassBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xD8, 0xF0, 0xF2, 0xF6), 0.5));
                    pureGlassBg.GradientStops.Add(new GradientStop(Color.FromArgb(0xC4, 0xE2, 0xE6, 0xEE), 1.0));

                    var pureGlassBorder = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(0, 1)
                    };
                    pureGlassBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0xFA, 0xFF, 0xFF, 0xFF), 0.0));
                    pureGlassBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF), 0.35));
                    pureGlassBorder.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF), 1.0));

                    var pureGlassFrost = new RadialGradientBrush
                    {
                        Center = new Point(0.5, 0.0),
                        GradientOrigin = new Point(0.5, 0.0),
                        RadiusX = 0.85,
                        RadiusY = 0.95
                    };
                    pureGlassFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF), 0.0));
                    pureGlassFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF), 0.5));
                    pureGlassFrost.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0));

                    app.Resources["IslandBackgroundBrush"] = pureGlassBg;
                    app.Resources["IslandBorderBrush"] = pureGlassBorder;
                    app.Resources["IslandGlassFrostBrush"] = pureGlassFrost;
                    app.Resources["IslandPrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandSecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x4A));
                    app.Resources["IslandMutedTextBrush"] = new SolidColorBrush(Color.FromRgb(0x86, 0x86, 0x8B));
                    app.Resources["IslandAccentBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandShadowColor"] = Color.FromArgb(0x35, 0x00, 0x00, 0x00);
                    app.Resources["IslandProgressTrackBrush"] = new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0x00, 0x00));
                    app.Resources["IslandHudProgressFillBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandPlayPauseForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F));
                    app.Resources["IslandGlassOverlayVisibility"] = Visibility.Visible;
                    app.Resources["IslandGlassSheenVisibility"] = Visibility.Visible;
                    app.Resources["IslandGlassFrostVisibility"] = Visibility.Visible;
                    break;

                case ThemePreset.DarkObsidian:
                default:
                    app.Resources["IslandBackgroundBrush"] = new SolidColorBrush(Color.FromArgb(0xF2, 0x0A, 0x0A, 0x0C));
                    app.Resources["IslandBorderBrush"] = new SolidColorBrush(Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF));
                    app.Resources["IslandPrimaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandSecondaryTextBrush"] = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC));
                    app.Resources["IslandMutedTextBrush"] = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x98));
                    app.Resources["IslandAccentBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandShadowColor"] = Color.FromArgb(0x80, 0x00, 0x00, 0x00);
                    app.Resources["IslandProgressTrackBrush"] = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x38));
                    app.Resources["IslandHudProgressFillBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandPlayPauseForegroundBrush"] = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
                    app.Resources["IslandGlassOverlayVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassSheenVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassFrostVisibility"] = Visibility.Collapsed;
                    app.Resources["IslandGlassFrostBrush"] = Brushes.Transparent;
                    break;
            }

            ThemeChanged?.Invoke(null, preset);
        }
    }
}