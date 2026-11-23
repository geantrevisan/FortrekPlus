using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Fortrek.App.Infrastructure;
using Fortrek.App.Services;
using Fortrek.Core.Model;
using Fortrek.Core.Services;
using Microsoft.Win32;

namespace Fortrek.App.ViewModels;

public sealed class ProfileViewModel(Profile model) : ObservableObject
{
    public Profile Model { get; } = model;

    public string Name
    {
        get => Model.Name;
        set
        {
            value = value.Trim();
            if (value.Length == 0 || value == Model.Name) return;
            Model.Name = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<string> Apps { get; } = new(model.Apps);

    private bool _isActive;
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    public void SyncApps()
    {
        Model.Apps.Clear();
        Model.Apps.AddRange(Apps);
    }
}

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly MouseService _mouse = new();
    private readonly ProfileDocument _doc;
    private readonly DispatcherTimer _applyTimer;
    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private bool _pendingExplicitStage;
    private bool _lowBatteryWarned;
    private bool _applying;

    public EditorViewModel Editor { get; }
    public ObservableCollection<ProfileViewModel> Profiles { get; } = [];
    public ObservableCollection<string> RunningApps { get; } = [];
    public AppOptions Options => _doc.Options;

    public event EventHandler? TrayStateChanged;
    public event EventHandler<(string Title, string Text, bool Warning)>? Notification;
    /// <summary>On-screen overlay request: title, value, accent color.</summary>
    public event EventHandler<(string Title, string Value, System.Windows.Media.Color Accent)>? OsdRequested;

    private void ShowDpiOsd(int stage)
    {
        if (!_doc.Options.ShowOsd || stage < 0 || stage >= Editor.Stages.Count) return;
        var st = Editor.Stages[stage];
        OsdRequested?.Invoke(this, ($"DPI · estágio {st.Number}", $"{st.Dpi:N0}", st.Color));
    }

    public MainViewModel()
    {
        _doc = ProfileStore.Load();
        Editor = new EditorViewModel(_mouse.Codec);
        Editor.Changed += (_, explicitStage) =>
        {
            _pendingExplicitStage |= explicitStage;
            _applyTimer!.Stop();
            _applyTimer.Start();
        };
        Editor.ValidationMessage += (_, m) => StatusMessage = m;

        _applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _applyTimer.Tick += async (_, _) => { _applyTimer.Stop(); await CommitEditsAsync(); };

        foreach (var p in _doc.Profiles) Profiles.Add(new ProfileViewModel(p));
        _active = Profiles.FirstOrDefault(p => p.Name == _doc.Options.DefaultProfile) ?? Profiles[0];
        _active.IsActive = true;
        _selected = _active;
        if (_active.Model.Settings is { } s) Editor.Load(s);

        _mouse.StateChanged += (_, _) => _ui.InvokeAsync(OnStateChanged);
        _mouse.SettingsLoaded += (_, s) => _ui.InvokeAsync(() => OnSettingsLoaded(s));
        _mouse.BatteryChanged += (_, b) => _ui.InvokeAsync(() => OnBattery(b));
        _mouse.DpiStageChanged += (_, i) => _ui.InvokeAsync(() =>
        {
            Editor.ApplyDeviceStage(i);
            if (_active.Model.Settings is { } cur) cur.CurrentDpiStage = i;
            ShowDpiOsd(i);
        });

        NewProfileCommand = new RelayCommand(() => AddProfile(copyFrom: null));
        DuplicateProfileCommand = new RelayCommand(() => AddProfile(copyFrom: Selected));
        DeleteProfileCommand = new RelayCommand(DeleteSelected, () => Profiles.Count > 1 && Selected is not null);
        ActivateProfileCommand = new RelayCommand(p => { if (p is ProfileViewModel vm) _ = ActivateAsync(vm, manual: true); });
        SetDefaultCommand = new RelayCommand(() => { if (Selected is not null) { _doc.Options.DefaultProfile = Selected.Name; OnPropertyChanged(nameof(DefaultProfileName)); Save(); } });
        AddRunningAppCommand = new RelayCommand(() => AddApp(SelectedRunningApp), () => !string.IsNullOrEmpty(SelectedRunningApp) && Selected is not null);
        BrowseAppCommand = new RelayCommand(BrowseApp, () => Selected is not null);
        RemoveAppCommand = new RelayCommand(p => { if (p is string app && Selected is not null) { Selected.Apps.Remove(app); Selected.SyncApps(); Save(); } });
        RefreshRunningAppsCommand = new RelayCommand(RefreshRunningApps);
        ExportCommand = new RelayCommand(Export);
        ImportCommand = new RelayCommand(async () => await ImportAsync());
        ReloadCommand = new RelayCommand(async () => await ReloadFromMouseAsync(), () => IsConnected);
        FactoryResetCommand = new RelayCommand(async () => await FactoryResetAsync(), () => IsConnected);
        OpenDataFolderCommand = new RelayCommand(() => { Directory.CreateDirectory(ProfileStore.Folder); Process.Start("explorer.exe", ProfileStore.Folder); });
    }

    public void Start()
    {
        RefreshRunningApps();
        _mouse.Start();
    }

    // ---------- Status ----------
    public bool IsConnected => _mouse.State == ConnectionState.Connected;
    public bool HasBattery => _battery is not null;
    public bool HasEditor => _active.Model.Settings is not null;

    public string ConnectionText => _mouse.State switch
    {
        ConnectionState.Connected => _mouse.DeviceName ?? "Conectado",
        ConnectionState.ReceiverOnly => _battery is null ? "Receptor conectado — mova o mouse" : "Mouse em repouso",
        _ => "Procurando mouse…",
    };

    public string FirmwareText => _mouse.FirmwareVersion is { } v ? $"Firmware {v}" : "";

    private int? _battery;
    public int? BatteryPercent { get => _battery; private set { if (Set(ref _battery, value)) { OnPropertyChanged(nameof(BatteryText)); OnPropertyChanged(nameof(BatteryLow)); OnPropertyChanged(nameof(HasBattery)); } } }
    public string BatteryText => _battery is { } b ? $"{b}%" : "—";
    public bool BatteryLow => _battery is { } b && b <= _doc.Options.LowBatteryPercent && !_isCharging;
    private string _batteryDetail = "";
    public string BatteryDetail { get => _batteryDetail; private set => Set(ref _batteryDetail, value); }

    private string _status = "";
    public string StatusMessage { get => _status; set => Set(ref _status, value); }

    // ---------- Profiles ----------
    private ProfileViewModel _active;
    public ProfileViewModel ActiveProfile => _active;
    public string DefaultProfileName => _doc.Options.DefaultProfile;

    private ProfileViewModel? _selected;
    public ProfileViewModel? Selected { get => _selected; set => Set(ref _selected, value); }

    private string? _selectedRunningApp;
    public string? SelectedRunningApp { get => _selectedRunningApp; set => Set(ref _selectedRunningApp, value); }

    public ICommand NewProfileCommand { get; }
    public ICommand DuplicateProfileCommand { get; }
    public ICommand DeleteProfileCommand { get; }
    public ICommand ActivateProfileCommand { get; }
    public ICommand SetDefaultCommand { get; }
    public ICommand AddRunningAppCommand { get; }
    public ICommand BrowseAppCommand { get; }
    public ICommand RemoveAppCommand { get; }
    public ICommand RefreshRunningAppsCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ReloadCommand { get; }
    public ICommand FactoryResetCommand { get; }
    public ICommand OpenDataFolderCommand { get; }

    public IEnumerable<string> ProfileNames => Profiles.Select(p => p.Name);

    // ---------- App options ----------
    public bool StartWithWindows
    {
        get => StartupRegistration.IsEnabled;
        set
        {
            try { StartupRegistration.Set(value); } catch (Exception e) { StatusMessage = e.Message; }
            OnPropertyChanged();
        }
    }

    public bool CloseToTray { get => _doc.Options.CloseToTray; set { _doc.Options.CloseToTray = value; OnPropertyChanged(); Save(); } }
    public bool StartMinimized { get => _doc.Options.StartMinimized; set { _doc.Options.StartMinimized = value; OnPropertyChanged(); Save(); } }
    public bool ShowOsd { get => _doc.Options.ShowOsd; set { _doc.Options.ShowOsd = value; OnPropertyChanged(); Save(); } }
    public bool AutoSwitch { get => _doc.Options.AutoSwitchProfiles; set { _doc.Options.AutoSwitchProfiles = value; OnPropertyChanged(); Save(); } }
    public int LowBatteryPercent
    {
        get => _doc.Options.LowBatteryPercent;
        set { _doc.Options.LowBatteryPercent = Math.Clamp(value, 5, 50); OnPropertyChanged(); OnPropertyChanged(nameof(BatteryLow)); Save(); }
    }

    // ---------- Device events ----------
    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(FirmwareText));
        if (_mouse.State == ConnectionState.Disconnected)
        {
            // receiver unplugged: forget the reading. While the mouse only sleeps, keep the last one.
            BatteryPercent = null;
            IsCharging = false;
        }
        OnPropertyChanged(nameof(HasBattery));
        CommandManager.InvalidateRequerySuggested();
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async void OnSettingsLoaded(MouseSettings device)
    {
        OnPropertyChanged(nameof(FirmwareText));
        if (_active.Model.Settings is null)
        {
            // first connection: adopt what is stored in the mouse
            _active.Model.Settings = device.Clone();
            Save();
            Editor.Load(device);
            OnPropertyChanged(nameof(HasEditor));
            StatusMessage = "Configuração lida do mouse.";
            return;
        }
        Editor.Load(_active.Model.Settings);
        Editor.ApplyDeviceStage(device.CurrentDpiStage);
        await PushAsync(_active.Model.Settings, explicitStage: false, quietIfNoChange: true);
    }

