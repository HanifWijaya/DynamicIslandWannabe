using System;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Models
{
    public class ExtractedDropPackage
    {
        public string Signature { get; set; } = string.Empty;
        public string[]? FileDropPaths { get; set; }
        public byte[]? FileContentsBytes { get; set; }
        public byte[]? PngBytes { get; set; }
        public BitmapSource? Bitmap { get; set; }
        public byte[]? DibBytes { get; set; }
        public string? RawUrl { get; set; }
        public string? HtmlImgUrl { get; set; }

        public bool HasData => (FileDropPaths != null && FileDropPaths.Length > 0) ||
                               (FileContentsBytes != null && FileContentsBytes.Length > 0) ||
                               (PngBytes != null && PngBytes.Length > 0) ||
                               Bitmap != null ||
                               (DibBytes != null && DibBytes.Length > 0) ||
                               !string.IsNullOrWhiteSpace(RawUrl) ||
                               !string.IsNullOrWhiteSpace(HtmlImgUrl);
    }
}
