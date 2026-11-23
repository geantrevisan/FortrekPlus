using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Fortrek.App.Infrastructure;
using WinForms = System.Windows.Forms;

namespace Fortrek.App.Services;

/// <summary>Notification-area icon that renders the battery level and offers quick profile switching.</summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _icon = new();
    private readonly WinForms.ToolStripMenuItem _profilesMenu = new("Perfil");
    private readonly WinForms.ToolStripMenuItem _statusItem = new("Desconectado") { Enabled = false };
    private Icon? _current;
    private string _lastKey = "";

    public event EventHandler? OpenRequested;
    public event EventHandler? ExitRequested;
    public event EventHandler<string>? ProfileRequested;

    public TrayService()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_profilesMenu);
        menu.Items.Add("Abrir Fortrek Plus", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));
        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) OpenRequested?.Invoke(this, EventArgs.Empty);
        };
        Update(null, false, "Fortrek Plus");
        _icon.Visible = true;
    }

    public void SetProfiles(IEnumerable<string> names, string active)
    {
        _profilesMenu.DropDownItems.Clear();
        foreach (var n in names)
        {
            var item = new WinForms.ToolStripMenuItem(n) { Checked = n == active };
            item.Click += (_, _) => ProfileRequested?.Invoke(this, n);
            _profilesMenu.DropDownItems.Add(item);
        }
    }

    /// <param name="battery">Battery percent, or null when the mouse is not connected.</param>
    public void Update(int? battery, bool low, string status, bool charging = false)
    {
        _statusItem.Text = status;
        var tip = $"Fortrek Plus — {status}";
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;

        var key = $"{battery}|{low}|{charging}";
        if (key == _lastKey) return;
        _lastKey = key;
        var old = _current;
        _current = Render(battery, low, charging);
        _icon.Icon = _current;
        if (old is not null)
        {
            NativeMethods.DestroyIcon(old.Handle);
            old.Dispose();
        }
    }

    public void Notify(string title, string text, bool warning = false) =>
        _icon.ShowBalloonTip(5000, title, text, warning ? WinForms.ToolTipIcon.Warning : WinForms.ToolTipIcon.Info);

    private static Icon Render(int? battery, bool low, bool charging)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            var accent = battery is null ? Color.FromArgb(120, 120, 130)
                : charging ? Color.FromArgb(255, 183, 77)
                : low ? Color.FromArgb(255, 82, 82) : Color.FromArgb(0, 200, 150);
            using var bg = new SolidBrush(Color.FromArgb(235, 24, 26, 32));
            using var path = RoundRect(new RectangleF(0.5f, 0.5f, 31, 31), 7);
            g.FillPath(bg, path);
            if (battery is { } pct)
            {
                // fill bar at the bottom
                using var bar = new SolidBrush(accent);
                var w = Math.Max(2f, 26f * pct / 100f);
                g.FillRectangle(bar, 3, 26, w, 3);
                if (charging)
                {
                    // lightning bolt in the top-right corner
                    using var bolt = new SolidBrush(accent);
                    g.FillPolygon(bolt, new PointF[] { new(26, 1), new(20, 10), new(24, 10), new(21, 17), new(29, 7), new(25, 7), new(28, 1) });
                }
                var text = pct >= 100 ? "99" : pct.ToString();
                using var font = new Font("Segoe UI", text.Length > 1 ? 15f : 17f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
                using var fg = new SolidBrush(Color.White);
                var size = g.MeasureString(text, font);
                g.DrawString(text, font, fg, (32 - size.Width) / 2f + 0.5f, (27 - size.Height) / 2f);
            }
            else
            {
                // simple mouse glyph
                using var pen = new Pen(accent, 2.4f);
                using var body = RoundRect(new RectangleF(9, 5, 14, 22), 7);
                g.DrawPath(pen, body);
                g.DrawLine(pen, 16, 6, 16, 12);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        var d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
        if (_current is not null)
        {
            NativeMethods.DestroyIcon(_current.Handle);
            _current.Dispose();
            _current = null;
        }
    }
}
