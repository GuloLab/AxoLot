using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Nettoyage : analyse, aperçu de chaque fichier, confirmation, quarantaine, rapport.</summary>
public sealed class CleaningView : DockPanel
{
    private sealed record Found(CleaningRule Rule, List<FoundFile> Files, string[] Running)
    {
        public long Size { get; } = Files.Sum(f => f.Size);
        public bool Selected { get; set; } = Rule.Selected && Running.Length == 0;
    }

    private readonly Button _scan = AxoTheme.Button(Strings.CleanRescan, Icons.Refresh);
    private readonly Button _clean = new() { IsVisible = false, Classes = { "accent" } };
    private readonly TextBlock _status = AxoTheme.Text(Strings.CleanIntro, 13, secondary: true);
    private readonly ContentControl _body = new() { VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly TextBlock _total = AxoTheme.Text("", 24, weight: FontWeight.SemiBold), _totalFiles = AxoTheme.Text("", 12, secondary: true),
        _selected = AxoTheme.Text("", 16, weight: FontWeight.SemiBold);
    private List<Found> _found = [];
    private BinContent _bin;
    private string? _binError;
    private bool _narrow;
    private string _category = CareModule.Platform.Rules[0].Category;

    public CleaningView()
    {
        _scan.Click += (_, _) => Run(ScanAsync);
        _clean.Click += (_, _) => Run(CleanAsync);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(new ScreenTitle(Strings.CleanTab, Strings.CleanTitle), _status, _scan, _clean);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(_body);
        SizeChanged += (_, e) =>
        {
            if (_narrow == e.NewSize.Width < 760) return;
            _narrow = !_narrow;
            if (_total.Parent is not null) Show(); // déjà analysé
        };
    }

    /// <summary>Analyse courte, en lecture seule : elle part à la première ouverture.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_body.Content is null) Run(ScanAsync);
    }

    private async void Run(Func<Task<string?>> operation)
    {
        IsEnabled = false;
        try { _status.Text = await operation() ?? _status.Text; }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        IsEnabled = true;
    }

    private async Task<string?> ScanAsync()
    {
        _status.Text = Strings.CleanScanning;
        _found = await Task.Run(() => CareModule.Platform.Rules
            .Select(r => new Found(r, CareModule.Platform.Scan(r), r.RunningProcesses()))
            .Where(f => f.Files.Count > 0).ToList());
        (_bin, _binError) = (default, null);
        try { if (CareModule.Platform.Bin is { } bin) _bin = await Task.Run(bin.Read); }
        catch (SafetyException e) { _binError = e.Message; } // le reste de l'analyse reste utile
        Show();
        return _found.Count == 0 ? Strings.CleanNothing : CareText.Format(Strings.CleanFound, _found.Sum(f => f.Files.Count), CareText.Size(_found.Sum(f => f.Size)));
    }

