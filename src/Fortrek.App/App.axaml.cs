using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fortrek.App.Services;
using Fortrek.App.ViewModels;

namespace Fortrek.App;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _lifetime;
    private MainViewModel? _vm;
    private TrayService? _tray;
    private ForegroundWatcher? _watcher;
    private MainWindow? _window;
    private Views.OsdWindow? _osd;
    private readonly Notifier _notifier = new();
    private bool _exiting;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime) return;
        _lifetime = lifetime;
        var args = lifetime.Args ?? [];

        Dispatcher.UIThread.UnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            _notifier.Show("Fortrek Plus — erro", ex.Exception.Message, true);
        };

        Dialogs.Owner = () => _window;
        SingleInstance.Listen(ShowMainWindow);
        // macOS: clicking the Dock icon while only the menu-bar item is left reopens the window
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) ShowMainWindow(); };

        _vm = new MainViewModel();
        _tray = new TrayService();
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.ExitRequested += async (_, _) => await ExitAsync();
        _tray.ProfileRequested += async (_, name) => await _vm.ActivateByNameAsync(name);
        _vm.TrayStateChanged += (_, _) => UpdateTray();
        _vm.Notification += (_, n) => _notifier.Show(n.Title, n.Text, n.Warning);
        _osd = new Views.OsdWindow();
        _vm.OsdRequested += (_, o) => _osd.Flash(o.Title, o.Value, o.Accent);
        _tray.DpiItems = () => !_vm.HasEditor ? [] :
            _vm.Editor.Stages.Where(s => s.IsEnabled)
                .Select(s => ($"Estágio {s.Number}: {s.Dpi:N0} DPI", s.IsActive, (Action)(() => _vm.SelectDpiStage(s.Index))));
        _tray.RateItems = () => !_vm.HasEditor ? [] :
            Choices.ReportRates
                .Select(r => ($"{r.Name} Hz", r == _vm.Editor.ReportRate, (Action)(() => _vm.SetReportRate(r.Value))));
        UpdateTray();

        _watcher = new ForegroundWatcher();
        _watcher.ProcessChanged += (_, exe) => _vm.OnForegroundProcess(exe);
        _watcher.Start();

        _vm.Start();

        var snap = Array.IndexOf(args, "--snapshot");
        if (snap >= 0 && snap + 1 < args.Length)
        {
            ShowMainWindow();
            _ = SnapshotAsync(args[snap + 1]);
            return;
        }

        var startHidden = args.Contains("--tray") || _vm.Options.StartMinimized;
        if (!startHidden) ShowMainWindow();
    }

    /// <summary>Diagnostics: renders every page to PNG files in <paramref name="folder"/> and exits.</summary>
    private async Task SnapshotAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        await Task.Delay(9000); // let the mouse connect
        for (var i = 0; i < MainWindow.PageCount; i++)
        {
            _vm!.PageIndex = i;
            await Task.Delay(400);
            var content = _window!.PageHost;
            var size = new PixelSize((int)content.Bounds.Width, (int)content.Bounds.Height);
            using var bmp = new RenderTargetBitmap(size);
            bmp.Render(content);
            bmp.Save(Path.Combine(folder, $"page{i}.png"), PngBitmapEncoderOptions.Default);
        }
        _vm!.PageIndex = 0;
        await Task.Delay(400);
        var whole = new PixelSize((int)_window!.Bounds.Width, (int)_window.Bounds.Height);
        using (var shot = new RenderTargetBitmap(whole))
        {
            shot.Render(_window);
            shot.Save(Path.Combine(folder, "window.png"), PngBitmapEncoderOptions.Default);
        }
        await ExitAsync();
    }

    private void UpdateTray()
    {
        if (_tray is null || _vm is null) return;
        var status = _vm.HasBattery
            ? $"{_vm.ConnectionText} · bateria {_vm.BatteryText}{(_vm.IsCharging ? " (" + _vm.ChargeText.ToLowerInvariant() + ")" : "")} · perfil {_vm.ActiveProfile.Name}"
            : _vm.ConnectionText;
        _tray.Update(_vm.BatteryPercent, _vm.BatteryLow, status, _vm.IsCharging);
        _tray.SetProfiles(_vm.ProfileNames, _vm.ActiveProfile.Name);
    }

    private void ShowMainWindow()
    {
        if (_exiting) return;
        if (_window is null)
        {
            _window = new MainWindow { DataContext = _vm };
            _window.Closing += async (_, args) =>
            {
                if (_exiting) return;
                args.Cancel = true;
                if (_vm!.Options.CloseToTray)
                {
                    _window.Hide();
                    await _vm.FlushAsync();
                }
                else
                {
                    await ExitAsync();
                }
            };
        }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private async Task ExitAsync()
    {
        if (_exiting) return;
        _exiting = true;
        if (_vm is not null)
        {
            await _vm.FlushAsync();
            await _vm.DisposeAsync();
        }
        _watcher?.Dispose();
        _tray?.Dispose();
        _osd?.Close();
        _window?.Close();
        _lifetime?.Shutdown();
    }
}
