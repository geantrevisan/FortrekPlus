using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Fortrek.App.Services;

/// <summary>Resolves an executable's icon from a known path or from a running process with that name.</summary>
public static class AppIconCache
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? FindPath(string exeName)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName)))
            {
                using (p)
                {
                    try { if (p.MainModule?.FileName is { } f) return f; } catch { /* access denied (elevated / protected) */ }
                }
            }
        }
        catch { /* ignore */ }
        return null;
    }

    public static ImageSource? Get(string exeName, string? knownPath)
    {
        if (Cache.TryGetValue(exeName, out var cached) && cached is not null) return cached;
        var path = knownPath is not null && File.Exists(knownPath) ? knownPath : FindPath(exeName);
        ImageSource? img = null;
        if (path is not null)
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon is not null)
                {
                    img = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    img.Freeze();
                }
            }
            catch { /* ignore */ }
        }
        Cache[exeName] = img;
        return img;
    }
}
