using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using Fortrek.App.Infrastructure;
using Fortrek.Core.Model;
using Fortrek.Core.Protocol;

namespace Fortrek.App.ViewModels;

/// <summary>Bindable editor for one <see cref="MouseSettings"/>. Raises <see cref="Changed"/> on user edits.</summary>
public sealed class EditorViewModel : ObservableObject
{
    private readonly DpiCodec _codec;
    private MouseSettings _base = new();
    private bool _loading;

    /// <summary>Argument is true when the user explicitly picked the active DPI stage.</summary>
    public event EventHandler<bool>? Changed;
    public event EventHandler<string>? ValidationMessage;

    public EditorViewModel(DpiCodec codec)
    {
        _codec = codec;
        for (var i = 0; i < MouseSettings.DpiSlots; i++)
            Stages.Add(new DpiStageViewModel(this, i));
        string[] names = ["Botão esquerdo", "Botão direito", "Botão do scroll", "Lateral traseiro", "Lateral dianteiro", "Botão de DPI"];
        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
            Buttons.Add(new ButtonSlotViewModel(this, i, i < names.Length ? names[i] : $"Função extra {i - names.Length + 1}"));
        SelectStageCommand = new RelayCommand(p => { if (p is DpiStageViewModel s && s.IsEnabled) SetActiveStage(s.Index); });
    }

    public DpiCodec Codec => _codec;
    public int MinDpi => _codec.MinDpi;
    public int MaxDpi => _codec.MaxDpi;

    // ---------- Performance ----------
    public Option<ReportRate>[] ReportRates => Choices.ReportRates;
    private Option<ReportRate> _reportRate = Choices.ReportRates[3];
    public Option<ReportRate> ReportRate { get => _reportRate; set { if (Set(ref _reportRate, value)) Raise(); } }

    public ObservableCollection<DpiStageViewModel> Stages { get; } = [];
    public ICommand SelectStageCommand { get; }

    private int _stageCount = 6;
    public int StageCount
    {
        get => _stageCount;
        set
        {
            value = Math.Clamp(value, 1, MouseSettings.DpiSlots);
            if (!Set(ref _stageCount, value)) return;
            foreach (var s in Stages) s.Refresh();
            if (_activeStage >= value) SetActiveStage(value - 1, raise: false);
            Raise();
        }
    }

    private int _activeStage;
    public int ActiveStage => _activeStage;
    public DpiStageViewModel CurrentStage => Stages[_activeStage];

    internal void SetActiveStage(int index, bool raise = true, bool explicitPick = true)
    {
        if (_activeStage == index) return;
        _activeStage = index;
        foreach (var s in Stages) s.Refresh();
        OnPropertyChanged(nameof(ActiveStage));
        OnPropertyChanged(nameof(CurrentStage));
        if (raise) Raise(explicitPick);
    }

    /// <summary>Stage changed on the device itself; updates the view without writing.</summary>
    public void ApplyDeviceStage(int index)
    {
        if (index < 0 || index >= _stageCount) return;
        _base.CurrentDpiStage = index;
        SetActiveStage(index, raise: false);
    }

    public Option<byte>[] LiftOffOptions => Choices.LiftOff;
    private Option<byte> _liftOff = Choices.LiftOff[1];
    public Option<byte> LiftOff { get => _liftOff; set { if (Set(ref _liftOff, value)) Raise(); } }

    private int _debounce = 8;
    public int Debounce
    {
        get => _debounce;
        set
        {
            if (!Set(ref _debounce, Math.Clamp(value, 1, 20))) return;
            OnPropertyChanged(nameof(DebounceWarning));
            Raise();
        }
    }
    public bool DebounceWarning => _debounce < 4;

    private bool _motionSync;
    public bool MotionSync { get => _motionSync; set { if (Set(ref _motionSync, value)) Raise(); } }
    private bool _angleSnap;
    public bool AngleSnap { get => _angleSnap; set { if (Set(ref _angleSnap, value)) Raise(); } }
    private bool _ripple;
    public bool Ripple { get => _ripple; set { if (Set(ref _ripple, value)) Raise(); } }

    // ---------- Lighting ----------
    public Option<byte>[] LightModes => Choices.LightModes;
    private Option<byte> _lightMode = Choices.LightModes[2];
    public Option<byte> LightMode
    {
        get => _lightMode;
        set
        {
            if (!Set(ref _lightMode, value)) return;
            OnPropertyChanged(nameof(LightUsesColor));
            OnPropertyChanged(nameof(LightIsOn));
            Raise();
        }
    }
    public bool LightUsesColor => _lightMode.Value == 2;
    public bool LightIsOn => _lightMode.Value != 0;

