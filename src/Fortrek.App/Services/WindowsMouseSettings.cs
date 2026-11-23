using System.Runtime.InteropServices;

namespace Fortrek.App.Services;

/// <summary>Windows pointer settings (same ones as Control Panel → Mouse), applied for the current user.</summary>
public static class WindowsMouseSettings
{
    private const uint SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004;
    private const uint SPI_GETWHEELSCROLLLINES = 0x0068, SPI_SETWHEELSCROLLLINES = 0x0069;
    private const uint SPI_GETMOUSESPEED = 0x0070, SPI_SETMOUSESPEED = 0x0071;
    private const uint SPI_SETDOUBLECLICKTIME = 0x0020;
    private const uint SPIF_UPDATEINIFILE = 0x01, SPIF_SENDCHANGE = 0x02;

    /// <summary>Pointer speed 1–20 (Windows default 10).</summary>
    public static int PointerSpeed
    {
        get { var v = 10; SystemParametersInfoInt(SPI_GETMOUSESPEED, 0, ref v, 0); return v; }
        set => SystemParametersInfoPtr(SPI_SETMOUSESPEED, 0, Math.Clamp(value, 1, 20), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }

    /// <summary>"Enhance pointer precision" (mouse acceleration). Most players turn it off.</summary>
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

    /// <summary>Lines scrolled per wheel notch (Windows default 3).</summary>
    public static int ScrollLines
    {
        get { var v = 3; SystemParametersInfoInt(SPI_GETWHEELSCROLLLINES, 0, ref v, 0); return v; }
        set => SystemParametersInfoPtr(SPI_SETWHEELSCROLLLINES, (uint)Math.Clamp(value, 1, 20), 0, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }

    /// <summary>Double-click time in ms (Windows default 500).</summary>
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
