using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fortrek.App.Infrastructure;
using Fortrek.App.Services;
using Fortrek.Core.Model;
using Fortrek.Core.Protocol;
using Fortrek.Core.Services;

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

    public IEnumerable<AppIconViewModel> AppIcons =>
        Apps.Select(a => new AppIconViewModel(a, AppIconCache.Get(a, Model.AppPaths.GetValueOrDefault(a))));

    private bool _isActive;
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    public void SyncApps()
    {
        Model.Apps.Clear();
        Model.Apps.AddRange(Apps);
        foreach (var k in Model.AppPaths.Keys.Where(k => !Apps.Contains(k)).ToList()) Model.AppPaths.Remove(k);
        OnPropertyChanged(nameof(AppIcons));
    }
}

public sealed record AppIconViewModel(string Name, Bitmap? Icon)
{
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
}

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly MouseService _mouse = new();
    private readonly ProfileDocument _doc;
    private readonly DispatcherTimer _applyTimer;
    private readonly DispatcherTimer _systemTimer;
    private bool _pendingExplicitStage;
    private bool _lowBatteryWarned;
    private bool _applying;

    public EditorViewModel Editor { get; }
    public ObservableCollection<MacroRecord> MacroLibrary { get; }
    public MacroEditorViewModel Macros { get; }
    public ObservableCollection<ProfileViewModel> Profiles { get; } = [];
    public ObservableCollection<string> RunningApps { get; } = [];
    public AppOptions Options => _doc.Options;

    public event EventHandler? TrayStateChanged;
    public event EventHandler<(string Title, string Text, bool Warning)>? Notification;
    /// <summary>On-screen overlay request: title, value, accent color.</summary>
    public event EventHandler<(string Title, string Value, Color Accent)>? OsdRequested;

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
        MacroLibrary = new ObservableCollection<MacroRecord>(_doc.Macros);
        Editor.MacroLibrary = MacroLibrary;
        // a macro found on the mouse that the library doesn't have yet (e.g. made by the original app)
        Editor.MacroDiscovered += (_, m) => MacroLibrary.Add(m.Clone());
        Macros = new MacroEditorViewModel(MacroLibrary, Save, Editor.NotifyMacroEdited);

        _applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _applyTimer.Tick += async (_, _) => { _applyTimer.Stop(); await CommitEditsAsync(); };

        foreach (var p in _doc.Profiles) Profiles.Add(new ProfileViewModel(p));
        _active = Profiles.FirstOrDefault(p => p.Name == _doc.Options.DefaultProfile) ?? Profiles[0];
        _active.IsActive = true;
        _selected = _active;
        if (_active.Model.Settings is { } s) Editor.Load(s);

        _systemTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _systemTimer.Tick += (_, _) => { _systemTimer.Stop(); ApplySystemSettings(); };

        _mouse.StateChanged += (_, _) => Dispatcher.UIThread.Post(OnStateChanged);
        _mouse.SettingsLoaded += (_, s) => Dispatcher.UIThread.Post(() => OnSettingsLoaded(s));
        _mouse.BatteryChanged += (_, b) => Dispatcher.UIThread.Post(() => OnBattery(b));
        _mouse.DpiStageChanged += (_, i) => Dispatcher.UIThread.Post(() =>
        {
            Editor.ApplyDeviceStage(i);
            if (_active.Model.Settings is { } cur) cur.CurrentDpiStage = i;
            ShowDpiOsd(i);
        });

        NewProfileCommand = new RelayCommand(() => AddProfile(copyFrom: null));
        DuplicateProfileCommand = new RelayCommand(() => AddProfile(copyFrom: Selected));
        DeleteProfileCommand = new RelayCommand(async () => await DeleteSelectedAsync(), () => Profiles.Count > 1 && Selected is not null);
        ActivateProfileCommand = new RelayCommand(p => { if (p is ProfileViewModel vm) _ = ActivateAsync(vm, manual: true); });
        SetDefaultCommand = new RelayCommand(() => { if (Selected is not null) { _doc.Options.DefaultProfile = Selected.Name; OnPropertyChanged(nameof(DefaultProfileName)); Save(); } });
        AddRunningAppCommand = new RelayCommand(() => AddApp(SelectedRunningApp, SelectedRunningApp is null ? null : PlatformApps.FindExecutablePath(SelectedRunningApp)), () => !string.IsNullOrEmpty(SelectedRunningApp) && Selected is not null);
        BrowseAppCommand = new RelayCommand(async () => await BrowseAppAsync(), () => Selected is not null);
        RemoveAppCommand = new RelayCommand(p => { if (p is string app && Selected is not null) { Selected.Apps.Remove(app); Selected.SyncApps(); Save(); } });
        RefreshRunningAppsCommand = new RelayCommand(RefreshRunningApps);
        ExportCommand = new RelayCommand(async () => await ExportAsync());
        ImportCommand = new RelayCommand(async () => await ImportAsync());
        ReloadCommand = new RelayCommand(async () => await ReloadFromMouseAsync(), () => IsConnected);
        FactoryResetCommand = new RelayCommand(async () => await FactoryResetAsync(), () => IsConnected);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        NavigateCommand = new RelayCommand(p => { if (p is not null && int.TryParse(p.ToString(), out var i)) PageIndex = i; });
        NewProfileAndEditCommand = new RelayCommand(() => { AddProfile(copyFrom: _active); PageIndex = Pages.Profiles; });
        EditActiveProfileCommand = new RelayCommand(() => { Selected = _active; PageIndex = Pages.Profiles; });
        ToggleTipsCommand = new RelayCommand(() => TipsExpanded = !TipsExpanded);
        TogglePollingTestCommand = new RelayCommand(TogglePollingTest);

        Editor.PropertyChanged += (_, _) => RaiseSummaries();
        Editor.Changed += (_, _) => RaiseSummaries();
        foreach (var st in Editor.Stages) st.PropertyChanged += (_, _) => RaiseSummaries();
        Profiles.CollectionChanged += (_, _) => OnPropertyChanged(nameof(AllAppIcons));
        ReadWindowsSettings();
    }

    // ---------- Navigation ----------
    public static class Pages
    {
        public const int Overview = 0, Performance = 1, Buttons = 2, Lighting = 3, Power = 4, Profiles = 5, Macros = 6, Settings = 7;
    }

    private int _pageIndex;
    public int PageIndex { get => _pageIndex; set => Set(ref _pageIndex, value); }
    public ICommand NavigateCommand { get; }
    public ICommand NewProfileAndEditCommand { get; }
    public ICommand EditActiveProfileCommand { get; }

    // ---------- Overview summaries ----------
    public string DpiSummary => HasEditor ? $"{Editor.CurrentStage.Dpi:N0} (Estágio {Editor.CurrentStage.Number})" : "—";
    public string RateSummary => HasEditor ? $"{Editor.ReportRate.Value.ToHz():N0} Hz" : "—";
    public string LightSummary => !HasEditor ? "—" : Editor.LightIsOn ? $"{Editor.LightMode.Name} ({Editor.BrightnessPercent}%)" : "Desligada";
    public string PowerSummary => (_battery is { } b ? $"{b}%" : "—") + (_isCharging ? " · carregando" : HasEditor ? $" · repouso {Editor.SleepTime.Name}" : "");
    public string ConnectionDetail => State switch
    {
        ConnectionState.Connected => _mouse.DeviceName?.Contains("USB") == true && !_demo ? "Conectado (cabo USB)" : "Conectado (sem fio)",
        ConnectionState.ReceiverOnly => "Em repouso — mova o mouse",
        _ => "Desconectado",
    };
    public string StageCountText => HasEditor ? $"DPI ({Editor.StageCount} estágio{(Editor.StageCount > 1 ? "s" : "")})" : "DPI";
    public IEnumerable<DpiStageViewModel> EnabledStages => Editor.Stages.Where(s => s.IsEnabled).ToList();
    public string ProfilesSummary => $"{Profiles.Count} perfil{(Profiles.Count > 1 ? "s" : "")} · {Profiles.Sum(p => p.Apps.Count)} app(s)";
    public IEnumerable<AppIconViewModel> AllAppIcons => Profiles.SelectMany(p => p.AppIcons).Take(6).ToList();

    /// <summary>Overview glow color: follows the LED (single color or rainbow); grey when off.</summary>
    public IBrush GlowBrush
    {
        get
        {
            if (!HasEditor || !Editor.LightIsOn)
                return EditorViewModel.Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x3C)));
            if (Editor.LightUsesColor) return Editor.LightBrush;
            var g = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            };
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x3D, 0x9A), 0));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x7C, 0x4D, 0xFF), 0.35));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x00, 0xB0, 0xFF), 0.65));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x00, 0xE6, 0x76), 1));
            return g.ToImmutable();
        }
    }

    private void RaiseSummaries()
    {
        foreach (var n in new[] { nameof(DpiSummary), nameof(RateSummary), nameof(LightSummary), nameof(PowerSummary),
                     nameof(StageCountText), nameof(EnabledStages), nameof(GlowBrush), nameof(Tips), nameof(FirstTip) })
            OnPropertyChanged(n);
    }

    // ---------- Quick actions (tray) ----------
    public void SelectDpiStage(int index)
    {
        if (!HasEditor || index < 0 || index >= Editor.StageCount) return;
        Editor.SetActiveStage(index);
        ShowDpiOsd(index);
    }

    public void SetReportRate(ReportRate rate)
    {
        if (!HasEditor) return;
        Editor.ReportRate = Choices.ReportRates.First(o => o.Value == rate);
        if (_doc.Options.ShowOsd)
            OsdRequested?.Invoke(this, ("Taxa de atualização", $"{rate.ToHz():N0} Hz", Color.FromRgb(0x00, 0xC8, 0x96)));
    }

    // ---------- System pointer settings (Windows / GNOME), applied after the slider settles ----------
    private int _winSpeed, _winScroll, _winDoubleClick;
    private bool _winPrecision;
    private SystemMouseSettings.Feature _systemDirty;

    public string PointerSettingsText => SystemMouseSettings.Description;
    public bool CanSetPointerSpeed => SystemMouseSettings.Supports.HasFlag(SystemMouseSettings.Feature.PointerSpeed);
    public bool CanSetScrollLines => SystemMouseSettings.Supports.HasFlag(SystemMouseSettings.Feature.ScrollLines);
    public bool CanSetDoubleClick => SystemMouseSettings.Supports.HasFlag(SystemMouseSettings.Feature.DoubleClick);
    public bool CanSetAcceleration => SystemMouseSettings.Supports.HasFlag(SystemMouseSettings.Feature.Acceleration);

    private void QueueSystem(SystemMouseSettings.Feature f)
    {
        _systemDirty |= f;
        _systemTimer.Stop();
        _systemTimer.Start();
    }

    private void ApplySystemSettings()
    {
        var dirty = _systemDirty;
        _systemDirty = SystemMouseSettings.Feature.None;
        try
        {
            if (dirty.HasFlag(SystemMouseSettings.Feature.PointerSpeed)) SystemMouseSettings.PointerSpeed = _winSpeed;
            if (dirty.HasFlag(SystemMouseSettings.Feature.ScrollLines)) SystemMouseSettings.ScrollLines = _winScroll;
            if (dirty.HasFlag(SystemMouseSettings.Feature.DoubleClick)) SystemMouseSettings.DoubleClickMs = _winDoubleClick;
            if (dirty.HasFlag(SystemMouseSettings.Feature.Acceleration)) SystemMouseSettings.EnhancePointerPrecision = _winPrecision;
        }
        catch (Exception e)
        {
            StatusMessage = "Não foi possível alterar o ajuste do sistema: " + e.Message;
        }
    }

    public void ReadWindowsSettings()
    {
        _winSpeed = SystemMouseSettings.PointerSpeed;
        _winScroll = SystemMouseSettings.ScrollLines;
        _winDoubleClick = SystemMouseSettings.DoubleClickMs;
        _winPrecision = SystemMouseSettings.EnhancePointerPrecision;
        OnPropertyChanged(nameof(WinPointerSpeed));
        OnPropertyChanged(nameof(WinScrollLines));
        OnPropertyChanged(nameof(WinDoubleClickMs));
        OnPropertyChanged(nameof(WinEnhancePrecision));
        OnPropertyChanged(nameof(Tips));
        OnPropertyChanged(nameof(FirstTip));
    }

    public int WinPointerSpeed
    {
        get => _winSpeed;
        set { if (Set(ref _winSpeed, Math.Clamp(value, 1, 20))) QueueSystem(SystemMouseSettings.Feature.PointerSpeed); }
    }

    public int WinScrollLines
    {
        get => _winScroll;
        set { if (Set(ref _winScroll, Math.Clamp(value, 1, 20))) QueueSystem(SystemMouseSettings.Feature.ScrollLines); }
    }

    public int WinDoubleClickMs
    {
        get => _winDoubleClick;
        set { if (Set(ref _winDoubleClick, Math.Clamp(value / 10 * 10, 200, 900))) QueueSystem(SystemMouseSettings.Feature.DoubleClick); }
    }

    public bool WinEnhancePrecision
    {
        get => _winPrecision;
        set
        {
            if (!Set(ref _winPrecision, value)) return;
            QueueSystem(SystemMouseSettings.Feature.Acceleration);
            OnPropertyChanged(nameof(Tips));
            OnPropertyChanged(nameof(FirstTip));
        }
    }

    // ---------- Tips ----------
    private bool _tipsExpanded;
    public bool TipsExpanded { get => _tipsExpanded; set => Set(ref _tipsExpanded, value); }
    public ICommand ToggleTipsCommand { get; }

    public IReadOnlyList<string> Tips
    {
        get
        {
            var t = new List<string>();
            if (HasEditor)
            {
                if (_battery is { } b && b <= 30 && !_isCharging && Editor.LightIsOn)
                    t.Add($"Bateria em {b}%: desligar a iluminação aumenta bastante a duração.");
                if (Editor.ReportRate.Value.ToHz() > 1000)
                    t.Add("Taxas acima de 1.000 Hz gastam mais bateria e CPU; use só em jogos competitivos.");
                if (Editor.Debounce < 4)
                    t.Add("Debounce abaixo de 4 ms pode gerar clique duplo; aumente se isso acontecer.");
                if (Editor.AngleSnap)
                    t.Add("A correção de ângulo endireita o movimento e atrapalha a mira; desligue para jogos.");
            }
            if (_winPrecision && CanSetAcceleration)
                t.Add(OperatingSystem.IsWindows()
                    ? "A opção do Windows 'Aumentar precisão do ponteiro' acelera o mouse; desligue para mira consistente."
                    : "A aceleração do ponteiro do sistema muda a distância conforme a velocidade; desligue para mira consistente.");
            t.Add("Para jogos (FPS): 1.000 Hz, DPI entre 800 e 1.600 e iluminação desligada para maior desempenho e bateria.");
            return t;
        }
    }

    public string FirstTip => Tips[0];

    // ---------- Polling-rate test ----------
    public PollingRateMeter PollingMeter { get; } = new();
    public ICommand TogglePollingTestCommand { get; }

    private void TogglePollingTest()
    {
        if (PollingMeter.IsRunning) { PollingMeter.Stop(); return; }
        PollingMeter.Start(Dialogs.Owner());
    }

    public void Start()
    {
        RefreshRunningApps();
        _mouse.Start();
    }

    private bool _demo;

    /// <summary>
    /// README screenshots (<c>--snapshot &lt;pasta&gt; --demo</c>): shows a sample mouse instead of opening the receiver.
    /// </summary>
    public void StartDemo()
    {
        _demo = true;
        var sample = new MouseSettings
        {
            DpiColors =
            [
                new(0xFF, 0x3D, 0x5A), new(0xFF, 0x9F, 0x1C), new(0x00, 0xC8, 0x96), new(0x00, 0xB0, 0xFF),
                new(0x7C, 0x4D, 0xFF), new(0xFF, 0x3D, 0x9A), new(0xFF, 0xFF, 0xFF), new(0xFF, 0xFF, 0xFF),
            ],
        };
        OnStateChanged();
        OnSettingsLoaded(sample);
        OnBattery(new BatteryStatus(82, 3950, false, false));
        StatusMessage = "";
    }

    // ---------- Status ----------
    public bool IsConnected => _demo || _mouse.State == ConnectionState.Connected;
    private ConnectionState State => _demo ? ConnectionState.Connected : _mouse.State;
    public bool HasBattery => _battery is not null;
    public bool HasEditor => _active.Model.Settings is not null;

    public string ConnectionText => State switch
    {
        ConnectionState.Connected => _demo ? "Mouse Fortrek 2.4G" : _mouse.DeviceName ?? "Conectado",
        ConnectionState.ReceiverOnly => _battery is null ? "Receptor conectado — mova o mouse" : "Mouse em repouso",
        _ => CompxDevice.LastOpenError is null ? "Procurando mouse…" : "Sem acesso ao receptor",
    };

    public string FirmwareText => _mouse.FirmwareVersion is { } v ? $"Firmware {v}" : "";

    private int? _battery;
    public int? BatteryPercent { get => _battery; private set { if (Set(ref _battery, value)) { OnPropertyChanged(nameof(BatteryText)); OnPropertyChanged(nameof(BatteryLow)); OnPropertyChanged(nameof(HasBattery)); OnPropertyChanged(nameof(PowerSummary)); } } }
    public string BatteryText => _battery is { } b ? $"{b}%" : "—";
    public bool BatteryLow => _battery is { } b && b <= _doc.Options.LowBatteryPercent && !_isCharging;
    private string _batteryDetail = "";
    public string BatteryDetail { get => _batteryDetail; private set => Set(ref _batteryDetail, value); }

    private string _status = "";
    public string StatusMessage { get => _status; set => Set(ref _status, value); }

    // ---------- Profiles ----------
    private ProfileViewModel _active;
    public ProfileViewModel ActiveProfile
    {
        get => _active;
        set { if (value is not null && value != _active) _ = ActivateAsync(value, manual: true); }
    }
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
    public string AboutText =>
        $"Fortrek Plus {UpdateService.Format(UpdateService.CurrentVersion)} — configurador independente para mouses Fortrek (Compx 3554:F5D5 / F511), " +
        $"em .NET 10 e Avalonia, para Windows, Linux e macOS. Não é afiliado à fabricante.";

    // ---------- Updates (checked by App, shown on the Settings page) ----------
    private string? _availableUpdate;

    /// <summary>Raised by the "Verificar atualizações" button; App answers even when there is nothing new.</summary>
    public event EventHandler? UpdateCheckRequested;
    public ICommand CheckUpdatesCommand => _checkUpdates ??= new RelayCommand(() => UpdateCheckRequested?.Invoke(this, EventArgs.Empty));
    private ICommand? _checkUpdates;

    public bool AutoCheckUpdates
    {
        get => _doc.Options.AutoCheckUpdates;
        set { _doc.Options.AutoCheckUpdates = value; OnPropertyChanged(); Save(); }
    }

    /// <summary>Version text of a newer release found by the last check, or null.</summary>
    public string? AvailableUpdate
    {
        get => _availableUpdate;
        set
        {
            if (!Set(ref _availableUpdate, value)) return;
            OnPropertyChanged(nameof(UpdateText));
            OnPropertyChanged(nameof(UpdateButtonText));
            OnPropertyChanged(nameof(HasUpdate));
        }
    }

    public bool HasUpdate => _availableUpdate is not null;
    public string UpdateText => _availableUpdate is { } v
        ? $"A versão {v} está disponível (você usa a {UpdateService.Format(UpdateService.CurrentVersion)})."
        : $"Versão instalada: {UpdateService.Format(UpdateService.CurrentVersion)}.";
    public string UpdateButtonText => _availableUpdate is { } v ? $"Atualizar para {v}…" : "Verificar atualizações";

    public string BrowseAppLabel => OperatingSystem.IsWindows() ? "Procurar .exe…" : OperatingSystem.IsMacOS() ? "Procurar app…" : "Procurar…";

    /// <summary>Shown when the foreground program cannot be detected on this desktop (e.g. a native Wayland session).</summary>
    public string? AutoSwitchNote => PlatformApps.CanDetectForeground ? null
        : "Esta sessão não informa o programa ativo (Wayland sem XWayland). A troca automática funciona com jogos e apps X11/XWayland; nos demais, troque pelo menu da bandeja.";

    public bool StartWithSystem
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
        if (State == ConnectionState.Disconnected)
        {
            // receiver unplugged: forget the reading. While the mouse only sleeps, keep the last one.
            BatteryPercent = null;
            IsCharging = false;
        }
        OnPropertyChanged(nameof(HasBattery));
        OnPropertyChanged(nameof(ConnectionDetail));
        RaiseSummaries();
        if (_mouse.State == ConnectionState.Disconnected && CompxDevice.LastOpenError is { } err) StatusMessage = err;
        RelayCommand.InvalidateAll();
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
            RaiseSummaries();
            StatusMessage = "Configuração lida do mouse.";
            return;
        }
        Editor.Load(_active.Model.Settings);
        Editor.ApplyDeviceStage(device.CurrentDpiStage);
        await PushAsync(_active.Model.Settings, explicitStage: false, quietIfNoChange: true);
    }

    private bool _isCharging;
    public bool IsCharging { get => _isCharging; private set { if (Set(ref _isCharging, value)) { OnPropertyChanged(nameof(ChargeText)); OnPropertyChanged(nameof(PowerSummary)); } } }
    public string ChargeText => !_isCharging ? "" : _battery >= 100 ? "Carregado" : "Carregando";
    private readonly ChargeEstimator _charge = new();

    /// <summary>"~1 h 20 min para 100%" while charging; marked as an estimate until this session's speed is measured.</summary>
    public string ChargeEtaText
    {
        get
        {
            if (!_isCharging || _charge.Remaining is not { } left) return "";
            if (left <= TimeSpan.Zero) return "Carga completa";
            var mins = (int)Math.Ceiling(left.TotalMinutes / 5.0) * 5; // 5-minute steps avoid jitter
            var text = mins >= 60 ? $"{mins / 60} h {mins % 60:00} min" : $"{mins} min";
            var done = DateTime.Now.AddMinutes(mins);
            return _charge.IsMeasured
                ? $"~{text} para 100% (às {done:HH:mm})"
                : $"~{text} para 100% (estimativa inicial)";
        }
    }
    private bool _fullNotified;

    private void OnBattery(BatteryStatus b)
    {
        var wasCharging = _isCharging;
        BatteryPercent = b.Percent;
        IsCharging = b.Charging;
        _charge.LearnedRate = _doc.Options.LearnedChargeRate;
        _charge.AddSample(DateTime.Now, b.Percent, b.Charging);
        if (Math.Abs(_charge.LearnedRate - _doc.Options.LearnedChargeRate) > 1e-6)
        {
            _doc.Options.LearnedChargeRate = _charge.LearnedRate;
            Save();
        }
        OnPropertyChanged(nameof(ChargeText));
        OnPropertyChanged(nameof(ChargeEtaText));
        RaiseSummaries();
        BatteryDetail = $"{b.Millivolts / 1000.0:0.00} V" + (b.Wired ? " · cabo USB" : " · sem fio");

        if (b.Charging && !wasCharging)
        {
            _fullNotified = false;
            Notification?.Invoke(this, ("Carregando", $"O mouse está carregando ({b.Percent}%). {ChargeEtaText}", false));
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
        RaiseSummaries();
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
        StatusMessage = manual ? $"Perfil \"{profile.Name}\" ativado." : $"Perfil \"{profile.Name}\" ativado automaticamente.";
        if (_doc.Options.ShowOsd)
            OsdRequested?.Invoke(this, ("Perfil", profile.Name, Color.FromRgb(0x00, 0xC8, 0x96)));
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

    private async Task DeleteSelectedAsync()
    {
        if (Selected is not { } p || Profiles.Count <= 1) return;
        if (!await Dialogs.ConfirmAsync($"Excluir o perfil \"{p.Name}\"?") || !Profiles.Contains(p))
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

    private void AddApp(string? exe, string? path = null)
    {
        if (Selected is null || string.IsNullOrWhiteSpace(exe)) return;
        if (path is not null) Selected.Model.AppPaths[exe] = path;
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

    private async Task BrowseAppAsync()
    {
        var path = OperatingSystem.IsWindows()
            ? await Dialogs.OpenFileAsync("Escolher programa", "Programas", "*.exe")
            : OperatingSystem.IsMacOS()
                ? await Dialogs.OpenFileAsync("Escolher programa", "Aplicativos", "*.app")
                : await Dialogs.OpenFileAsync("Escolher programa", "Todos os arquivos", "*");
        if (path is not null) AddApp(PlatformApps.NameFromPath(path), path);
    }

    private void OpenDataFolder()
    {
        Directory.CreateDirectory(ProfileStore.Folder);
        var opener = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
        try
        {
            Process.Start(new ProcessStartInfo(opener) { ArgumentList = { ProfileStore.Folder }, UseShellExecute = false });
        }
        catch (Exception)
        {
            StatusMessage = "Pasta de dados: " + ProfileStore.Folder;
        }
    }

    private void RefreshRunningApps()
    {
        var names = PlatformApps.WindowedProcessNames();
        RunningApps.Clear();
        foreach (var n in names) RunningApps.Add(n);
    }

    public void Save()
    {
        foreach (var p in Profiles) p.SyncApps();
        _doc.Macros = [.. MacroLibrary];
        try
        {
            ProfileStore.Save(_doc);
        }
        catch (Exception e)
        {
            StatusMessage = "Não foi possível salvar: " + e.Message;
        }
        OnPropertyChanged(nameof(ProfileNames));
        OnPropertyChanged(nameof(ProfilesSummary));
        OnPropertyChanged(nameof(AllAppIcons));
        TrayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---------- Backup ----------
    private async Task ExportAsync()
    {
        var file = await Dialogs.SaveFileAsync("Exportar backup", $"fortrek-backup-{DateTime.Now:yyyyMMdd-HHmm}.json",
            "Backup Fortrek Plus", "*.json");
        if (file is null) return;
        if (_applyTimer.IsEnabled) { _applyTimer.Stop(); _active.Model.Settings = Editor.ToSettings(); }
        Save();
        try
        {
            ProfileStore.Export(_doc, file);
            StatusMessage = "Backup exportado: " + Path.GetFileName(file);
        }
        catch (Exception e)
        {
            StatusMessage = "Falha ao exportar: " + e.Message;
        }
    }

    private async Task ImportAsync()
    {
        var file = await Dialogs.OpenFileAsync("Importar backup", "Backup Fortrek Plus", "*.json");
        if (file is null) return;
        ProfileDocument imported;
        try
        {
            imported = ProfileStore.Import(file);
        }
        catch (Exception e)
        {
            StatusMessage = "Arquivo inválido: " + e.Message;
            return;
        }
        if (!await Dialogs.ConfirmAsync($"Importar {imported.Profiles.Count} perfil(is)? Os perfis atuais serão substituídos."))
            return;

        _doc.Profiles.Clear();
        _doc.Profiles.AddRange(imported.Profiles);
        _doc.Options.DefaultProfile = imported.Options.DefaultProfile;
        _doc.Options.AutoSwitchProfiles = imported.Options.AutoSwitchProfiles;
        _doc.Options.LowBatteryPercent = imported.Options.LowBatteryPercent;
        foreach (var m in imported.Macros.Where(m => !MacroLibrary.Contains(m))) MacroLibrary.Add(m);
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
        if (!await Dialogs.ConfirmAsync("Restaurar as configurações de fábrica do mouse? O perfil ativo também será redefinido.", warning: true))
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

    public ValueTask DisposeAsync()
    {
        _systemTimer.Stop();
        ApplySystemSettings();
        PollingMeter.Dispose();
        return _mouse.DisposeAsync();
    }
}
