using System.IO;
using System.Windows;
using System.Windows.Threading;
using Fortrek.App.Services;
using Fortrek.App.ViewModels;

namespace Fortrek.App;

public partial class App : Application
{
    private const string InstanceName = "FortrekPlus.SingleInstance";
    private Mutex? _mutex;
    private EventWaitHandle? _showSignal;
    private MainViewModel? _vm;
    private TrayService? _tray;
    private ForegroundWatcher? _watcher;
    private MainWindow? _window;
    private Views.OsdWindow? _osd;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            // another instance is running: ask it to show its window
            try { EventWaitHandle.OpenExisting(InstanceName + ".Show").Set(); } catch { /* ignore */ }
            Shutdown();
            return;
        }
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.InvokeAsync(ShowMainWindow), null, -1, false);

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(ex.Exception.Message, "Fortrek Plus — erro", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        _vm = new MainViewModel();
        _tray = new TrayService();
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.ExitRequested += async (_, _) => await ExitAsync();
        _tray.ProfileRequested += async (_, name) => await _vm.ActivateByNameAsync(name);
        _vm.TrayStateChanged += (_, _) => UpdateTray();
        _vm.Notification += (_, n) => _tray.Notify(n.Title, n.Text, n.Warning);
        _osd = new Views.OsdWindow();
        _vm.OsdRequested += (_, o) => _osd.Flash(o.Title, o.Value, o.Accent);
        _tray.DpiItems = () => !_vm.HasEditor ? [] :
            _vm.Editor.Stages.Where(s => s.IsEnabled)
                .Select(s => ($"Estágio {s.Number}: {s.Dpi:N0} DPI", s.IsActive, (Action)(() => _vm.SelectDpiStage(s.Index))));
        _tray.RateItems = () => !_vm.HasEditor ? [] :
            ViewModels.Choices.ReportRates
                .Select(r => ($"{r.Name} Hz", r == _vm.Editor.ReportRate, (Action)(() => _vm.SetReportRate(r.Value))));
        UpdateTray();

        _watcher = new ForegroundWatcher();
        _watcher.ProcessChanged += (_, exe) => _vm.OnForegroundProcess(exe);
        _watcher.Start();

        _vm.Start();

        var snap = Array.IndexOf(e.Args, "--snapshot");
        if (snap >= 0 && snap + 1 < e.Args.Length)
        {
            ShowMainWindow();
            _ = SnapshotAsync(e.Args[snap + 1]);
            return;
        }

        var startHidden = e.Args.Contains("--tray") || _vm.Options.StartMinimized;
        if (!startHidden) ShowMainWindow();
    }

    /// <summary>Diagnostics: renders every page to PNG files in <paramref name="folder"/> and exits.</summary>
    private async Task SnapshotAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        await Task.Delay(9000); // let the mouse connect
        for (var i = 0; i < _window!.Nav.Items.Count; i++)
        {
            _window.Nav.SelectedIndex = i;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(300);
            var content = (System.Windows.FrameworkElement)_window.Content;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96,
                System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(content);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(folder, $"page{i}.png"));
            enc.Save(fs);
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
        if (_window is null)
        {
            _window = new MainWindow { DataContext = _vm };
            _window.Closing += async (_, args) =>
            {
                if (_exiting) return;
                if (_vm!.Options.CloseToTray)
                {
                    args.Cancel = true;
                    _window.Hide();
                    await _vm.FlushAsync();
                }
                else
                {
                    args.Cancel = true;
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
        _window?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _showSignal?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* not owner */ }
            _mutex.Dispose();
        }
        base.OnExit(e);
    }
}
