using System.Windows;
using System.Windows.Interop;
using Fortrek.App.Infrastructure;

namespace Fortrek.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => NativeMethods.ApplyDarkChrome(new WindowInteropHelper(this).Handle);
        StateChanged += (_, _) =>
        {
            // a maximized borderless window overhangs the screen by the resize border
            var max = WindowState == WindowState.Maximized;
            Root.Margin = max ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = max ? "" : "";
            MaxButton.ToolTip = max ? "Restaurar" : "Maximizar";
        };
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
