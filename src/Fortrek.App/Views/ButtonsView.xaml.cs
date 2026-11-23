using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fortrek.App.ViewModels;
using Fortrek.Core.Model;

namespace Fortrek.App.Views;

public partial class ButtonsView : UserControl
{
    // keys held in the focused capture box, in press order
    private readonly List<KeyStroke> _held = [];

    public ButtonsView() => InitializeComponent();

    internal static int VirtualKey(KeyEventArgs e)
    {
        var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        return KeyInterop.VirtualKeyFromKey(key);
    }

    private void Capture_KeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.IsRepeat || ((FrameworkElement)sender).DataContext is not ButtonSlotViewModel slot) return;
        if (KeyNames.FromVirtualKey(VirtualKey(e), combo: true) is not { } k || _held.Contains(k)) return;
        if (_held.Count >= KeyCombo.MaxKeys) return;
        _held.Add(k);
        slot.SetCombo(_held);
    }

    private void Capture_KeyUp(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (KeyNames.FromVirtualKey(VirtualKey(e), combo: true) is { } k) _held.Remove(k);
        // a new combo starts once every key was released
        if (Keyboard.Modifiers == ModifierKeys.None && _held.All(h => h.Kind == KeyKind.Modifier)) _held.Clear();
    }

    private void Capture_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => _held.Clear();
}
