using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Fortrek.App.Views;

/// <summary>Small click-through, non-activating overlay shown at the bottom of the screen (DPI / profile changes).</summary>
public sealed class OsdWindow : Window
{
    private readonly TextBlock _title = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x94, 0xA8)) };
    private readonly TextBlock _value = new() { FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    private readonly Border _swatch = new() { Width = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 2, 14, 2) };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(1600) };

    public OsdWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var text = new StackPanel();
        text.Children.Add(_title);
        text.Children.Add(_value);
        var row = new DockPanel();
        row.Children.Add(_swatch);
        row.Children.Add(text);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x14, 0x17, 0x1E)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x3C)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 12, 26, 12),
            MinWidth = 180,
            Child = row,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, Opacity = 0.45, ShadowDepth = 3 },
            Margin = new Thickness(16),
        };
        _hide.Tick += (_, _) => { _hide.Stop(); FadeOut(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    public void Flash(string title, string value, Color accent)
    {
        _title.Text = title;
        _value.Text = value;
        _swatch.Background = new SolidColorBrush(accent);
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (!IsVisible) Show();
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 40;
        _hide.Stop();
        _hide.Start();
    }

    private void FadeOut()
    {
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(350));
        anim.Completed += (_, _) => { if (Opacity == 0) Hide(); };
        BeginAnimation(OpacityProperty, anim);
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