    private int _brightness = 128;
    public int Brightness { get => _brightness; set { if (Set(ref _brightness, Math.Clamp(value, 0, 255))) { OnPropertyChanged(nameof(BrightnessPercent)); Raise(); } } }
    public int BrightnessPercent => (int)Math.Round(_brightness * 100 / 255.0);

    private int _speed = 3;
    public int Speed { get => _speed; set { if (Set(ref _speed, Math.Clamp(value, 1, 5))) Raise(); } }

    private Color _lightColor = Colors.Magenta;
    public Color LightColor { get => _lightColor; set { if (Set(ref _lightColor, value)) { OnPropertyChanged(nameof(LightBrush)); Raise(); } } }
    public SolidColorBrush LightBrush => Freeze(new SolidColorBrush(_lightColor));

    public Option<byte>[] DpiLightModes => Choices.DpiLightModes;
    private Option<byte> _dpiLightMode = Choices.DpiLightModes[1];
    public Option<byte> DpiLightMode { get => _dpiLightMode; set { if (Set(ref _dpiLightMode, value)) Raise(); } }

    public Option<byte>[] LightOffTimes => Choices.LightOffTimes;
    private Option<byte> _lightOff = Choices.LightOffTimes[1];
    public Option<byte> LightOffTime { get => _lightOff; set { if (Set(ref _lightOff, value)) Raise(); } }

    // ---------- Power ----------
    public Option<byte>[] SleepTimes => Choices.SleepTimes;
    private Option<byte> _sleep = Choices.SleepTimes[2];
    public Option<byte> SleepTime { get => _sleep; set { if (Set(ref _sleep, value)) Raise(); } }

    // ---------- Buttons ----------
    public ObservableCollection<ButtonSlotViewModel> Buttons { get; } = [];
    public IEnumerable<ButtonSlotViewModel> MainButtons => Buttons.Take(6);
    public IEnumerable<ButtonSlotViewModel> ExtraButtons => Buttons.Skip(6);

    internal bool ValidateButtonChange(ButtonSlotViewModel slot, ButtonAction newAction)
    {
        var hasLeft = Buttons.Any(b => b != slot && b.Action == ButtonAction.Left) || newAction == ButtonAction.Left;
        if (hasLeft) return true;
        ValidationMessage?.Invoke(this, "É preciso manter o clique esquerdo em pelo menos um botão.");
        return false;
    }

    // ---------- Load / save ----------
    public void Load(MouseSettings s)
    {
        _loading = true;
        try
        {
            _base = s.Clone();
            ReportRate = Choices.ReportRates.FirstOrDefault(o => o.Value == s.ReportRate)
                         ?? Choices.Nearest(Choices.ReportRates, s.ReportRate, r => r.ToHz());
            _stageCount = Math.Clamp(s.DpiStageCount, 1, MouseSettings.DpiSlots);
            _activeStage = Math.Clamp(s.CurrentDpiStage, 0, _stageCount - 1);
            for (var i = 0; i < MouseSettings.DpiSlots; i++)
                Stages[i].LoadFrom(s.Dpi[i], s.DpiColors[i]);
            foreach (var st in Stages) st.Refresh();
            OnPropertyChanged(nameof(StageCount));
            OnPropertyChanged(nameof(ActiveStage));
            OnPropertyChanged(nameof(CurrentStage));
            LiftOff = Choices.LiftOff.FirstOrDefault(o => o.Value == s.LiftOffDistance) ?? Choices.LiftOff[1];
            Debounce = s.DebounceMs;
            MotionSync = s.MotionSync;
            AngleSnap = s.AngleSnap;
            Ripple = s.RippleControl;
            LightMode = Choices.LightModes.FirstOrDefault(o => o.Value == s.LightMode) ?? Choices.LightModes[0];
            Brightness = s.LightBrightness;
            Speed = s.LightSpeed;
            LightColor = Color.FromRgb(s.LightColor.R, s.LightColor.G, s.LightColor.B);
            DpiLightMode = Choices.DpiLightModes.FirstOrDefault(o => o.Value == s.DpiLightMode) ?? Choices.DpiLightModes[1];
            LightOffTime = Choices.Nearest(Choices.LightOffTimes, s.LightOffTime, v => v);
            SleepTime = Choices.Nearest(Choices.SleepTimes, s.SleepTime, v => v);
            for (var i = 0; i < MouseSettings.ButtonSlots; i++)
                Buttons[i].LoadFrom(s.Buttons[i]);
        }
        finally
        {
            _loading = false;
        }
    }

