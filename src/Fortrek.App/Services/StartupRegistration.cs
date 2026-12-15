using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Fortrek.App.Services;

/// <summary>
/// Per-user autostart without admin rights: HKCU\...\Run on Windows, an XDG autostart entry on Linux and a
/// LaunchAgent on macOS. The app starts hidden in the tray (--tray).
/// </summary>
public static class StartupRegistration
{
    private const string Name = "FortrekPlus";

    private static string Executable => Environment.ProcessPath ?? "FortrekPlus";

    /// <summary>Inside a macOS .app bundle, launch the bundle so the Dock icon and permissions stay attached to it.</summary>
    private static string? MacBundle
    {
        get
        {
            var i = Executable.IndexOf(".app/Contents/MacOS/", StringComparison.Ordinal);
            return i >= 0 ? Executable[..(i + 4)] : null;
        }
    }

    private static string LinuxFile => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", "fortrekplus.desktop");

    private static string MacFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "LaunchAgents", "com.fortrekplus.app.plist");

    public static bool IsEnabled
    {
        get
        {
            if (OperatingSystem.IsWindows()) return WindowsEnabled();
            if (OperatingSystem.IsMacOS()) return File.Exists(MacFile);
            return File.Exists(LinuxFile);
        }
    }

    public static void Set(bool enabled)
    {
        if (OperatingSystem.IsWindows()) { WindowsSet(enabled); return; }
        var file = OperatingSystem.IsMacOS() ? MacFile : LinuxFile;
        if (!enabled)
        {
            if (File.Exists(file)) File.Delete(file);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, OperatingSystem.IsMacOS() ? MacPlist() : LinuxDesktopEntry());
    }

    private static string LinuxDesktopEntry() => $"""
        [Desktop Entry]
        Type=Application
        Name=Fortrek Plus
        Comment=Configurador do mouse Fortrek
        Exec="{Executable}" --tray
        Icon=fortrekplus
        Terminal=false
        X-GNOME-Autostart-enabled=true
        """ + "\n";

    private static string MacPlist()
    {
        var args = MacBundle is { } app
            ? $"<string>/usr/bin/open</string><string>-a</string><string>{Escape(app)}</string><string>--args</string><string>--tray</string>"
            : $"<string>{Escape(Executable)}</string><string>--tray</string>";
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key><string>com.fortrekplus.app</string>
              <key>ProgramArguments</key><array>{args}</array>
              <key>RunAtLoad</key><true/>
            </dict>
            </plist>
            """ + "\n";
    }

    private static string Escape(string s) => System.Security.SecurityElement.Escape(s) ?? s;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    [SupportedOSPlatform("windows")]
    private static bool WindowsEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(Name) is string;
    }

    [SupportedOSPlatform("windows")]
    private static void WindowsSet(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            k.SetValue(Name, $"\"{Executable}\" --tray");
        else
            k.DeleteValue(Name, false);
    }
}
