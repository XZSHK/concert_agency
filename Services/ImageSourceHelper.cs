using System;
using System.IO;

namespace Avalon.Services;










public static class ImageSourceHelper
{
    public const string Placeholder = "avares://Avalon/img/placeholder.jpg";

    public static string Resolve(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return Placeholder;

        string path = imagePath.Trim();

        if (Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
            (uri.Scheme == "http" || uri.Scheme == "https" || uri.Scheme == "file"))
            return path;

        if (Path.IsPathRooted(path) && File.Exists(path))
            return new Uri(path).AbsoluteUri;

        
        string baseDir = AppContext.BaseDirectory;
        string candidate = Path.GetFullPath(Path.Combine(baseDir, "img", path));
        if (File.Exists(candidate))
            return new Uri(candidate).AbsoluteUri;

        
        string projectRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", ".."));
        candidate = Path.GetFullPath(Path.Combine(projectRoot, "img", path));
        if (File.Exists(candidate))
            return new Uri(candidate).AbsoluteUri;

        
        return $"avares://Avalon/img/{path}";
    }

    
    
    
    
    public static Avalonia.Media.Imaging.Bitmap? TryLoadBitmap(string? imagePath)
    {
        try
        {
            string resolved = Resolve(imagePath);
            var uri = new Uri(resolved);

            if (uri.Scheme == "avares")
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                return new Avalonia.Media.Imaging.Bitmap(stream);
            }

            string filePath = uri.IsFile ? uri.LocalPath : resolved;
            return File.Exists(filePath) ? new Avalonia.Media.Imaging.Bitmap(filePath) : null;
        }
        catch
        {
            return null;
        }
    }
}
