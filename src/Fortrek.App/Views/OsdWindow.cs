using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Fortrek.App.Views;

/// <summary>
/// Small borderless, non-activating overlay: the DPI/profile indicator at the bottom center of the screen, or a
/// notification card at the bottom right (<see cref="Toast"/>). Click-through on Windows.
/// </summary>
public sealed class OsdWindow : Window
{
    private readonly TextBlock _title = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x94, 0xA8)) };
    private readonly TextBlock _value = new() { FontSize = 26, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
    private readonly Border _swatch = new() { Width = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 2, 14, 2) };
    private readonly DispatcherTimer _hide = new();
    private readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(380) };
    private readonly bool _toast;

    public OsdWindow(bool toast = false)
    {
        _toast = toast;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Fortrek Plus";
        _hide.Interval = TimeSpan.FromMilliseconds(toast ? 5000 : 1600);

        if (toast)
        {
            _value.FontSize = 13;
            _value.FontWeight = FontWeight.Normal;
            _value.TextWrapping = TextWrapping.Wrap;
            _value.MaxWidth = 300;
            _title.FontSize = 13.5;
            _title.FontWeight = FontWeight.SemiBold;
            _title.Foreground = Brushes.White;
            _title.Margin = new Thickness(0, 0, 0, 3);
        }

        var text = new StackPanel { Children = { _title, _value } };
        var row = new DockPanel { Children = { _swatch, text } };
        DockPanel.SetDock(_swatch, Dock.Left);
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x14, 0x17, 0x1E)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x30, 0x3C)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 12, 26, 12),
            MinWidth = 180,
            Child = row,
            BoxShadow = BoxShadows.Parse("0 3 18 0 #73000000"),
            Margin = new Thickness(16),
        };
        Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(350) }];
        _hide.Tick += (_, _) => { _hide.Stop(); Opacity = 0; _close.Start(); };
        _close.Tick += (_, _) => { _close.Stop(); if (Opacity == 0) Hide(); };
        Opened += (_, _) => MakeClickThrough();
    }

    public void Flash(string title, string value, Color accent)
    {
        _title.Text = title;
        _value.Text = value;
        _swatch.Background = new SolidColorBrush(accent);
        _close.Stop();
        Opacity = 1;
        if (!IsVisible) Show();
        Dispatcher.UIThread.Post(Place, DispatcherPriority.Loaded);
        _hide.Stop();
        _hide.Start();
    }

    private void Place()
    {
        var screen = Screens.Primary ?? Screens.ScreenFromWindow(this);
        if (screen is null) return;
        var area = screen.WorkingArea;
        var w = (int)(Bounds.Width * screen.Scaling);
        var h = (int)(Bounds.Height * screen.Scaling);
        Position = _toast
            ? new PixelPoint(area.Right - w - 8, area.Bottom - h - 8)
            : new PixelPoint(area.X + (area.Width - w) / 2, area.Bottom - h - (int)(40 * screen.Scaling));
    }

    private void MakeClickThrough()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not { } hwnd) return;
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
