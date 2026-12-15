using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Fortrek.App.Services;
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
        PickLightColorCommand = new RelayCommand(async () =>
        {
            if (await Dialogs.PickColorAsync(LightColor) is { } c) LightColor = c;
        });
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
    public ICommand PickLightColorCommand { get; }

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

    // ---------- Lighting (main light: 0xA0 block + 0xA7) ----------
    public Option<byte>[] LightModes => Choices.LightModes;
    private Option<byte> _lightMode = Choices.LightModes[1];
    private byte _storedLightMode = 1;
    /// <summary>Option 0 ("Desligado") turns the light off and keeps the stored effect.</summary>
    public Option<byte> LightMode
    {
        get => _lightMode;
        set
        {
            if (value is null || !Set(ref _lightMode, value)) return;
            if (value.Value != 0) _storedLightMode = value.Value;
            OnPropertyChanged(nameof(LightUsesColor));
            OnPropertyChanged(nameof(LightIsOn));
            Raise();
        }
    }
    public bool LightUsesColor => _lightMode.Value == 2;
    public bool LightIsOn => _lightMode.Value != 0;

    private int _brightness = 10;
    /// <summary>1..10 (stored 0..9).</summary>
    public int Brightness { get => _brightness; set { if (Set(ref _brightness, Math.Clamp(value, 1, 10))) { OnPropertyChanged(nameof(BrightnessPercent)); Raise(); } } }
    public int BrightnessPercent => _brightness * 10;

    private int _speed = 8;
    /// <summary>1..10 (stored 0..9).</summary>
    public int Speed { get => _speed; set { if (Set(ref _speed, Math.Clamp(value, 1, 10))) Raise(); } }

    private Color _lightColor = Colors.Magenta;
    public Color LightColor { get => _lightColor; set { if (Set(ref _lightColor, value)) { OnPropertyChanged(nameof(LightBrush)); Raise(); } } }
    public IBrush LightBrush => Freeze(new SolidColorBrush(_lightColor));

    private bool _lightOffWhileMoving;
    public bool LightOffWhileMoving { get => _lightOffWhileMoving; set { if (Set(ref _lightOffWhileMoving, value)) Raise(); } }

    // ---------- DPI indicator (0x4C..0x53) ----------
    public Option<byte>[] DpiLightModes => Choices.DpiLightModes;
    private Option<byte> _dpiLightMode = Choices.DpiLightModes[0];
    private byte _storedDpiMode = 2;
    public Option<byte> DpiLightMode
    {
        get => _dpiLightMode;
        set
        {
            if (value is null || !Set(ref _dpiLightMode, value)) return;
            if (value.Value != 0) _storedDpiMode = value.Value;
            OnPropertyChanged(nameof(DpiLightIsOn));
            Raise();
        }
    }
    public bool DpiLightIsOn => _dpiLightMode.Value != 0;

    private int _dpiBrightness = 5;
    /// <summary>Vendor slider step 1..10.</summary>
    public int DpiBrightness { get => _dpiBrightness; set { if (Set(ref _dpiBrightness, Math.Clamp(value, 1, 10))) Raise(); } }

    private int _dpiSpeed = 3;
    public int DpiSpeed { get => _dpiSpeed; set { if (Set(ref _dpiSpeed, Math.Clamp(value, 1, 5))) Raise(); } }

    // ---------- Power ----------
    public Option<byte>[] SleepTimes => Choices.SleepTimes;
    private Option<byte> _sleep = Choices.SleepTimes[2];
    public Option<byte> SleepTime { get => _sleep; set { if (Set(ref _sleep, value)) Raise(); } }

    private bool _highPerformance;
    public bool HighPerformance { get => _highPerformance; set { if (Set(ref _highPerformance, value)) Raise(); } }
    public Option<byte>[] HighPerformanceTimes => Choices.HighPerformanceTimes;
    private Option<byte> _hpTime = Choices.HighPerformanceTimes[1];
    public Option<byte> HighPerformanceTime { get => _hpTime; set { if (Set(ref _hpTime, value)) Raise(); } }

    // ---------- Macros ----------
    /// <summary>Shared macro library (owned by the main view model).</summary>
    public ObservableCollection<MacroRecord> MacroLibrary { get; set; } = [];
    /// <summary>Raised when a macro read from the mouse is not in the library yet.</summary>
    public event EventHandler<MacroRecord>? MacroDiscovered;
    /// <summary>A library macro was edited: rewrite it on the mouse if a button uses it.</summary>
    public void NotifyMacroEdited(MacroRecord m)
    {
        if (Buttons.Any(b => b.IsMacro && ReferenceEquals(b.Macro, m))) Raise();
    }

    internal MacroRecord ResolveLibraryMacro(MacroRecord m)
    {
        var found = MacroLibrary.FirstOrDefault(x => x.Equals(m));
        if (found is not null) return found;
        MacroDiscovered?.Invoke(this, m);
        return MacroLibrary.FirstOrDefault(x => x.Equals(m)) ?? m;
    }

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
            _storedLightMode = s.LightMode is >= 1 and <= 6 ? s.LightMode : (byte)1;
            LightMode = s.LightOn ? Choices.LightModes.First(o => o.Value == _storedLightMode) : Choices.LightModes[0];
            Brightness = s.LightBrightness + 1;
            Speed = s.LightSpeed + 1;
            LightColor = Color.FromRgb(s.LightColor.R, s.LightColor.G, s.LightColor.B);
            LightOffWhileMoving = s.LightOffWhileMoving;
            _storedDpiMode = s.DpiLightMode is 1 or 2 ? s.DpiLightMode : (byte)2;
            DpiLightMode = s.DpiLightOn ? Choices.DpiLightModes.First(o => o.Value == _storedDpiMode) : Choices.DpiLightModes[0];
            DpiBrightness = NearestStep(s.DpiLightBrightness) + 1;
            DpiSpeed = s.DpiLightSpeed;
            SleepTime = Choices.Nearest(Choices.SleepTimes, s.SleepTime, v => v);
            HighPerformance = s.HighPerformance;
            HighPerformanceTime = Choices.Nearest(Choices.HighPerformanceTimes, s.HighPerformanceTime, v => v);
            for (var i = 0; i < MouseSettings.ButtonSlots; i++)
            {
                var b = s.Buttons[i];
                Buttons[i].LoadFrom(b, s.Combos[i], b.IsMacro && b.P1 < MouseSettings.ButtonSlots ? s.Macros[b.P1] : null);
            }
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
        s.LightOn = LightIsOn;
        s.LightMode = _storedLightMode;
        s.LightBrightness = (byte)(Brightness - 1);
        s.LightSpeed = (byte)(Speed - 1);
        s.LightColor = new RgbColor(LightColor.R, LightColor.G, LightColor.B);
        s.LightOffWhileMoving = LightOffWhileMoving;
        s.DpiLightOn = DpiLightIsOn;
        s.DpiLightMode = _storedDpiMode;
        s.DpiLightBrightness = MouseSettings.DpiBrightnessSteps[DpiBrightness - 1];
        s.DpiLightSpeed = (byte)DpiSpeed;
        s.SleepTime = SleepTime.Value;
        s.HighPerformance = HighPerformance;
        s.HighPerformanceTime = HighPerformanceTime.Value;
        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
        {
            var slot = Buttons[i];
            s.Buttons[i] = slot.Action;
            if (slot.Action.IsCombo) s.Combos[i] = slot.Combo;
            if (slot.Action.IsMacro && slot.Macro is { } m) s.Macros[i] = m.Clone();
        }
        return s;
    }

    private static int NearestStep(byte raw)
    {
        var steps = MouseSettings.DpiBrightnessSteps;
        var best = 0;
        for (var i = 1; i < steps.Length; i++)
            if (Math.Abs(steps[i] - raw) < Math.Abs(steps[best] - raw)) best = i;
        return best;
    }

    internal void Raise(bool explicitStage = false)
    {
        if (!_loading) Changed?.Invoke(this, explicitStage);
    }

    internal static IBrush Freeze(SolidColorBrush b) => b.ToImmutable();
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
        PickColorCommand = new RelayCommand(async () =>
        {
            if (await Dialogs.PickColorAsync(_color) is { } c) Color = c;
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

    public IBrush Brush => EditorViewModel.Freeze(new SolidColorBrush(_color));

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
    private ButtonChoice _selected = Choices.ButtonActions[0];
    private KeyCombo? _combo;
    private MacroRecord? _macro;
    private int _repeat = 1;

    public ButtonSlotViewModel(EditorViewModel owner, int index, string name)
    {
        _owner = owner;
        Index = index;
        Name = name;
    }

    public int Index { get; }
    public string Name { get; }
    public ObservableCollection<ButtonChoice> Options { get; } = new(Choices.ButtonActions);
    public ObservableCollection<MacroRecord> MacroLibrary => _owner.MacroLibrary;

    public bool IsShortcut => _selected.Kind == ButtonChoiceKind.Shortcut;
    public bool IsMacro => _selected.Kind == ButtonChoiceKind.Macro;

    /// <summary>Raw slot value written to the mouse (disabled until a shortcut/macro is actually chosen).</summary>
    public ButtonAction Action => _selected.Kind switch
    {
        ButtonChoiceKind.Media or ButtonChoiceKind.Shortcut => Combo is { Keys.Count: > 0 } ? ButtonAction.Combo : ButtonAction.Disabled,
        ButtonChoiceKind.Macro => _macro is { Events.Count: > 0 } ? ButtonAction.Macro(Index, (byte)_repeat) : ButtonAction.Disabled,
        _ => _selected.Action,
    };

    public KeyCombo? Combo => _selected.Kind == ButtonChoiceKind.Media ? _selected.Preset : _combo;
    public string ComboText => _combo is { Keys.Count: > 0 } c ? c.ToString() : "Clique aqui e pressione as teclas";

    public MacroRecord? Macro
    {
        get => _macro;
        set { if (Set(ref _macro, value)) _owner.Raise(); }
    }

    public int Repeat
    {
        get => _repeat;
        set { if (Set(ref _repeat, Math.Clamp(value, 1, 250))) _owner.Raise(); }
    }

    public ButtonChoice Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return;
            var newAction = value.Kind == ButtonChoiceKind.Simple ? value.Action : ButtonAction.Combo;
            if (!_owner.ValidateButtonChange(this, newAction))
            {
                // bounce the combo back to the previous value
                Dispatcher.UIThread.Post(() => OnPropertyChanged());
                return;
            }
            _selected = value;
            if (value.Kind == ButtonChoiceKind.Macro && _macro is null) _macro = MacroLibrary.FirstOrDefault();
            RaiseAll();
            _owner.Raise();
        }
    }

    /// <summary>Called by the key-capture box with the keys held down (max 3).</summary>
    public void SetCombo(IReadOnlyList<KeyStroke> keys)
    {
        if (keys.Count == 0) return;
        var c = new KeyCombo(keys);
        if (c.Equals(_combo)) return;
        _combo = c;
        OnPropertyChanged(nameof(ComboText));
        _owner.Raise();
    }

    internal void LoadFrom(ButtonAction a, KeyCombo? combo, MacroRecord? macro)
    {
        for (var i = Options.Count - 1; i >= Choices.ButtonActions.Length; i--) Options.RemoveAt(i);
        ButtonChoice? opt;
        _combo = null;
        _macro = null;
        _repeat = 1;
        if (a.IsCombo && combo is not null)
        {
            opt = Options.FirstOrDefault(o => o.Kind == ButtonChoiceKind.Media && combo.Equals(o.Preset));
            if (opt is null)
            {
                opt = Options.First(o => o.Kind == ButtonChoiceKind.Shortcut);
                _combo = combo;
            }
        }
        else if (a.IsMacro && macro is not null && a.P2 is >= 1 and <= 250)
        {
            opt = Options.First(o => o.Kind == ButtonChoiceKind.Macro);
            _macro = _owner.ResolveLibraryMacro(macro);
            _repeat = a.P2;
        }
        else
        {
            opt = Options.FirstOrDefault(o => o.Kind == ButtonChoiceKind.Simple && o.Action == a);
            if (opt is null)
            {
                // unknown value (or a macro repeat mode we don't edit yet): kept untouched
                opt = new ButtonChoice($"Personalizado ({a})", a);
                Options.Add(opt);
            }
        }
        _selected = opt;
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(IsShortcut));
        OnPropertyChanged(nameof(IsMacro));
        OnPropertyChanged(nameof(ComboText));
        OnPropertyChanged(nameof(Macro));
        OnPropertyChanged(nameof(Repeat));
    }
}
