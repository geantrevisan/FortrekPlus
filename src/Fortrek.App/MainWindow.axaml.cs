using Avalonia;
using Avalonia.Controls;

namespace Fortrek.App;

public partial class MainWindow : Window
{
    public const int PageCount = 8;

    public MainWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsWindows())
            Win32Properties.SetWindowCornerPreference(this, Win32Properties.WindowCornerPreference.Round);
        // macOS draws the traffic-light buttons at the left of the title bar
        if (OperatingSystem.IsMacOS()) TitleContent.Margin = new Thickness(80, 0, 0, 0);
    }

}
