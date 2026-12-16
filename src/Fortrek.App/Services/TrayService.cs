using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Fortrek.App.Services;

/// <summary>
/// Tray / menu-bar icon (Windows notification area, macOS menu bar, Linux StatusNotifier) that renders the battery
/// level and offers quick profile, DPI and report-rate switching.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly TrayIcon _icon = new();
    private readonly NativeMenuItem _status = new("Desconectado") { IsEnabled = false };
    private readonly NativeMenuItem _profiles = new("Perfil") { Menu = new NativeMenu() };
    private readonly NativeMenuItem _dpi = new("DPI") { Menu = new NativeMenu() };
    private readonly NativeMenuItem _rate = new("Taxa de atualização") { Menu = new NativeMenu() };
    private readonly NativeMenuItem _update = new("Atualizar") { IsVisible = false };
    private string _lastKey = "";

    /// <summary>Filled when the menu opens: (label, checked, action).</summary>
    public Func<IEnumerable<(string Label, bool Checked, Action Click)>>? DpiItems { get; set; }
    public Func<IEnumerable<(string Label, bool Checked, Action Click)>>? RateItems { get; set; }

    public event EventHandler? OpenRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<string>? ProfileRequested;
    public event EventHandler? UpdateRequested;

    /// <summary>Shows "Atualizar para x.y.z…" in the menu, or hides it (null).</summary>
    public void SetUpdate(string? version)
    {
        _update.Header = version is null ? "Atualizar" : $"Atualizar para {version}…";
        _update.IsVisible = version is not null;
    }

    public TrayService()
    {
        var open = new NativeMenuItem("Abrir Fortrek Plus");
        open.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        var exit = new NativeMenuItem("Sair");
        exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _update.Click += (_, _) => UpdateRequested?.Invoke(this, EventArgs.Empty);

        var menu = new NativeMenu();
        menu.Items.Add(_status);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(_profiles);
        menu.Items.Add(_dpi);
        menu.Items.Add(_rate);
        menu.Items.Add(open);
        menu.Items.Add(_update);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exit);
        menu.Opening += (_, _) => RefreshQuickMenus();
        menu.NeedsUpdate += (_, _) => RefreshQuickMenus();
        _icon.Menu = menu;
        // macOS opens the menu on click; elsewhere a left click opens the window
        if (!OperatingSystem.IsMacOS()) _icon.Clicked += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        Update(null, false, "Fortrek Plus");
        _icon.IsVisible = true;
        // Avalonia only creates the real notification-area icon for icons registered on the application
        if (Application.Current is { } app)
        {
            var icons = TrayIcon.GetIcons(app);
            if (icons is null) TrayIcon.SetIcons(app, new TrayIcons { _icon });
            else icons.Add(_icon);
        }
        // the menus are also refreshed eagerly: some Linux trays never send Opening
        RefreshQuickMenus();
    }

    /// <summary>
    /// True when the platform gave us an icon in the notification area / menu bar. Without one the window must
    /// not hide, or the app would keep running with no way back to it.
    /// </summary>
    public bool IsAvailable
    {
        get
        {
            try
            {
                return typeof(TrayIcon).GetProperty("Impl", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.GetValue(_icon) is not null;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    public void RefreshQuickMenus()
    {
        Fill(_dpi, DpiItems);
        Fill(_rate, RateItems);
    }

    private static void Fill(NativeMenuItem parent, Func<IEnumerable<(string Label, bool Checked, Action Click)>>? source)
    {
        var items = source?.Invoke().ToList() ?? [];
        parent.Menu!.Items.Clear();
        parent.IsEnabled = items.Count > 0;
        foreach (var (label, check, click) in items)
        {
            var item = new NativeMenuItem(label) { ToggleType = MenuItemToggleType.Radio, IsChecked = check };
            item.Click += (_, _) => click();
            parent.Menu.Items.Add(item);
        }
    }

    public void SetProfiles(IEnumerable<string> names, string active)
    {
        _profiles.Menu!.Items.Clear();
        foreach (var n in names)
        {
            var item = new NativeMenuItem(n) { ToggleType = MenuItemToggleType.Radio, IsChecked = n == active };
            item.Click += (_, _) => ProfileRequested?.Invoke(this, n);
            _profiles.Menu.Items.Add(item);
        }
        RefreshQuickMenus();
    }

    /// <param name="battery">Battery percent, or null when the mouse is not connected.</param>
    public void Update(int? battery, bool low, string status, bool charging = false)
    {
        _status.Header = status;
        var tip = $"Fortrek Plus — {status}";
        _icon.ToolTipText = tip.Length > 127 ? tip[..127] : tip;

        var key = $"{battery}|{low}|{charging}";
        if (key == _lastKey) return;
        _lastKey = key;
        _icon.Icon = Render(battery, low, charging);
    }

    private static WindowIcon Render(int? battery, bool low, bool charging)
    {
        const int size = 64; // drawn at 2x for HiDPI trays
        using var bmp = new RenderTargetBitmap(new PixelSize(size, size));
        using (var g = bmp.CreateDrawingContext())
        {
            using (g.PushTransform(Matrix.CreateScale(size / 32.0, size / 32.0)))
            {
                var accent = new SolidColorBrush(battery is null ? Color.FromRgb(120, 120, 130)
                    : charging ? Color.FromRgb(255, 183, 77)
                    : low ? Color.FromRgb(255, 82, 82) : Color.FromRgb(0, 200, 150));
                g.DrawRectangle(new SolidColorBrush(Color.FromArgb(235, 24, 26, 32)), null, new RoundedRect(new Rect(0.5, 0.5, 31, 31), 7));
                if (battery is { } pct)
                {
                    // fill bar at the bottom
                    g.DrawRectangle(accent, null, new Rect(3, 26, Math.Max(2, 26.0 * pct / 100), 3));
                    if (charging)
                    {
                        // lightning bolt in the top-right corner
                        var bolt = new PolylineGeometry([new(26, 1), new(20, 10), new(24, 10), new(21, 17), new(29, 7), new(25, 7), new(28, 1)], true);
                        g.DrawGeometry(accent, null, bolt);
                    }
                    var text = pct >= 100 ? "99" : pct.ToString(CultureInfo.InvariantCulture);
                    var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold), text.Length > 1 ? 15 : 17, Brushes.White);
                    g.DrawText(ft, new Point((32 - ft.Width) / 2 + 0.5, (27 - ft.Height) / 2));
                }
                else
                {
                    // simple mouse glyph
                    var pen = new Pen(accent, 2.4);
                    g.DrawRectangle(null, pen, new RoundedRect(new Rect(9, 5, 14, 22), 7));
                    g.DrawLine(pen, new Point(16, 6), new Point(16, 12));
                }
            }
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, PngBitmapEncoderOptions.Default);
        ms.Position = 0;
        return new WindowIcon(ms);
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.IsVisible = false;
        if (Application.Current is { } app) TrayIcon.GetIcons(app)?.Remove(_icon);
        _icon.Dispose();
    }
}
