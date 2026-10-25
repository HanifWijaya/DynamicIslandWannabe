using System;
using System.Collections.Generic;

namespace DynamicIsland.Models
{
    public class SongLyrics
    {
        public string TrackTitle { get; init; } = string.Empty;
        public string ArtistName { get; init; } = string.Empty;
        public bool IsInstrumental { get; init; }
        public IReadOnlyList<LyricLine> Lines { get; init; } = Array.Empty<LyricLine>();
        public bool HasLyrics => Lines.Count > 0;
    }
}
