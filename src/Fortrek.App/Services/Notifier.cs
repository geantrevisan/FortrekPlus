using System.Diagnostics;
using Avalonia.Media;
using Fortrek.App.Views;

namespace Fortrek.App.Services;

/// <summary>
/// Desktop notifications: notify-send on Linux, Notification Center (osascript) on macOS and a small card in the
/// corner of the screen on Windows or when neither tool is available.
/// </summary>
public sealed class Notifier
{
    private OsdWindow? _card;

    public void Show(string title, string text, bool warning)
    {
        if (OperatingSystem.IsLinux() && Run("notify-send", "-a", "Fortrek Plus", "-i", warning ? "dialog-warning" : "input-mouse",
                "-u", warning ? "critical" : "normal", title, text))
            return;
        if (OperatingSystem.IsMacOS() && Run("osascript", "-e",
                $"display notification \"{Quote(text)}\" with title \"Fortrek Plus\" subtitle \"{Quote(title)}\""))
            return;
        _card ??= new OsdWindow(toast: true);
        _card.Flash(title, text, warning ? Color.FromRgb(0xFF, 0x52, 0x52) : Color.FromRgb(0x00, 0xC8, 0x96));
    }

    private static string Quote(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static bool Run(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            return p is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