    private bool _isCharging;
    public bool IsCharging { get => _isCharging; private set { if (Set(ref _isCharging, value)) OnPropertyChanged(nameof(ChargeText)); } }
    public string ChargeText => !_isCharging ? "" : _battery >= 100 ? "Carregado" : "Carregando";
    private bool _fullNotified;

    private void OnBattery(BatteryStatus b)
    {
        var wasCharging = _isCharging;
        BatteryPercent = b.Percent;
        IsCharging = b.Charging;
        OnPropertyChanged(nameof(ChargeText));
        BatteryDetail = $"{b.Millivolts / 1000.0:0.00} V" + (b.Wired ? " · cabo USB" : " · sem fio");

        if (b.Charging && !wasCharging)
        {
            _fullNotified = false;
            Notification?.Invoke(this, ("Carregando", $"O mouse está carregando ({b.Percent}%).", false));
        }
        else if (!b.Charging && wasCharging && b.Percent < 100)
        {
            Notification?.Invoke(this, ("Carregamento interrompido", $"O mouse parou de carregar em {b.Percent}%.", false));
        }
        if (b.Charging && b.Percent >= 100 && !_fullNotified)
        {
            _fullNotified = true;
            Notification?.Invoke(this, ("Bateria carregada", "O mouse está com 100%. Já pode desconectar o cabo.", false));
        }

        if (BatteryLow && !_lowBatteryWarned && !b.Charging)
        {
            _lowBatteryWarned = true;
            Notification?.Invoke(this, ("Bateria fraca", $"O mouse está com {b.Percent}% de bateria. Conecte o cabo para carregar.", true));
        }
        else if (b.Charging || b.Percent > _doc.Options.LowBatteryPercent + 5)
        {
            _lowBatteryWarned = false;
        }
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- Applying ----------
    private async Task CommitEditsAsync()
    {
        var settings = Editor.ToSettings();
        _active.Model.Settings = settings;
        Save();
        var explicitStage = _pendingExplicitStage;
        _pendingExplicitStage = false;
        await PushAsync(settings, explicitStage, quietIfNoChange: false);
    }

    private async Task PushAsync(MouseSettings settings, bool explicitStage, bool quietIfNoChange)
    {
        if (!IsConnected)
        {
            StatusMessage = "Salvo no perfil (mouse desconectado — será aplicado ao reconectar).";
            return;
        }
        if (_applying)
        {
            // a write is in flight; try again shortly with the latest edits
            _pendingExplicitStage |= explicitStage;
            _applyTimer.Start();
            return;
        }
        _applying = true;
        try
        {
            var n = await _mouse.ApplyAsync(settings, keepDeviceDpiStage: !explicitStage);
            if (n > 0 || !quietIfNoChange)
                StatusMessage = n == 0 ? "Nada a alterar." : $"Aplicado ao mouse ({n} bloco{(n > 1 ? "s" : "")}).";
        }
        catch (Exception e)
        {
            StatusMessage = "Falha ao gravar: " + e.Message;
        }
        finally
        {
            _applying = false;
        }
    }

    public async Task ActivateAsync(ProfileViewModel profile, bool manual)
    {
        if (profile == _active) return;
        await FlushAsync();

        _active.IsActive = false;
        _active = profile;
        _active.IsActive = true;
        if (_active.Model.Settings is null)
        {
            // never configured: start from the previous profile/device
            _active.Model.Settings = Editor.ToSettings();
            Save();
        }
        Editor.Load(_active.Model.Settings);
        OnPropertyChanged(nameof(ActiveProfile));
        OnPropertyChanged(nameof(HasEditor));
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
        StatusMessage = manual ? $"Perfil \"{profile.Name}\" ativado." : $"Perfil \"{profile.Name}\" ativado automaticamente.";
        if (_doc.Options.ShowOsd)
            OsdRequested?.Invoke(this, ("Perfil", profile.Name, System.Windows.Media.Color.FromRgb(0x00, 0xC8, 0x96)));
        await PushAsync(_active.Model.Settings, explicitStage: true, quietIfNoChange: true);
    }

    /// <summary>Called by the foreground watcher.</summary>
    public async void OnForegroundProcess(string exe)
    {
        if (!_doc.Options.AutoSwitchProfiles) return;
        var match = Profiles.FirstOrDefault(p => p.Apps.Any(a => string.Equals(a, exe, StringComparison.OrdinalIgnoreCase)))
                    ?? Profiles.FirstOrDefault(p => p.Name == _doc.Options.DefaultProfile);
        if (match is not null && match != _active)
            await ActivateAsync(match, manual: false);
    }

    public Task ActivateByNameAsync(string name) =>
        Profiles.FirstOrDefault(p => p.Name == name) is { } p ? ActivateAsync(p, manual: true) : Task.CompletedTask;

    // ---------- Profile management ----------
    private void AddProfile(ProfileViewModel? copyFrom)
    {
        var baseName = copyFrom is null ? "Novo perfil" : copyFrom.Name + " (cópia)";
        var name = baseName;
        for (var i = 2; Profiles.Any(p => p.Name == name); i++) name = $"{baseName} {i}";
        var source = copyFrom?.Model.Settings ?? _active.Model.Settings ?? Editor.ToSettings();
        var model = new Profile { Name = name, Settings = source.Clone() };
        _doc.Profiles.Add(model);
        var vm = new ProfileViewModel(model);
        Profiles.Add(vm);
        Selected = vm;
        Save();
    }

    private void DeleteSelected()
    {
        if (Selected is not { } p || Profiles.Count <= 1) return;
        if (MessageBox.Show($"Excluir o perfil \"{p.Name}\"?", "Fortrek Plus", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var idx = Profiles.IndexOf(p);
        Profiles.Remove(p);
        _doc.Profiles.Remove(p.Model);
        if (_doc.Options.DefaultProfile == p.Name) _doc.Options.DefaultProfile = Profiles[0].Name;
        Selected = Profiles[Math.Min(idx, Profiles.Count - 1)];
        if (p == _active) _ = ActivateAsync(Profiles.First(x => x.Name == _doc.Options.DefaultProfile), manual: true);
        OnPropertyChanged(nameof(DefaultProfileName));
        Save();
    }

    private void AddApp(string? exe)
    {
        if (Selected is null || string.IsNullOrWhiteSpace(exe)) return;
        if (Selected.Apps.Any(a => string.Equals(a, exe, StringComparison.OrdinalIgnoreCase))) return;
        foreach (var other in Profiles.Where(p => p != Selected))
        {
            var dup = other.Apps.FirstOrDefault(a => string.Equals(a, exe, StringComparison.OrdinalIgnoreCase));
            if (dup is null) continue;
            other.Apps.Remove(dup);
            other.SyncApps();
        }
        Selected.Apps.Add(exe);
        Selected.SyncApps();
        Save();
    }

    private void BrowseApp()
    {
        var dlg = new OpenFileDialog { Filter = "Programas (*.exe)|*.exe", Title = "Escolher programa" };
        if (dlg.ShowDialog() == true) AddApp(Path.GetFileName(dlg.FileName));
    }

    private void RefreshRunningApps()
    {
        var names = Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId; } catch { return false; } })
            .Select(p => p.ProcessName + ".exe")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        RunningApps.Clear();
        foreach (var n in names) RunningApps.Add(n);
    }

