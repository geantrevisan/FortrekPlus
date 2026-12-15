using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Fortrek.App.Services;

/// <summary>Cross-platform replacements for MessageBox, the WinForms color dialog and the Win32 file dialogs.</summary>
public static class Dialogs
{
    /// <summary>Supplies the window that owns dialogs (the configurator window).</summary>
    public static Func<Window?> Owner { get; set; } = () => null;

    private static Window? VisibleOwner() => Owner() is { IsVisible: true } w ? w : null;

    public static async Task<bool> ConfirmAsync(string text, bool warning = false)
    {
        var result = false;
        var dlg = CreateDialog("Fortrek Plus");
        var yes = new Button { Content = "Sim", MinWidth = 90, Classes = { warning ? "danger" : "primary" }, IsDefault = true };
        var no = new Button { Content = "Não", MinWidth = 90, IsCancel = true };
        yes.Click += (_, _) => { result = true; dlg.Close(); };
        no.Click += (_, _) => dlg.Close();
        dlg.Content = Layout(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, FontSize = 13.5 }, yes, no);
        await ShowAsync(dlg);
        return result;
    }

    public static async Task<Color?> PickColorAsync(Color initial)
    {
        Color? result = null;
        var dlg = CreateDialog("Escolher cor");
        var view = new ColorView
        {
            Color = initial,
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            IsColorPaletteVisible = true,
            Width = 340,
            Height = 380,
        };
        var ok = new Button { Content = "OK", MinWidth = 90, Classes = { "primary" }, IsDefault = true };
        var cancel = new Button { Content = "Cancelar", MinWidth = 90, IsCancel = true };
        ok.Click += (_, _) => { var c = view.Color; result = Color.FromRgb(c.R, c.G, c.B); dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Content = Layout(view, ok, cancel);
        await ShowAsync(dlg);
        return result;
    }

    public static async Task<string?> OpenFileAsync(string title, string filterName, params string[] patterns)
    {
        var storage = StorageOwner()?.StorageProvider;
        if (storage is null) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = patterns.Length == 0 ? null : [new FilePickerFileType(filterName) { Patterns = patterns }],
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern)
    {
        var storage = StorageOwner()?.StorageProvider;
        if (storage is null) return null;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = Path.GetExtension(pattern).TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(filterName) { Patterns = [pattern] }],
        });
        return file?.TryGetLocalPath();
    }

    private static TopLevel? StorageOwner() => Owner();

    private static Window CreateDialog(string title) => new()
    {
        Title = title,
        SizeToContent = SizeToContent.WidthAndHeight,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        ShowInTaskbar = false,
        Background = Application.Current?.FindResource("Card") as IBrush,
        Icon = Owner()?.Icon,
    };

    private static Control Layout(Control body, Button primary, Button secondary)
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
            Children = { primary, secondary },
        };
        return new StackPanel { Margin = new Thickness(22, 20), Children = { body, buttons } };
    }

    private static async Task ShowAsync(Window dlg)
    {
        if (VisibleOwner() is { } owner)
        {
            await dlg.ShowDialog(owner);
            return;
        }
        var done = new TaskCompletionSource();
        dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dlg.Closed += (_, _) => done.TrySetResult();
        dlg.Show();
        await done.Task;
    }
}
