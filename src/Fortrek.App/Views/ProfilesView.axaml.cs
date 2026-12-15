using Avalonia.Controls;
using Avalonia.Interactivity;
using Fortrek.App.ViewModels;

namespace Fortrek.App.Views;

public partial class ProfilesView : UserControl
{
    public ProfilesView() => InitializeComponent();

    private void NameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.Save();
    }
}
