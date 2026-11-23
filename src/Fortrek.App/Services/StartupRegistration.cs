using Microsoft.Win32;

namespace Fortrek.App.Services;

/// <summary>Per-user autostart via HKCU\...\Run (no admin rights needed).</summary>
public static class StartupRegistration
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FortrekPlus";

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key);
            return k?.GetValue(Name) is string;
        }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (enabled)
            k.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray");
        else
            k.DeleteValue(Name, false);
    }
}
