using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Fortrek.App.ViewModels;

namespace Fortrek.App.Views;

public partial class MacrosView : UserControl
{
    public MacrosView() => InitializeComponent();

    private MacroEditorViewModel? Vm => (DataContext as MainViewModel)?.Macros;

    // after the command toggled recording on, move keyboard focus to the pad so keys don't hit buttons
    private void Record_Click(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (Vm?.IsRecording == true) RecordPad.Focus(); });

    private void Pad_MouseDown(object sender, MouseButtonEventArgs e) => RecordPad.Focus();

    private void Pad_KeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { IsRecording: true } vm) return;
        e.Handled = true;
        if (!e.IsRepeat) vm.RecordKey(ButtonsView.VirtualKey(e), press: true);
    }

    private void Pad_KeyUp(object sender, KeyEventArgs e)
    {
        if (Vm is not { IsRecording: true } vm) return;
        e.Handled = true;
        vm.RecordKey(ButtonsView.VirtualKey(e), press: false);
    }
}
