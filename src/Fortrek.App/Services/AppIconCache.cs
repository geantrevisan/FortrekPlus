using Avalonia.Media.Imaging;

namespace Fortrek.App.Services;

/// <summary>Resolves a program's icon from a known path or from a running process with that name (Windows only).</summary>
public static class AppIconCache
{
    private static readonly Dictionary<string, Bitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Bitmap? Get(string exeName, string? knownPath) =>
        OperatingSystem.IsWindowsVersionAtLeast(6, 1) ? GetWin32(exeName, knownPath) : null;

    [System.Runtime.Versioning.SupportedOSPlatform("windows6.1")]
    private static Bitmap? GetWin32(string exeName, string? knownPath)
    {
        if (Cache.TryGetValue(exeName, out var cached) && cached is not null) return cached;
        var path = knownPath is not null && File.Exists(knownPath) ? knownPath : PlatformApps.FindExecutablePath(exeName);
        Bitmap? img = null;
        if (path is not null)
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon is not null)
                {
                    using var bmp = icon.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    img = new Bitmap(ms);
                }
            }
            catch { /* ignore */ }
        }
        Cache[exeName] = img;
        return img;
    }
}
