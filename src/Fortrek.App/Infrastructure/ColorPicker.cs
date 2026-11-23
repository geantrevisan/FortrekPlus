using System.Windows.Media;
using WinForms = System.Windows.Forms;

namespace Fortrek.App;

public static class ColorPicker
{
    private static readonly int[] Custom = new int[16];

    public static Color? Pick(Color initial)
    {
        using var dlg = new WinForms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(initial.R, initial.G, initial.B),
            CustomColors = Custom,
        };
        if (dlg.ShowDialog() != WinForms.DialogResult.OK) return null;
        Array.Copy(dlg.CustomColors, Custom, Math.Min(16, dlg.CustomColors.Length));
        return Color.FromRgb(dlg.Color.R, dlg.Color.G, dlg.Color.B);
    }
}
