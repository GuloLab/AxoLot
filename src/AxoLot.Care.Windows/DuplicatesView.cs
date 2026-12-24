using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Doublons des dossiers personnels. Rien n'est coché sans un clic et la dernière copie d'un groupe ne peut pas l'être.</summary>
public sealed class DuplicatesView : DockPanel
{
    private const int MaxGroups = 200;

    private readonly Button _scan = AxoTheme.Button(Strings.CleanScan, Icons.Copy, accent: true);
    private readonly Button _stop = AxoTheme.Button(Strings.DiskStop, Icons.Close);
    private readonly Button _remove = new() { IsVisible = false, Classes = { "accent" } };
    private readonly TextBlock _status = AxoTheme.Text(Strings.DupIntro, 13, secondary: true);
    private readonly StackPanel _content = new() { Spacing = 10 };
    private readonly HashSet<string> _selected = new(StringComparer.OrdinalIgnoreCase);
    private readonly string[] _zones;
    private List<DuplicateGroup> _groups = [];
    private CancellationTokenSource? _cancel;

    public DuplicatesView() : this(Duplicates.Zones) { }

    internal DuplicatesView(string[] zones)
    {
        _zones = zones;
        _stop.IsVisible = false;
        _scan.Click += (_, _) => Scan();
        _stop.Click += (_, _) => _cancel?.Cancel();
        _remove.Click += (_, _) => Remove();
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(Strings.DupTab, _status, _scan, _stop, _remove);
        SetDock(header, Dock.Top);
        Children.Add(header);
        var folders = string.Join("\n", zones);
        _content.Children.Add(AxoTheme.Empty(Icons.Copy, Strings.DupStart, CareText.Format(Strings.DupStartText, CareText.Size(Duplicates.Minimum), folders)));
        Children.Add(AxoTheme.Scroll(_content));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _cancel?.Cancel(); // écran quitté : le disque n'est plus lu
    }

    private async void Scan()
    {
        using var cancel = _cancel = new CancellationTokenSource();
        (_scan.IsEnabled, _stop.IsVisible, _remove.IsVisible) = (false, true, false);
        _content.Children.Clear();
        _selected.Clear();
        _status.Text = Strings.CleanScanning;
        try
        {
            var progress = new Progress<int>(n => { if (_cancel is not null) _status.Text = CareText.Format(Strings.DupProgress, n); });
            _groups = await Task.Run(() => Duplicates.Find(_zones, progress: progress, cancel: cancel.Token));
            _cancel = null;
            Show();
        }
        catch (OperationCanceledException) { _status.Text = Strings.DiskStopped; }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        _cancel = null;
        (_scan.IsEnabled, _stop.IsVisible) = (true, false);
    }

    private void Show()
    {
        _content.Children.Clear();
        _status.Text = _groups.Count == 0 ? Strings.DupNothing
            : CareText.Format(Strings.DupFound, _groups.Count, CareText.Size(_groups.Sum(g => g.Extra)))
              + (_groups.Count > MaxGroups ? " " + CareText.Format(Strings.DupFirst, MaxGroups) : "");
        foreach (var group in _groups.Take(MaxGroups)) _content.Children.Add(Build(group));
        Update();
    }

    private Border Build(DuplicateGroup group)
    {
        var list = new StackPanel { Spacing = 4 };
        var name = Path.GetFileName(group.Files[0].Path);
        var help = new Button { Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
        SetDock(help, Dock.Right);
        list.Children.Add(new DockPanel { Children = { help, AxoTheme.Text(CareText.Format(Strings.DupGroup, group.Files.Count, CareText.Size(group.Size), name), 14, weight: FontWeight.SemiBold) } });
        var boxes = new List<CheckBox>();
        void Refresh()
        {
            Lock(boxes);
            var any = boxes.Exists(b => b.IsChecked == true);
            help.Content = any ? Strings.DupClear : Strings.DupOldest;
            AutomationProperties.SetName(help, CareText.Format(any ? Strings.DupClearOf : Strings.DupOldestOf, name));
        }
        help.Click += (_, _) =>
        {
            var keep = boxes.Exists(b => b.IsChecked == true) ? null : group.Oldest;
            for (var i = 0; i < boxes.Count; i++) boxes[i].IsChecked = keep is not null && group.Files[i].Path != keep.Path;
        };
        foreach (var file in group.Files)
        {
            var box = new CheckBox { Content = AxoTheme.Text(CareText.Format("{0:d} · {1}", file.NewestUtc.ToLocalTime(), file.Path), 13), IsChecked = _selected.Contains(file.Path), MinWidth = 0 };
            AutomationProperties.SetName(box, CareText.Format(Strings.DupBox, file.Path));
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _selected.Add(file.Path);
                else _selected.Remove(file.Path);
                Refresh();
                Update();
            };
            boxes.Add(box);
            var open = new Button { Content = Strings.DiskOpen, Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(open, CareText.Format(Strings.DiskOpenOf, file.Path));
            open.Click += (_, _) => DiskUsage.Reveal(file.Path);
            SetDock(open, Dock.Right);
            list.Children.Add(new DockPanel { Children = { open, box } });
        }
        Refresh();
        return AxoTheme.Card(list);
    }

    /// <summary>Une copie reste toujours décochée : la dernière ne peut pas être choisie.</summary>
    private static void Lock(List<CheckBox> boxes)
    {
        var full = boxes.Count(b => b.IsChecked == true) == boxes.Count - 1;
        foreach (var box in boxes) box.IsEnabled = !full || box.IsChecked == true;
    }

    private IEnumerable<(FoundFile File, string Kept)> Chosen() =>
        from g in _groups
        let kept = g.Files.First(f => !_selected.Contains(f.Path)).Path
        from f in g.Files
        where _selected.Contains(f.Path)
        select (f, kept);

    private void Update()
    {
        var chosen = Chosen().ToList();
        _remove.IsVisible = chosen.Count > 0;
        AxoTheme.SetContent(_remove, CareText.Format(Strings.DupRun, chosen.Count, CareText.Size(chosen.Sum(c => c.File.Size))), Icons.Archive);
    }

    private async void Remove()
    {
        IsEnabled = false;
        try { _status.Text = await RemoveAsync(); }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        IsEnabled = true;
    }

    private async Task<string> RemoveAsync()
    {
        var (results, stopped) = await ChosenFiles.QuarantineAsync(this, _status, [.. Chosen().Select(c => new ActionRequest(ActionKind.QuarantineDuplicate, c.File.Path, c.Kept,
            CareText.Format(Strings.DupAction, Path.GetFileName(c.File.Path)), Risk.Medium, CareText.Format(Strings.DupSource, c.Kept)))], Strings.DupConfirm);
        if (stopped is not null) return stopped;
        var moved = results.Where(r => r.State == ActionState.Verified).ToList();
        var gone = moved.Select(r => r.Request.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _groups = [.. _groups.Select(g => g with { Files = [.. g.Files.Where(f => !gone.Contains(f.Path))] }).Where(g => g.Files.Count > 1)];
        _selected.ExceptWith(gone);
        Show();
        var failed = results.Where(r => r.State != ActionState.Verified && r.Error is not null).Select(r => r.Error!).Distinct().ToList();
        return CareText.Format(Strings.DupDone, moved.Count, CareText.Size(moved.Sum(r => r.Size)))
            + (failed.Count > 0 ? "\n" + string.Join("\n", failed) : "");
    }
}
