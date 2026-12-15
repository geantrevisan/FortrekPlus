using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Fortrek.App.Infrastructure;
using Fortrek.App.ViewModels;
using Fortrek.Core.Model;

namespace Fortrek.App.Views;

public partial class ButtonsView : UserControl
{
    // keys held in the focused capture box, in press order
    private readonly List<KeyStroke> _held = [];

    public ButtonsView()
    {
        InitializeComponent();
        // tunnel handlers on the view catch keys before the read-only capture boxes (and before Tab moves focus)
        AddHandler(KeyDownEvent, Capture_KeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, Capture_KeyUp, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, (_, e) => { if (e.Source is TextBox { Classes: var c } && c.Contains("capture")) _held.Clear(); },
            RoutingStrategies.Bubble);
    }

    private static ButtonSlotViewModel? Slot(RoutedEventArgs e) =>
        e.Source is TextBox { Classes: var c, DataContext: ButtonSlotViewModel slot } && c.Contains("capture") ? slot : null;

    private void Capture_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Slot(e) is not { } slot) return;
        e.Handled = true;
        if (KeyNames.FromVirtualKey(KeyMapping.ToVirtualKey(e), combo: true) is not { } k || _held.Contains(k)) return;
        if (_held.Count >= KeyCombo.MaxKeys) return;
        _held.Add(k);
        slot.SetCombo(_held);
    }

    private void Capture_KeyUp(object? sender, KeyEventArgs e)
    {
        if (Slot(e) is null) return;
        e.Handled = true;
        if (KeyNames.FromVirtualKey(KeyMapping.ToVirtualKey(e), combo: true) is { } k) _held.Remove(k);
        // a new combo starts once every key was released
        if (e.KeyModifiers == KeyModifiers.None && _held.All(h => h.Kind == KeyKind.Modifier)) _held.Clear();
    }
}