    /// <summary>Catégories et total à gauche, éléments de la catégorie choisie à droite.</summary>
    private void Show()
    {
        var left = new StackPanel { Spacing = 4 };
        foreach (var category in CareModule.Platform.Rules.Select(r => r.Category).Distinct()) left.Children.Add(BuildCategory(category));
        (_total.Text, _totalFiles.Text) = (CareText.Size(_found.Sum(f => f.Size)), CareText.Format(Strings.CleanFiles, _found.Sum(f => f.Files.Count)));
        Detach(_total, _totalFiles, _selected, _rows);
        var total = AxoTheme.Card(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                AxoTheme.Text(Strings.CleanTotal, 12, secondary: true), _total, _totalFiles,
                new Border { Height = 1, Background = AxoTheme.Brush("AxoBorderSubtle"), Margin = new Thickness(0, 10) },
                AxoTheme.Text(Strings.CleanSelected, 12, secondary: true), _selected,
            },
        });
        total.Margin = new Thickness(0, 12, 0, 0);
        left.Children.Add(total);
        (_rows.Margin, left.Margin) = (default, default);
        if (_narrow) _body.Content = AxoTheme.Scroll(new StackPanel { Spacing = 18, Children = { left, _rows } });
        else
        {
            var right = AxoTheme.Scroll(_rows);
            Grid.SetColumn(right, 1);
            _body.Content = new Grid { ColumnDefinitions = new("236,*"), ColumnSpacing = 20, Children = { AxoTheme.Scroll(left), right } };
        }
        ShowRows();
    }

    private static void Detach(params Control[] controls)
    {
        foreach (var control in controls)
            if (control.Parent is Panel panel) panel.Children.Remove(control);
            else if (control.Parent is ContentControl holder) holder.Content = null;
    }

    private RadioButton BuildCategory(string category)
    {
        var files = _found.Where(f => f.Rule.Category == category).Sum(f => f.Files.Count);
        var name = CareText.Get("RuleCategory" + category);
        var count = AxoTheme.Badge(CareText.Format("{0:N0}", files));
        SetDock(count, Dock.Right);
        var title = new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var note = AxoTheme.Text(CareText.Get("CategoryNote" + category), 12, secondary: true);
        var icon = AxoTheme.Icon(Icon(category));
        icon.Margin = new Thickness(0, 0, 12, 0);
        var entry = new RadioButton
        {
            GroupName = "categories", IsChecked = category == _category, Classes = { "nav" },
            Content = new DockPanel { Children = { count, icon, new StackPanel { Spacing = 2, Margin = new Thickness(0, 4), Children = { title, note } } } },
        };
        AutomationProperties.SetName(entry, $"{name}{Strings.Colon}{CareText.Format(Strings.CleanFiles, files)}");
        entry.IsCheckedChanged += (_, _) =>
        {
            if (entry.IsChecked != true) return;
            _category = category;
            ShowRows();
        };
        return entry;
    }

    private static string Icon(string category) => category switch
    {
        "Browsers" => Icons.Globe, "Apps" => Icons.App, "Games" => Icons.Games, "Linux" or "Mac" => Icons.Disk, _ => Icons.Windows,
    };

    private void ShowRows()
    {
        _rows.Children.Clear();
        var shown = _found.Where(f => f.Rule.Category == _category).ToList();
        var heading = AxoTheme.Heading(CareText.Get("RuleCategory" + _category));
        heading.VerticalAlignment = VerticalAlignment.Center;
        var head = new DockPanel { MinHeight = 28 };
        var free = shown.Where(f => f.Running.Length == 0).ToList();
        if (free.Count > 1)
        {
            var none = free.All(f => f.Selected);
            var all = new Button { Content = none ? Strings.CleanNone : Strings.CleanAll, Classes = { "link" } };
            all.Click += (_, _) =>
            {
                foreach (var found in free) found.Selected = !none;
                ShowRows();
            };
            SetDock(all, Dock.Right);
            head.Children.Add(all);
        }
        head.Children.Add(heading);
        _rows.Children.Add(head);
        foreach (var found in shown.OrderByDescending(f => f.Size)) _rows.Children.Add(BuildRule(found));
        if (_category == "Windows" && _binError is not null) _rows.Children.Add(AxoTheme.Card(AxoTheme.Text(_binError, 13, secondary: true)));
        if (_category == "Windows" && _bin.Items > 0) _rows.Children.Add(BuildBin());
        else if (shown.Count == 0) _rows.Children.Add(AxoTheme.Card(AxoTheme.Text(Strings.CleanEmptyCategory, 13, secondary: true)));
        _rows.Children.Add(AxoTheme.Text(Strings.CleanSafe, 12, secondary: true));
        UpdateSelection();
    }

    private Border BuildRule(Found found)
    {
        var rule = found.Rule;
        var name = CareText.Get("Rule_" + rule.Id);
        var box = new CheckBox { IsChecked = found.Selected, IsEnabled = found.Running.Length == 0, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, $"{name}, {CareText.Size(found.Size)}");
        box.IsCheckedChanged += (_, _) =>
        {
            found.Selected = box.IsChecked == true;
            UpdateSelection();
        };

        var chevron = new ContentControl { Content = AxoTheme.Icon(Icons.Right, 14, AxoTheme.Brush("AxoTextSecondary")) };
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { AxoTheme.Text(name, 14, weight: FontWeight.SemiBold), AxoTheme.Text(CareText.Get("RuleNote_" + rule.Id), 12, secondary: true) } };
        if (found.Running.Length > 0) text.Children.Add(AxoTheme.Text("⚠ " + CareText.Format(Strings.CleanClose, name), 13));
        var badge = AxoTheme.Badge(CareText.Format(Strings.CleanFiles, found.Files.Count));
        var size = AxoTheme.Text(CareText.Size(found.Size), 14, weight: FontWeight.SemiBold);
        (size.MinWidth, size.TextAlignment, size.VerticalAlignment) = (76, TextAlignment.Right, VerticalAlignment.Center);
        var line = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto,Auto"), ColumnSpacing = 12 };
        Control[] cells = [chevron, AxoTheme.Icon(Icon(rule.Category), 18, AxoTheme.Brush("AxoAccent")), text, badge, size];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            line.Children.Add(cells[i]);
        }
        var open = new ToggleButton { Content = line, Classes = { "plain" }, Padding = new Thickness(8, 8) };
        AutomationProperties.SetName(open, CareText.Format(Strings.CleanDetailsOf, name));

        var details = new ContentControl { IsVisible = false, Margin = new Thickness(44, 4, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        open.IsCheckedChanged += (_, _) =>
        {
            details.IsVisible = open.IsChecked == true;
            chevron.Content = AxoTheme.Icon(details.IsVisible ? Icons.Down : Icons.Right, 14, AxoTheme.Brush("AxoTextSecondary"));
            details.Content ??= new StackPanel // construit à la demande : des milliers de lignes possibles
            {
                Spacing = 8,
                Children =
                {
                    AxoTheme.Text(CareText.Format(Strings.CleanSource, rule.Source, rule.License), 12, secondary: true),
                    new ListBox
                    {
                        MaxHeight = 240, FontSize = 12, FontFamily = AxoTheme.CodeFont,
                        ItemsSource = found.Files.OrderByDescending(f => f.Size).Select(f => $"{CareText.Size(f.Size)} · {f.Path}").ToArray(),
                    },
                },
            };
        };
        SetDock(box, Dock.Left);
        SetDock(details, Dock.Bottom);
        var card = AxoTheme.Card(new DockPanel { Children = { details, box, open } });
        card.Padding = new Thickness(14, 4, 8, 4);
        return card;
    }

    /// <summary>À part : la corbeille ne passe pas par la quarantaine, et n'entre donc dans aucun total.</summary>
    private Border BuildBin()
    {
        var empty = new Button { Content = Strings.BinRun, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        empty.Click += (_, _) => Run(EmptyBinAsync);
        SetDock(empty, Dock.Right);
        var icon = AxoTheme.Icon(Icons.Trash, 18, AxoTheme.Brush("AxoAccent"));
        icon.Margin = new Thickness(0, 0, 14, 0);
        return AxoTheme.Card(new DockPanel
        {
            Children =
            {
                empty, icon,
                new StackPanel { Spacing = 2, Children = { AxoTheme.Text(CareText.Format(Strings.BinTitle, CareText.Size(_bin.Size)), 14, weight: FontWeight.SemiBold), AxoTheme.Text(CareText.Format(Strings.BinNote, _bin.Items), 12, secondary: true) } },
            },
        });
    }

    private async Task<string?> EmptyBinAsync()
    {
        var bin = CareModule.Platform.Bin!;
        var (engine, plan) = await Task.Run(() =>
        {
            var e = CareModule.Platform.CreateUserEngine();
            return (e, e.Preview([new(ActionKind.EmptyRecycleBin, bin.Target, null, Strings.BinAction, Risk.High, bin.Source)]));
        });
        string message;
        if (plan.Items[0].Snapshot is not { } before) message = plan.Items[0].Refusal!;
        else if (!await CareText.AskAsync(this, CareText.Format(Strings.BinConfirm, CareText.Size(before.Size)), Strings.BinYes)) return Strings.CleanCancelled;
        else
        {
            _status.Text = Strings.BinRunning;
            var result = (await Task.Run(() => engine.Execute(plan.Confirm())))[0];
            message = result.State == ActionState.Verified ? CareText.Format(Strings.BinDone, CareText.Size(before.Size)) : result.Error!;
        }
        await ScanAsync();
        return message;
    }

    private void UpdateSelection()
    {
        var selected = _found.Where(f => f.Selected).ToList();
        var size = CareText.Size(selected.Sum(f => f.Size));
        _selected.Text = size;
        _clean.IsVisible = selected.Count > 0;
        AxoTheme.SetContent(_clean, CareText.Format(Strings.CleanRun, selected.Sum(f => f.Files.Count), size), Icons.Archive);
    }

    private async Task<string?> CleanAsync()
    {
        var selected = _found.Where(f => f.Selected).ToList();
        _status.Text = Strings.CleanChecking;
        // Aperçu du moteur de sécurité : chaque fichier est contrôlé et son état retenu avant la question.
        var (engine, plan) = await Task.Run(() =>
        {
            var e = CareModule.Platform.CreateUserEngine();
            e.Recover();
            return (e, e.Preview(selected.SelectMany(f => f.Files.Select(file => new ActionRequest(ActionKind.QuarantineFile, file.Path, null,
                CareText.Format(Strings.CleanAction, CareText.Get("Rule_" + f.Rule.Id)), f.Rule.Risk, f.Rule.Source)))));
        });
        var ready = plan.Items.Where(i => i.Snapshot is not null).ToList();
        var refused = plan.Items.Count - ready.Count;
        if (ready.Count == 0) return Strings.CleanNothing;
        var question = CareText.Format(Strings.CleanConfirm, ready.Count, CareText.Size(ready.Sum(i => i.Snapshot!.Size)),
            string.Join("\n", selected.Select(f => "• " + CareText.Get("Rule_" + f.Rule.Id))))
            + (refused > 0 ? "\n\n" + CareText.Format(Strings.CleanRefused, refused) : "");
        if (!await CareText.AskAsync(this, question)) return Strings.CleanCancelled;

        var running = selected.SelectMany(f => f.Rule.RunningProcesses()).ToList();
        if (running.Count > 0) return CareText.Format(Strings.CleanClose, string.Join(", ", running)); // rouvert entre-temps
        var progress = new Progress<int>(done => _status.Text = CareText.Format(Strings.CleanProgress, done, plan.Items.Count));
        var results = await Task.Run(() => engine.Execute(plan.Confirm(), progress));

        var moved = results.Where(r => r.State == ActionState.Verified).ToList();
        var skipped = results.Count - moved.Count;
        var freed = await Quarantine.OfferAsync(this, engine, moved, text => _status.Text = text);
        await ScanAsync();
        return (freed ?? CareText.Format(Strings.CleanDone, moved.Count, CareText.Size(moved.Sum(r => r.Size))))
            + (skipped > 0 ? " " + CareText.Format(Strings.CleanSkipped, skipped) : "");
    }
}
