using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.Care;

/// <summary>Espace occupé par dossier et plus gros fichiers. Lecture seule : rien ne peut être supprimé d'ici.</summary>
public sealed class DiskView : DockPanel
{
    private const int MaxFolders = 50;

    private readonly ComboBox _drives = new() { MinWidth = 220 };
    private readonly Button _start = new() { Content = Strings.DiskScan };
    private readonly Button _stop = new() { Content = Strings.DiskStop, IsVisible = false };
    private readonly TextBlock _status = AxoTheme.Text(Strings.DiskIntro, 13, secondary: true);
    private readonly StackPanel _content = new() { Spacing = 12 };
    private CancellationTokenSource? _cancel;

    public DiskView()
    {
        Margin = new Thickness(12);
        var drives = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).ToList();
        _drives.ItemsSource = drives.Select(d => CareText.Format(Strings.DiskDrive, d.Name, CareText.Size(d.TotalFreeSpace), CareText.Size(d.TotalSize))).ToArray();
        _drives.SelectedIndex = 0;
        AutomationProperties.SetName(_drives, Strings.DiskChoose);
        _start.Classes.Add("accent");
        _start.IsEnabled = drives.Count > 0;
        _start.Click += (_, _) => Measure(drives[_drives.SelectedIndex].Name);
        _stop.Click += (_, _) => _cancel?.Cancel();
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                AxoTheme.Text(Strings.DiskTitle, 26, weight: FontWeight.SemiBold), _status,
                new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { _drives, _start, _stop } },
            },
        };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _content });
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _cancel?.Cancel(); // écran quitté : le disque n'est plus sollicité
    }

    private async void Measure(string path)
    {
        using var cancel = _cancel = new CancellationTokenSource();
        (_start.IsEnabled, _drives.IsEnabled, _stop.IsVisible) = (false, false, true);
        _content.Children.Clear();
        _status.Text = Strings.DiskScanning;
        try
        {
            var progress = new Progress<int>(n => { if (_cancel is not null) _status.Text = CareText.Format(Strings.DiskProgress, n); });
            var report = await Task.Run(() => DiskUsage.Measure(path, progress, cancel.Token));
            _cancel = null;
            _status.Text = CareText.Format(Strings.DiskResult, report.Root.Files, CareText.Size(report.Root.Size))
                + (report.Unreadable > 0 ? " " + CareText.Format(Strings.DiskUnreadable, report.Unreadable) : "");
            Show(report, report.Root);
        }
        catch (OperationCanceledException) { _status.Text = Strings.DiskStopped; }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        _cancel = null;
        (_start.IsEnabled, _drives.IsEnabled, _stop.IsVisible) = (true, true, false);
    }

    private void Show(DiskReport report, FolderUsage folder)
    {
        _content.Children.Clear();
        var folders = new StackPanel { Spacing = 4 };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        if (folder.Parent is { } parent)
        {
            var up = new Button { Content = Strings.DiskUp };
            up.Click += (_, _) => Show(report, parent);
            title.Children.Add(up);
        }
        title.Children.Add(AxoTheme.Text($"{folder.Path} · {CareText.Size(folder.Size)}", 16, weight: FontWeight.SemiBold));
        folders.Children.Add(title);
        foreach (var child in folder.Folders.Take(MaxFolders).Where(c => c.Size > 0))
        {
            var row = Bar(child.Name, child.Size, folder.Size);
            var button = new Button
            {
                Content = row, Background = Brushes.Transparent, Padding = new Thickness(6, 3),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetName(button, $"{child.Name} : {CareText.Size(child.Size)}");
            button.Click += (_, _) => Show(report, child);
            folders.Children.Add(button);
        }
        if (folder.OwnSize > 0)
        {
            var own = Bar(Strings.DiskOwnFiles, folder.OwnSize, folder.Size);
            own.Margin = new Thickness(6, 3);
            folders.Children.Add(own);
        }
        _content.Children.Add(AxoTheme.Card(folders));

        var prefix = folder.Path.TrimEnd('\\') + '\\';
        var largest = report.Largest.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Take(30).ToList();
        if (largest.Count == 0) return;
        var files = new StackPanel { Spacing = 6, Children = { AxoTheme.Text(Strings.DiskLargest, 16, weight: FontWeight.SemiBold) } };
        foreach (var file in largest)
        {
            var open = new Button { Content = Strings.DiskOpen, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(open, CareText.Format(Strings.DiskOpenOf, file.Path));
            open.Click += (_, _) => Reveal(file.Path);
            SetDock(open, Dock.Right);
            files.Children.Add(new DockPanel { Children = { open, AxoTheme.Text($"{CareText.Size(file.Size)} · {file.Path}", 13) } });
        }
        _content.Children.Add(AxoTheme.Card(files));
    }

    /// <summary>Nom, barre proportionnelle au dossier ouvert, puis taille écrite.</summary>
    private static Grid Bar(string name, long size, long total)
    {
        var grid = new Grid { ColumnDefinitions = new("2*,3*,110"), ColumnSpacing = 12 };
        var label = AxoTheme.Text(name, 13);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        var share = total == 0 ? 0 : (double)size / total;
        var bar = new Grid { Height = 8, VerticalAlignment = VerticalAlignment.Center, ColumnDefinitions = [new(share, GridUnitType.Star), new(1 - share, GridUnitType.Star)] };
        bar.Children.Add(new Border { Background = AxoTheme.Brush("AxoCareMint"), CornerRadius = new CornerRadius(0, 4, 4, 0), MinWidth = 2 });
        var value = AxoTheme.Text(CareText.Size(size), 13);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(bar, 1);
        Grid.SetColumn(value, 2);
        grid.Children.AddRange([label, bar, value]);
        return grid;
    }

    /// <summary>Ouvre l'Explorateur de Windows sur le fichier, sans l'exécuter. Un chemin ne peut pas contenir de guillemet.</summary>
    private static void Reveal(string path) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\""))?.Dispose();
}
