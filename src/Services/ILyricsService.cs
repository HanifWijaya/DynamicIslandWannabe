using System;
using System.Threading;
using System.Threading.Tasks;
using DynamicIsland.Models;

namespace DynamicIsland.Services
{
    public interface ILyricsService
    {
        Task<SongLyrics?> GetLyricsAsync(string title, string artist, TimeSpan duration, CancellationToken cancellationToken = default);
    }
}
