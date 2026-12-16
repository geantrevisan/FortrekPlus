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
    private DispatcherTimer? _updateTimer;
    private Views.UpdateWindow? _updateWindow;
    private UpdateInfo? _pendingUpdate;
    private string? _notifiedUpdate;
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
        SingleInstance.Listen(ShowMainWindow, () => _ = ExitAsync());
        // macOS: clicking the Dock icon while only the menu-bar item is left reopens the window
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) ShowMainWindow(); };

        _vm = new MainViewModel();
        _tray = new TrayService();
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.ExitRequested += async (_, _) => await ExitAsync();
        _tray.ProfileRequested += async (_, name) => await _vm.ActivateByNameAsync(name);
        _tray.UpdateRequested += async (_, _) => await CheckForUpdatesInteractiveAsync();
        _vm.UpdateCheckRequested += async (_, _) => await CheckForUpdatesInteractiveAsync();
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

        if (args.Contains("--demo") && args.Contains("--snapshot")) _vm.StartDemo();
        else _vm.Start();

        var snap = Array.IndexOf(args, "--snapshot");
        if (snap >= 0 && snap + 1 < args.Length)
        {
            ShowMainWindow();
            _ = SnapshotAsync(args[snap + 1]);
            return;
        }

        StartUpdateChecks();
        if (UpdateService.TakeLastError() is { } updateError)
        {
            _vm.StatusMessage = updateError;
            _notifier.Show("Fortrek Plus — atualização não aplicada", updateError, true);
        }
        // after an update the new version opens its window so the user sees it worked
        var startHidden = !args.Contains("--updated") && _tray.IsAvailable && (args.Contains("--tray") || _vm.Options.StartMinimized);
        if (!startHidden) ShowMainWindow();
    }

    // ---------- updates ----------

    /// <summary>Checks GitHub shortly after startup and then every 6 hours (at most once every 20 hours).</summary>
    private void StartUpdateChecks()
    {
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(6);
            await CheckForUpdatesInBackgroundAsync();
        };
        _updateTimer.Start();
    }

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        var options = _vm!.Options;
        if (!options.AutoCheckUpdates || _updateWindow is not null) return;
        if (options.LastUpdateCheckUtc is { } last && DateTime.UtcNow - last < TimeSpan.FromHours(20) && _pendingUpdate is null) return;
        try
        {
            var info = await UpdateService.CheckAsync();
            options.LastUpdateCheckUtc = DateTime.UtcNow;
            _vm.Save();
            SetPendingUpdate(info);
            if (info is null || info.VersionText == options.SkippedUpdateVersion || _notifiedUpdate == info.VersionText) return;
            _notifiedUpdate = info.VersionText;
            _notifier.Show("Fortrek Plus " + info.VersionText,
                "Nova versão disponível. Atualize pelo menu da bandeja ou em Ajustes e backup.", false);
        }
        catch (Exception)
        {
            // offline, proxy, GitHub rate limit…: try again on the next round, silently
        }
    }

    /// <summary>Settings button / tray item: always answers, even when there is nothing new.</summary>
    private async Task CheckForUpdatesInteractiveAsync()
    {
        if (_updateWindow is not null)
        {
            _updateWindow.Activate();
            return;
        }
        try
        {
            var info = _pendingUpdate ?? await UpdateService.CheckAsync();
            _vm!.Options.LastUpdateCheckUtc = DateTime.UtcNow;
            _vm.Save();
            SetPendingUpdate(info);
            if (info is null)
            {
                _vm.StatusMessage = $"Você já está usando a versão mais recente ({UpdateService.Format(UpdateService.CurrentVersion)}).";
                return;
            }
            ShowUpdate(info); // a manual check also offers a version that was skipped before
        }
        catch (Exception ex)
        {
            _vm!.StatusMessage = "Não foi possível verificar atualizações agora: " + ex.Message;
        }
    }

    private void SetPendingUpdate(UpdateInfo? info)
    {
        _pendingUpdate = info;
        _vm!.AvailableUpdate = info?.VersionText;
        _tray?.SetUpdate(info?.VersionText);
    }

    private void ShowUpdate(UpdateInfo info)
    {
        var window = new Views.UpdateWindow(info, ExitAsync);
        _updateWindow = window;
        window.Closed += (_, _) =>
        {
            if (window.Skipped)
            {
                _vm!.Options.SkippedUpdateVersion = info.VersionText;
                _vm.Save();
            }
            _updateWindow = null;
        };
        window.Show();
        window.Activate();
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
            var size = new PixelSize((int)content.Bounds.Width * 2, (int)content.Bounds.Height * 2);
            using var bmp = new RenderTargetBitmap(size, new Vector(192, 192));
            bmp.Render(content);
            bmp.Save(Path.Combine(folder, $"page{i}.png"), PngBitmapEncoderOptions.Default);
        }
        for (var i = 0; i < MainWindow.PageCount; i++)
        {
            _vm!.PageIndex = i;
            await Task.Delay(400);
            var page = new PixelSize((int)_window!.Bounds.Width * 2, (int)_window.Bounds.Height * 2);
            using var full = new RenderTargetBitmap(page, new Vector(192, 192));
            full.Render(_window);
            full.Save(Path.Combine(folder, $"window{i}.png"), PngBitmapEncoderOptions.Default);
        }
        _vm!.PageIndex = 0;
        await Task.Delay(400);
        var whole = new PixelSize((int)_window!.Bounds.Width * 2, (int)_window.Bounds.Height * 2);
        using (var shot = new RenderTargetBitmap(whole, new Vector(192, 192)))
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
                if (_vm!.Options.CloseToTray && _tray?.IsAvailable == true)
                {
                    HideToTray();
                    await _vm.FlushAsync();
                }
                else
                {
                    await ExitAsync();
                }
            };
            // minimizing also goes to the tray (no taskbar button left behind)
            _window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Window.WindowStateProperty && _window.WindowState == WindowState.Minimized
                    && _vm!.Options.CloseToTray && _tray?.IsAvailable == true && !_exiting)
                    HideToTray();
            };
        }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void HideToTray()
    {
        if (_window is null) return;
        _window.Hide();
        _window.WindowState = WindowState.Normal; // shown again restored, not minimized
        if (_vm!.Options.TrayNoticeShown) return;
        _vm.Options.TrayNoticeShown = true;
        _vm.Save();
        _notifier.Show("Fortrek Plus continua na bandeja",
            "Ele segue rodando para trocar perfis e avisar da bateria. Para encerrar, clique com o botão direito no ícone da bandeja e escolha Sair.", false);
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
        _updateTimer?.Stop();
        _watcher?.Dispose();
        _tray?.Dispose();
        _osd?.Close();
        _window?.Close();
        _lifetime?.Shutdown();
    }
}
