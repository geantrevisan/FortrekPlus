using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Fortrek.App.Services;

/// <summary>
/// Operating-system pointer settings for the current user: the Control Panel values on Windows and the
/// GNOME settings (gsettings) on Linux desktops that use them. Unsupported values report <see cref="Supports"/> = false.
/// </summary>
public static class SystemMouseSettings
{
    [Flags]
    public enum Feature { None = 0, PointerSpeed = 1, ScrollLines = 2, DoubleClick = 4, Acceleration = 8 }

    private const string GnomeMouse = "org.gnome.desktop.peripherals.mouse";

    public static Feature Supports { get; } = Detect();

    public static string Description => OperatingSystem.IsWindows()
        ? "Ajustes do Windows para este usuário."
        : Supports != Feature.None ? "Ajustes do GNOME para este usuário." : "Disponível no Windows e no GNOME.";

    private static Feature Detect()
    {
        if (OperatingSystem.IsWindows()) return Feature.PointerSpeed | Feature.ScrollLines | Feature.DoubleClick | Feature.Acceleration;
        if (OperatingSystem.IsLinux() && GSettings("get", GnomeMouse, "speed") is not null)
            return Feature.PointerSpeed | Feature.DoubleClick | Feature.Acceleration;
        return Feature.None;
    }

    /// <summary>Pointer speed 1–20 (default 10). GNOME's −1…1 range is mapped onto the same scale.</summary>
    public static int PointerSpeed
    {
        get
        {
            if (OperatingSystem.IsWindows()) return Win.PointerSpeed;
            if (!Supports.HasFlag(Feature.PointerSpeed)) return 10;
            var v = ParseDouble(GSettings("get", GnomeMouse, "speed")) ?? 0;
            return (int)Math.Round(10 + v * 9.5);
        }
        set
        {
            value = Math.Clamp(value, 1, 20);
            if (OperatingSystem.IsWindows()) { Win.PointerSpeed = value; return; }
            if (!Supports.HasFlag(Feature.PointerSpeed)) return;
            var g = Math.Clamp((value - 10) / 9.5, -1, 1);
            GSettings("set", GnomeMouse, "speed", g.ToString("0.###", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Pointer acceleration ("Enhance pointer precision" on Windows, accel-profile on GNOME).</summary>
    public static bool EnhancePointerPrecision
    {
        get
        {
            if (OperatingSystem.IsWindows()) return Win.EnhancePointerPrecision;
            if (!Supports.HasFlag(Feature.Acceleration)) return false;
            return GSettings("get", GnomeMouse, "accel-profile")?.Trim('\'') != "flat";
        }
        set
        {
            if (OperatingSystem.IsWindows()) { Win.EnhancePointerPrecision = value; return; }
            if (Supports.HasFlag(Feature.Acceleration)) GSettings("set", GnomeMouse, "accel-profile", value ? "default" : "flat");
        }
    }

    /// <summary>Lines scrolled per wheel notch (Windows only, default 3).</summary>
    public static int ScrollLines
    {
        get => OperatingSystem.IsWindows() ? Win.ScrollLines : 3;
        set { if (OperatingSystem.IsWindows()) Win.ScrollLines = value; }
    }

    /// <summary>Double-click time in ms (default 400–500).</summary>
    public static int DoubleClickMs
    {
        get
        {
            if (OperatingSystem.IsWindows()) return Win.DoubleClickMs;
            if (!Supports.HasFlag(Feature.DoubleClick)) return 500;
            return (int)(ParseDouble(GSettings("get", GnomeMouse, "double-click")) ?? 400);
        }
        set
        {
            value = Math.Clamp(value, 200, 900);
            if (OperatingSystem.IsWindows()) { Win.DoubleClickMs = value; return; }
            if (Supports.HasFlag(Feature.DoubleClick)) GSettings("set", GnomeMouse, "double-click", value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static double? ParseDouble(string? s) =>
        s is not null && double.TryParse(s.Split(' ').Last(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static string? GSettings(params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("gsettings") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd().Trim();
            if (!p.WaitForExit(2000) || p.ExitCode != 0) return null;
            return args[0] == "set" ? "" : output;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Same settings as Control Panel → Mouse.</summary>
    private static class Win
    {
        private const uint SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004;
        private const uint SPI_GETWHEELSCROLLLINES = 0x0068, SPI_SETWHEELSCROLLLINES = 0x0069;
        private const uint SPI_GETMOUSESPEED = 0x0070, SPI_SETMOUSESPEED = 0x0071;
        private const uint SPI_SETDOUBLECLICKTIME = 0x0020;
        private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

        public static int PointerSpeed
        {
            get { var v = 10; SystemParametersInfoInt(SPI_GETMOUSESPEED, 0, ref v, 0); return v; }
            set => SystemParametersInfoPtr(SPI_SETMOUSESPEED, 0, Math.Clamp(value, 1, 20), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        public static bool EnhancePointerPrecision
        {
            get
            {
                var p = new int[3];
                SystemParametersInfoArr(SPI_GETMOUSE, 0, p, 0);
                return p[2] != 0;
            }
            set
            {
                var p = value ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
                SystemParametersInfoArr(SPI_SETMOUSE, 0, p, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }
        }

        public static int ScrollLines
        {
            get { var v = 3; SystemParametersInfoInt(SPI_GETWHEELSCROLLLINES, 0, ref v, 0); return v; }
            set => SystemParametersInfoPtr(SPI_SETWHEELSCROLLLINES, (uint)Math.Clamp(value, 1, 20), 0, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        public static int DoubleClickMs
        {
            get => (int)GetDoubleClickTime();
            set => SystemParametersInfoPtr(SPI_SETDOUBLECLICKTIME, (uint)Math.Clamp(value, 200, 900), 0, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfoInt(uint action, uint param, ref int value, uint winIni);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfoPtr(uint action, uint param, nint value, uint winIni);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfoArr(uint action, uint param, int[] value, uint winIni);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();
    }
}
