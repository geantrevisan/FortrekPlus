using Avalonia;
using Fortrek.App.Services;

namespace Fortrek.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // update hand-over: the staged new version replaces this copy once it has closed
        if (UpdateService.HandleCommandLine(args)) return 0;

        // a second launch only asks the running instance to show its window, unless it is a newer version
        // (just installed or downloaded): then the old one closes and this one takes over
        if (!SingleInstance.TryAcquire() && !SingleInstance.TakeOverOlderInstance())
            return 0;
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, lifetime =>
                lifetime.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }
        finally
        {
            SingleInstance.Release();
        }
    }

    // also used by the XAML previewer
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
