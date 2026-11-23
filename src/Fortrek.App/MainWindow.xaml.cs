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
    }
}
