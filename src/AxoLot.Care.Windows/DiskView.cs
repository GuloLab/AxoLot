using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Place libre dans le temps, espace par dossier et plus gros fichiers. Lecture seule : rien ne peut être supprimé d'ici.</summary>
public sealed class DiskView : DockPanel
{
    private const int MaxFolders = 50;

    private readonly ComboBox _drives = new() { MinWidth = 220 };
    private readonly Button _start = AxoTheme.Button(Strings.CleanScan, Icons.Disk, accent: true);
    private readonly Button _stop = AxoTheme.Button(Strings.DiskStop, Icons.Close);
    private readonly TextBlock _status = AxoTheme.Text(Strings.DiskIntro, 13, secondary: true);
    private readonly ContentControl _body = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Control? _free;
    private readonly RadioButton _byFolder, _byFile;
    private DiskReport? _report;
    private FolderUsage? _folder;
    private CancellationTokenSource? _cancel;

    /// <param name="free">Évolution de la place libre, quand le programme la suit. Affichée d'abord : elle est immédiate.</param>
    public DiskView(Control? free = null)
    {
        _free = free;
        _stop.IsVisible = false;
        var drives = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).ToList();
        _drives.ItemsSource = drives.Select(d => CareText.Format(Strings.DiskDrive, d.Name, CareText.Size(d.TotalFreeSpace), CareText.Size(d.TotalSize))).ToArray();
        _drives.SelectedIndex = 0;
        AutomationProperties.SetName(_drives, Strings.DiskChoose);
        _start.IsEnabled = drives.Count > 0;
        _start.Click += (_, _) => Measure(drives[_drives.SelectedIndex].Name);
        _stop.Click += (_, _) => _cancel?.Cancel();
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(new ScreenTitle(Strings.DiskTab, Strings.DiskTitle), _status, _drives, _start, _stop);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 14) };
        if (free is not null) tabs.Children.Add(Tab(Strings.StorageTab));
        tabs.Children.AddRange([_byFolder = Tab(Strings.DiskFolders), _byFile = Tab(Strings.DiskLargest)]);
        SetDock(header, Dock.Top);
        SetDock(tabs, Dock.Top);
        Children.AddRange([header, tabs, _body]);
        ((RadioButton)tabs.Children[0]).IsChecked = true;
    }

    private RadioButton Tab(string name)
    {
        var tab = new RadioButton { GroupName = "espace", Content = name, Classes = { "nav", "tab" } };
        tab.IsCheckedChanged += (_, _) => { if (tab.IsChecked == true) Show(); };
        return tab;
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
        (_report, _folder) = (null, null);
        if (_byFile.IsChecked != true) _byFolder.IsChecked = true;
        Show();
        _status.Text = Strings.CleanScanning;
        try
        {
            var progress = new Progress<int>(n => { if (_cancel is not null) _status.Text = CareText.Format(Strings.DiskProgress, n); });
            var report = await Task.Run(() => DiskUsage.Measure(path, progress, cancel.Token));
            _cancel = null;
            _status.Text = CareText.Format(Strings.DiskResult, report.Root.Files, CareText.Size(report.Root.Size))
                + (report.Unreadable > 0 ? " " + CareText.Format(Strings.DiskUnreadable, report.Unreadable) : "");
            (_report, _folder) = (report, report.Root);
        }
        catch (OperationCanceledException) { _status.Text = Strings.DiskStopped; }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        _cancel = null;
        (_start.IsEnabled, _drives.IsEnabled, _stop.IsVisible) = (true, true, false);
        Show();
    }

    /// <summary>Une seule analyse sert aux dossiers et aux gros fichiers.</summary>
    private void Show()
    {
        var files = _byFile.IsChecked == true;
        if (!files && _byFolder.IsChecked != true) _body.Content = _free;
        else if (_report is not { } report || _folder is not { } folder)
            _body.Content = _cancel is not null ? null : AxoTheme.Empty(files ? Icons.File : Icons.Disk, Strings.DiskStart, files ? Strings.BigStartText : Strings.DiskStartText);
        else
        {
            var content = new StackPanel { Spacing = 12 };
            if (files) content.Children.Add(Largest(report.Largest));
            else
            {
                content.Children.Add(Folders(folder));
                var prefix = folder.Path.TrimEnd('\\') + '\\';
                var largest = report.Largest.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Take(30).ToList();
                if (largest.Count > 0) content.Children.Add(Largest(largest));
            }
            _body.Content = AxoTheme.Scroll(content);
        }
    }

    private void Enter(FolderUsage folder)
    {
        _folder = folder;
        Show();
    }

    private Border Folders(FolderUsage folder)
    {
        var folders = new StackPanel { Spacing = 4 };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        if (folder.Parent is { } parent)
        {
            var up = AxoTheme.Button(Strings.DiskUp, Icons.Undo);
            up.Click += (_, _) => Enter(parent);
            title.Children.Add(up);
        }
        var path = AxoTheme.Text($"{folder.Path} · {CareText.Size(folder.Size)}", 16, weight: FontWeight.SemiBold);
        path.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 0, 8);
        title.Children.Add(path);
        folders.Children.Add(title);
        foreach (var child in folder.Folders.Take(MaxFolders).Where(c => c.Size > 0))
        {
            var row = Bar(Icons.Folder, child.Name, child.Size, folder.Size);
            var button = new Button
            {
                Content = row, Classes = { "plain" }, Padding = new Thickness(8, 5), MinHeight = 32,
            };
            AutomationProperties.SetName(button, $"{child.Name}{Strings.Colon}{CareText.Size(child.Size)}");
            button.Click += (_, _) => Enter(child);
            folders.Children.Add(button);
        }
        if (folder.OwnSize > 0)
        {
            var own = Bar(Icons.File, Strings.DiskOwnFiles, folder.OwnSize, folder.Size);
            own.Margin = new Thickness(8, 5);
            folders.Children.Add(own);
        }
        return AxoTheme.Card(folders);
    }

    private static Border Largest(IReadOnlyList<FoundFile> largest)
    {
        var files = new StackPanel { Spacing = 6, Children = { AxoTheme.Text(Strings.DiskLargest, 16, weight: FontWeight.SemiBold) } };
        foreach (var file in largest)
        {
            var open = new Button { Content = Strings.DiskOpen, Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(open, CareText.Format(Strings.DiskOpenOf, file.Path));
            open.Click += (_, _) => Reveal(file.Path);
            SetDock(open, Dock.Right);
            files.Children.Add(new DockPanel { Children = { open, AxoTheme.Text($"{CareText.Size(file.Size)} · {file.Path}", 13) } });
        }
        return AxoTheme.Card(files);
    }

    /// <summary>Nom, barre proportionnelle au dossier ouvert, puis taille écrite.</summary>
    private static Grid Bar(string icon, string name, long size, long total)
    {
        var grid = new Grid { ColumnDefinitions = new("Auto,2*,3*,90"), ColumnSpacing = 12 };
        var value = AxoTheme.Text(CareText.Size(size), 13, weight: FontWeight.SemiBold);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Control[] cells = [AxoTheme.Icon(icon, 16, AxoTheme.Brush("AxoTextSecondary")), AxoTheme.Text(name, 13).OneLine(), AxoTheme.Meter(total == 0 ? 0 : (double)size / total), value];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    /// <summary>Ouvre l'Explorateur de Windows sur le fichier, sans l'exécuter. Un chemin ne peut pas contenir de guillemet.</summary>
    internal static void Reveal(string path) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\""))?.Dispose();
}
