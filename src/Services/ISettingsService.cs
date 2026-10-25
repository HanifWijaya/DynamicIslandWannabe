using System;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface ISettingsService
    {
        AppSettings Settings { get; }
        event EventHandler<AppSettings>? SettingsChanged;

        void Load();
        void Save(AppSettings settings);
    }
}