    public void Save()
    {
        foreach (var p in Profiles) p.SyncApps();
        try
        {
            ProfileStore.Save(_doc);
        }
        catch (Exception e)
        {
            StatusMessage = "Não foi possível salvar: " + e.Message;
        }
        OnPropertyChanged(nameof(ProfileNames));
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- Backup ----------
    private void Export()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Backup Fortrek Plus (*.json)|*.json",
            FileName = $"fortrek-backup-{DateTime.Now:yyyyMMdd-HHmm}.json",
        };
        if (dlg.ShowDialog() != true) return;
        if (_applyTimer.IsEnabled) { _applyTimer.Stop(); _active.Model.Settings = Editor.ToSettings(); }
        Save();
        try
        {
            ProfileStore.Export(_doc, dlg.FileName);
            StatusMessage = "Backup exportado: " + Path.GetFileName(dlg.FileName);
        }
        catch (Exception e)
        {
            StatusMessage = "Falha ao exportar: " + e.Message;
        }
    }

    private async Task ImportAsync()
    {
        var dlg = new OpenFileDialog { Filter = "Backup Fortrek Plus (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        ProfileDocument imported;
        try
        {
            imported = ProfileStore.Import(dlg.FileName);
        }
        catch (Exception e)
        {
            StatusMessage = "Arquivo inválido: " + e.Message;
            return;
        }
        if (MessageBox.Show($"Importar {imported.Profiles.Count} perfil(is)? Os perfis atuais serão substituídos.",
                "Fortrek Plus", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _doc.Profiles.Clear();
        _doc.Profiles.AddRange(imported.Profiles);
        _doc.Options.DefaultProfile = imported.Options.DefaultProfile;
        _doc.Options.AutoSwitchProfiles = imported.Options.AutoSwitchProfiles;
        _doc.Options.LowBatteryPercent = imported.Options.LowBatteryPercent;
        Profiles.Clear();
        foreach (var p in _doc.Profiles) Profiles.Add(new ProfileViewModel(p));
        _active = Profiles.First(p => p.Name == _doc.Options.DefaultProfile);
        _active.IsActive = true;
        Selected = _active;
        _active.Model.Settings ??= Editor.ToSettings();
        Editor.Load(_active.Model.Settings);
        OnPropertyChanged(nameof(ActiveProfile));
        OnPropertyChanged(nameof(DefaultProfileName));
        OnPropertyChanged(nameof(AutoSwitch));
        OnPropertyChanged(nameof(LowBatteryPercent));
        Save();
        StatusMessage = "Backup importado.";
        await PushAsync(_active.Model.Settings, explicitStage: true, quietIfNoChange: false);
    }

    private async Task ReloadFromMouseAsync()
    {
        try
        {
            var s = await _mouse.ReloadAsync();
            _active.Model.Settings = s;
            Editor.Load(s);
            Save();
            StatusMessage = "Configuração relida do mouse.";
        }
        catch (Exception e)
        {
            StatusMessage = "Falha ao ler: " + e.Message;
        }
    }

    private async Task FactoryResetAsync()
    {
        if (MessageBox.Show("Restaurar as configurações de fábrica do mouse? O perfil ativo também será redefinido.",
                "Fortrek Plus", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        try
        {
            var s = await _mouse.FactoryResetAsync();
            _active.Model.Settings = s;
            Editor.Load(s);
            Save();
            StatusMessage = "Configurações de fábrica restauradas.";
        }
        catch (Exception e)
        {
            StatusMessage = "Falha ao restaurar: " + e.Message;
        }
    }

    public async Task FlushAsync()
    {
        if (_applyTimer.IsEnabled)
        {
            _applyTimer.Stop();
            await CommitEditsAsync();
        }
    }

    public ValueTask DisposeAsync() => _mouse.DisposeAsync();
}
