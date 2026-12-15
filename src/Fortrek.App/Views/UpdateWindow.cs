using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fortrek.App.Services;

namespace Fortrek.App.Views;

/// <summary>"Nova versão disponível": release notes, download progress and install.</summary>
public sealed class UpdateWindow : Window
{
    private readonly UpdateInfo _info;
    private readonly Func<Task> _exitForInstall;
    private readonly TextBlock _status;
    private readonly ProgressBar _progress;
    private readonly Button _install;
    private readonly Button _skip;
    private CancellationTokenSource? _cts;

    /// <summary>The user chose "Pular esta versão".</summary>
    public bool Skipped { get; private set; }

    /// <param name="exitForInstall">Saves and closes Fortrek Plus once the new version is in place.</param>
    public UpdateWindow(UpdateInfo info, Func<Task> exitForInstall)
    {
        _info = info;
        _exitForInstall = exitForInstall;

        Title = "Atualização do Fortrek Plus";
        Width = 540;
        Height = 440;
        MinWidth = 420;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Application.Current?.FindResource("Bg") as IBrush;
        Foreground = Application.Current?.FindResource("Text") as IBrush;
        Icon = Dialogs.Owner()?.Icon;

        var title = new TextBlock { Text = $"Fortrek Plus {info.VersionText} está disponível", Classes = { "h2" }, FontSize = 18 };
        var subtitle = new TextBlock
        {
            Text = $"Você está usando a versão {UpdateService.Format(UpdateService.CurrentVersion)}." +
                   (info.AssetUrl is null ? " Esta cópia não pode se atualizar sozinha: baixe a nova versão pela página da release." : ""),
            Classes = { "caption" },
            Margin = new Thickness(0, 4, 0, 12),
            TextWrapping = TextWrapping.Wrap,
        };

        var notes = new Border
        {
            Classes = { "card" },
            Margin = new Thickness(0),
            Padding = new Thickness(16, 12),
            Child = new ScrollViewer
            {
                Content = new SelectableTextBlock
                {
                    Text = string.IsNullOrWhiteSpace(info.Notes) ? "(sem notas para esta versão)" : PlainNotes(info.Notes),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                },
            },
        };

        _progress = new ProgressBar { Height = 6, MinHeight = 6, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 12, 0, 0), IsVisible = false };
        _status = new TextBlock { Classes = { "caption" }, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };

        _install = new Button
        {
            Content = info.AssetUrl is not null ? "Atualizar agora" : "Abrir página da versão",
            Classes = { "primary" },
            IsDefault = true,
        };
        _skip = new Button { Content = "Pular esta versão" };
        var later = new Button { Content = "Depois", IsCancel = true };

        _install.Click += async (_, _) => await InstallAsync();
        _skip.Click += (_, _) => { Skipped = true; Close(); };
        later.Click += (_, _) => Close();
        Closing += (_, _) => _cts?.Cancel(); // closing cancels a running download

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
            Children = { _skip, later, _install },
        };

        var root = new DockPanel { Margin = new Thickness(22, 20) };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(subtitle, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(_status, Dock.Bottom);
        DockPanel.SetDock(_progress, Dock.Bottom);
        root.Children.Add(title);
        root.Children.Add(subtitle);
        root.Children.Add(buttons);
        root.Children.Add(_status);
        root.Children.Add(_progress);
        root.Children.Add(notes);
        Content = root;
    }

    /// <summary>Release notes are Markdown; shown as plain text without the heading and emphasis marks.</summary>
    private static string PlainNotes(string markdown) =>
        string.Join('\n', markdown.Replace("\r", "").Split('\n')
            .Select(l => l.TrimStart('#', ' ').Replace("**", "").Replace("`", ""))
            .Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "•  " + l[2..] : l)).Trim();

    private async Task InstallAsync()
    {
        if (_info.AssetUrl is null)
        {
            OpenUrl(_info.PageUrl);
            Close();
            return;
        }

        _install.IsEnabled = false;
        _skip.IsEnabled = false;
        _progress.IsVisible = true;
        _progress.IsIndeterminate = _info.AssetSize <= 0;
        _status.Text = "Baixando…";
        _cts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<double>(p =>
            {
                _progress.IsIndeterminate = false;
                _progress.Value = p;
                _status.Text = _info.AssetSize > 0
                    ? $"Baixando… {p * _info.AssetSize / 1048576.0:0.0} de {_info.AssetSize / 1048576.0:0.0} MB"
                    : $"Baixando… {p:P0}";
            });
            var file = await UpdateService.DownloadAsync(_info, progress, _cts.Token);
            _status.Text = _info.IsInstaller
                ? "Abrindo o instalador… o Fortrek Plus será reaberto ao final."
                : "Aplicando… o Fortrek Plus será reaberto em instantes.";
            await Task.Run(() => UpdateService.Install(_info, file));
            _cts = null;
            Close();
            await _exitForInstall();
        }
        catch (OperationCanceledException)
        {
            // window closed during the download
        }
        catch (Exception ex)
        {
            _status.Text = "Não foi possível atualizar: " + ex.Message;
            _progress.IsVisible = false;
            _install.IsEnabled = true;
            _skip.IsEnabled = true;
        }
    }

    public static void OpenUrl(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open") { ArgumentList = { url } });
        }
        catch (Exception)
        {
            // no browser available
        }
    }
}
