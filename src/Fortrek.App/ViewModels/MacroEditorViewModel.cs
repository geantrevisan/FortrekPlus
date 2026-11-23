using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using Fortrek.App.Infrastructure;
using Fortrek.Core.Model;

namespace Fortrek.App.ViewModels;

/// <summary>One editable step of the selected macro.</summary>
public sealed class MacroStepViewModel(MacroEditorViewModel owner, MacroEvent e) : ObservableObject
{
    public MacroEvent Event { get; private set; } = e;
    public string Arrow => Event.Press ? "↓" : "↑";
    public string Action => (Event.Press ? "Pressionar " : "Soltar ") + KeyNames.Name(new KeyStroke(Event.Kind, Event.Code));

    public int DelayMs
    {
        get => Event.DelayMs;
        set
        {
            var v = (ushort)Math.Clamp(value, 0, 60000);
            if (v == Event.DelayMs) return;
            Event = Event with { DelayMs = v };
            OnPropertyChanged();
            owner.StepsChanged();
        }
    }
}

/// <summary>Macro library page: create, rename, record and edit macros. Buttons pick them on the Buttons page.</summary>
public sealed class MacroEditorViewModel : ObservableObject
{
    private readonly Action _save;
    private readonly Action<MacroRecord> _edited;
    private readonly Stopwatch _clock = new();
    private MacroRecord? _selected;
    private bool _recording;
    private bool _recordDelays = true;
    private int _fixedDelay = 20;

    public MacroEditorViewModel(ObservableCollection<MacroRecord> library, Action save, Action<MacroRecord> edited)
    {
        Library = library;
        _save = save;
        _edited = edited;
        NewCommand = new RelayCommand(New);
        DeleteCommand = new RelayCommand(Delete, () => _selected is not null);
        ToggleRecordCommand = new RelayCommand(ToggleRecord, () => _selected is not null);
        ClearCommand = new RelayCommand(Clear, () => _selected is { Events.Count: > 0 } && !_recording);
        RemoveStepCommand = new RelayCommand(p => { if (p is MacroStepViewModel s) RemoveStep(s); });
        Selected = Library.FirstOrDefault();
    }

    public ObservableCollection<MacroRecord> Library { get; }
    public ObservableCollection<MacroStepViewModel> Steps { get; } = [];
    public ICommand NewCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ToggleRecordCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand RemoveStepCommand { get; }

    public bool HasSelection => _selected is not null;
    public bool IsEmpty => Library.Count == 0;

    public MacroRecord? Selected
    {
        get => _selected;
        set
        {
            if (_recording) StopRecording();
            if (!Set(ref _selected, value)) return;
            LoadSteps();
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(Summary));
        }
    }

    public string Name
    {
        get => _selected?.Name ?? "";
        set
        {
            if (_selected is null) return;
            var n = KeyTables.SafeName(value);
            if (n == _selected.Name) return;
            _selected.Name = n;
            OnPropertyChanged();
            RefreshLibraryItem();
            Commit();
        }
    }

    public bool IsRecording { get => _recording; private set { if (Set(ref _recording, value)) OnPropertyChanged(nameof(RecordLabel)); } }
    public string RecordLabel => _recording ? "Parar gravação" : "Gravar";
    public bool RecordDelays { get => _recordDelays; set => Set(ref _recordDelays, value); }
    public int FixedDelay { get => _fixedDelay; set => Set(ref _fixedDelay, Math.Clamp(value, 0, 60000)); }

    public string Summary => _selected is null ? "" :
        $"{_selected.Events.Count} de {MacroRecord.MaxEvents} eventos · duração ≈ {_selected.Events.Sum(e => e.DelayMs) / 1000.0:0.##} s";

    // ---------- recording (fed by the view's key handlers) ----------
    public void RecordKey(int virtualKey, bool press)
    {
        if (!_recording || _selected is null) return;
        if (KeyNames.FromVirtualKey(virtualKey) is not { } k) return;
        var events = _selected.Events;
        if (events.Count >= MacroRecord.MaxEvents) { StopRecording(); return; }
        // the delay belongs to the previous event ("wait after this step")
        if (events.Count > 0)
        {
            var delay = _recordDelays ? (ushort)Math.Clamp(_clock.ElapsedMilliseconds, 1, 60000) : (ushort)_fixedDelay;
            events[^1] = events[^1] with { DelayMs = delay };
            Steps[^1] = new MacroStepViewModel(this, events[^1]);
        }
        _clock.Restart();
        var ev = new MacroEvent(press, k.Kind, k.Code, 0);
        events.Add(ev);
        Steps.Add(new MacroStepViewModel(this, ev));
        OnPropertyChanged(nameof(Summary));
        if (events.Count >= MacroRecord.MaxEvents) StopRecording();
    }

    private void ToggleRecord()
    {
        if (_recording) StopRecording();
        else
        {
            if (_selected is null) return;
            _selected.Events.Clear();
            Steps.Clear();
            _clock.Restart();
            IsRecording = true;
        }
    }

    public void StopRecording()
    {
        if (!_recording) return;
        IsRecording = false;
        if (_selected is null) return;
        // drop presses that were never released (e.g. recording stopped mid-key) by adding the releases
        var held = new List<MacroEvent>();
        foreach (var e in _selected.Events)
        {
            if (e.Press) held.Add(e);
            else held.RemoveAll(h => h.Kind == e.Kind && h.Code == e.Code);
        }
        foreach (var h in held.AsEnumerable().Reverse())
            if (_selected.Events.Count < MacroRecord.MaxEvents) _selected.Events.Add(h with { Press = false, DelayMs = 0 });
        if (_selected.Events.Count > 0) _selected.Events[^1] = _selected.Events[^1] with { DelayMs = 0 };
        LoadSteps();
        Commit();
    }

    internal void StepsChanged()
    {
        if (_selected is null) return;
        _selected.Events.Clear();
        _selected.Events.AddRange(Steps.Select(s => s.Event));
        OnPropertyChanged(nameof(Summary));
        Commit();
    }

    private void RemoveStep(MacroStepViewModel s)
    {
        Steps.Remove(s);
        StepsChanged();
    }

    private void New()
    {
        var n = 1;
        while (Library.Any(m => m.Name == $"Macro {n}")) n++;
        var m = new MacroRecord { Name = $"Macro {n}" };
        Library.Add(m);
        Selected = m;
        OnPropertyChanged(nameof(IsEmpty));
        _save();
    }

    private void Delete()
    {
        if (_selected is null) return;
        var i = Library.IndexOf(_selected);
        Library.Remove(_selected);
        Selected = Library.Count == 0 ? null : Library[Math.Min(i, Library.Count - 1)];
        OnPropertyChanged(nameof(IsEmpty));
        _save();
    }

    private void Clear()
    {
        if (_selected is null) return;
        _selected.Events.Clear();
        LoadSteps();
        Commit();
    }

    private void LoadSteps()
    {
        Steps.Clear();
        if (_selected is null) return;
        foreach (var e in _selected.Events) Steps.Add(new MacroStepViewModel(this, e));
        OnPropertyChanged(nameof(Summary));
    }

    private void RefreshLibraryItem()
    {
        // ObservableCollection doesn't observe item properties: re-insert to refresh combo boxes
        if (_selected is null) return;
        var i = Library.IndexOf(_selected);
        if (i < 0) return;
        var keep = _selected;
        Library[i] = keep;
        _selected = keep;
        OnPropertyChanged(nameof(Selected));
    }

    private void Commit()
    {
        if (_selected is null || _recording) return;
        _save();
        _edited(_selected);
    }
}