    public MouseSettings ToSettings()
    {
        var s = _base.Clone();
        s.ReportRate = ReportRate.Value;
        s.DpiStageCount = _stageCount;
        s.CurrentDpiStage = _activeStage;
        for (var i = 0; i < MouseSettings.DpiSlots; i++)
        {
            s.Dpi[i] = Stages[i].Dpi;
            var c = Stages[i].Color;
            s.DpiColors[i] = new RgbColor(c.R, c.G, c.B);
        }
        s.LiftOffDistance = LiftOff.Value;
        s.DebounceMs = (byte)Debounce;
        s.MotionSync = MotionSync;
        s.AngleSnap = AngleSnap;
        s.RippleControl = Ripple;
        s.LightMode = LightMode.Value;
        s.LightBrightness = (byte)Brightness;
        s.LightSpeed = (byte)Speed;
        s.LightColor = new RgbColor(LightColor.R, LightColor.G, LightColor.B);
        s.DpiLightMode = DpiLightMode.Value;
        s.LightOffTime = LightOffTime.Value;
        s.SleepTime = SleepTime.Value;
        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
            s.Buttons[i] = Buttons[i].Action;
        return s;
    }

    internal void Raise(bool explicitStage = false)
    {
        if (!_loading) Changed?.Invoke(this, explicitStage);
    }

    internal static SolidColorBrush Freeze(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }
}

public sealed class DpiStageViewModel : ObservableObject
{
    private readonly EditorViewModel _owner;
    private int _dpi = 800;
    private Color _color = Colors.White;

    public DpiStageViewModel(EditorViewModel owner, int index)
    {
        _owner = owner;
        Index = index;
        PickColorCommand = new RelayCommand(() =>
        {
            if (ColorPicker.Pick(_color) is { } c) Color = c;
        });
    }

    public int Index { get; }
    public int Number => Index + 1;
    public bool IsEnabled => Index < _owner.StageCount;
    public bool IsActive => Index == _owner.ActiveStage;
    public ICommand PickColorCommand { get; }

    public int Dpi
    {
        get => _dpi;
        set
        {
            if (Set(ref _dpi, _owner.Codec.Snap(value))) _owner.Raise();
            else OnPropertyChanged(); // re-sync text boxes after snapping
        }
    }

    public Color Color
    {
        get => _color;
        set
        {
            if (!Set(ref _color, value)) return;
            OnPropertyChanged(nameof(Brush));
            _owner.Raise();
        }
    }

    public SolidColorBrush Brush => EditorViewModel.Freeze(new SolidColorBrush(_color));

    internal void LoadFrom(int dpi, RgbColor c)
    {
        _dpi = _owner.Codec.Snap(dpi);
        _color = Color.FromRgb(c.R, c.G, c.B);
        OnPropertyChanged(nameof(Dpi));
        OnPropertyChanged(nameof(Color));
        OnPropertyChanged(nameof(Brush));
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(IsActive));
    }
}

public sealed class ButtonSlotViewModel : ObservableObject
{
    private readonly EditorViewModel _owner;
    private Option<ButtonAction> _selected = Choices.ButtonActions[0];

    public ButtonSlotViewModel(EditorViewModel owner, int index, string name)
    {
        _owner = owner;
        Index = index;
        Name = name;
    }

    public int Index { get; }
    public string Name { get; }
    public ObservableCollection<Option<ButtonAction>> Options { get; } = new(Choices.ButtonActions);
    public ButtonAction Action => _selected.Value;
    public bool IsUnassigned => _selected.Value == ButtonAction.Unassigned;

    public Option<ButtonAction> Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return;
            if (!_owner.ValidateButtonChange(this, value.Value))
            {
                // bounce the combo back to the previous value
                System.Windows.Application.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged());
                return;
            }
            _selected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsUnassigned));
            _owner.Raise();
        }
    }

    internal void LoadFrom(ButtonAction a)
    {
        // drop a previous "custom" entry, then add one if this raw value is unknown
        for (var i = Options.Count - 1; i >= Choices.ButtonActions.Length; i--) Options.RemoveAt(i);
        var opt = Options.FirstOrDefault(o => o.Value == a);
        if (opt is null)
        {
            opt = a == ButtonAction.Unassigned
                ? new Option<ButtonAction>("Sem função", a)
                : new Option<ButtonAction>($"Personalizado ({a})", a);
            Options.Add(opt);
        }
        _selected = opt;
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(IsUnassigned));
    }
}
