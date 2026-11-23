using System.Windows;
using System.Windows.Controls;
using Fortrek.App.ViewModels;

namespace Fortrek.App.Views;

public partial class LightingView : UserControl
{
    public LightingView() => InitializeComponent();

    private void PickLightColor(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { Editor: var ed } && ColorPicker.Pick(ed.LightColor) is { } c)
            ed.LightColor = c;
    }
}
