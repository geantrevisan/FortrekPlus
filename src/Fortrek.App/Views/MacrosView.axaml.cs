using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Fortrek.App.Infrastructure;
using Fortrek.App.ViewModels;

namespace Fortrek.App.Views;

public partial class MacrosView : UserControl
{
    private readonly HashSet<int> _down = [];

    public MacrosView()
    {
        InitializeComponent();
        RecordPad.AddHandler(KeyDownEvent, Pad_KeyDown, RoutingStrategies.Tunnel);
        RecordPad.AddHandler(KeyUpEvent, Pad_KeyUp, RoutingStrategies.Tunnel);
        RecordPad.PointerPressed += (_, _) => RecordPad.Focus();
        RecordPad.LostFocus += (_, _) => _down.Clear();
    }

    private MacroEditorViewModel? Vm => (DataContext as MainViewModel)?.Macros;

    // after the command toggled recording on, move keyboard focus to the pad so keys don't hit buttons
    private void Record_Click(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => { if (Vm?.IsRecording == true) RecordPad.Focus(); });

    private void Pad_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { IsRecording: true } vm) return;
        e.Handled = true;
        var vk = KeyMapping.ToVirtualKey(e);
        if (_down.Add(vk)) vm.RecordKey(vk, press: true); // auto-repeat sends KeyDown again without KeyUp
    }

    private void Pad_KeyUp(object? sender, KeyEventArgs e)
    {
        if (Vm is not { IsRecording: true } vm) return;
        e.Handled = true;
        var vk = KeyMapping.ToVirtualKey(e);
        _down.Remove(vk);
        vm.RecordKey(vk, press: false);
    }
}
