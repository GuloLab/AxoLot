using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using AxoKit.Core;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.Care;

/// <summary>Nettoyage : analyse, aperçu de chaque fichier, confirmation, quarantaine, rapport.</summary>
public sealed class CleaningView : DockPanel
{
    private sealed record Found(CleaningRule Rule, List<FoundFile> Files, string[] Running)
    {
        public long Size { get; } = Files.Sum(f => f.Size);
        public bool Selected { get; set; } = Rule.Selected && Running.Length == 0;
    }

    private readonly Button _scan = new() { Content = Strings.CleanScan };
    private readonly Button _clean = new() { IsVisible = false };
    private readonly TextBlock _status = AxoTheme.Text(Strings.CleanIntro, 13, secondary: true);
    private readonly StackPanel _list = new() { Spacing = 12 };
    private List<Found> _found = [];

    public CleaningView()
    {
        Margin = new Thickness(12);
        _scan.Classes.Add("accent");
        _clean.Classes.Add("accent");
        _scan.Click += (_, _) => Run(ScanAsync);
        _clean.Click += (_, _) => Run(CleanAsync);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                AxoTheme.Text(Strings.CleanTitle, 26, weight: FontWeight.SemiBold),
                _status,
                new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { _scan, _clean } },
            },
        };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list });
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
        _found = await Task.Run(() => CleaningRule.All
            .Select(r => new Found(r, CleaningScanner.Scan(r), r.RunningProcesses()))
            .Where(f => f.Files.Count > 0).ToList());
        Show();
        _scan.Classes.Remove("accent");
        _scan.Content = Strings.CleanRescan;
        return _found.Count == 0 ? Strings.CleanNothing : CareText.Format(Strings.CleanFound, _found.Sum(f => f.Files.Count), CareText.Size(_found.Sum(f => f.Size)));
    }

    private void Show()
    {
        _list.Children.Clear();
        foreach (var group in _found.GroupBy(f => f.Rule.Category))
        {
            var lines = new StackPanel { Spacing = 8, Children = { AxoTheme.Text(CareText.Get("RuleCategory" + group.Key), 16, weight: FontWeight.SemiBold) } };
            foreach (var found in group) lines.Children.Add(BuildRule(found));
            _list.Children.Add(AxoTheme.Card(lines));
        }
        UpdateButton();
    }

    private StackPanel BuildRule(Found found)
    {
        var rule = found.Rule;
        var name = CareText.Get("Rule_" + rule.Id);
        var box = new CheckBox
        {
            Content = CareText.Format(Strings.CleanRuleLine, name, CareText.Size(found.Size), found.Files.Count),
            IsChecked = found.Selected,
            IsEnabled = found.Running.Length == 0,
        };
        box.IsCheckedChanged += (_, _) =>
        {
            found.Selected = box.IsChecked == true;
            UpdateButton();
        };
        var details = new Expander { Header = Strings.CleanDetails, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        AutomationProperties.SetName(details, CareText.Format(Strings.CleanDetailsOf, name));
        details.Expanding += (_, _) => details.Content ??= new StackPanel // construit à la demande : des milliers de lignes possibles
        {
            Spacing = 8,
            Children =
            {
                AxoTheme.Text(CareText.Format(Strings.CleanSource, rule.Source, rule.License), 12, secondary: true),
                new ListBox
                {
                    MaxHeight = 240,
                    ItemsSource = found.Files.OrderByDescending(f => f.Size).Select(f => $"{CareText.Size(f.Size)} · {f.Path}").ToArray(),
                },
            },
        };
        var panel = new StackPanel { Children = { box } };
        panel.Children.Add(AxoTheme.Text(CareText.Get("RuleNote_" + rule.Id), 12, secondary: true));
        if (found.Running.Length > 0) panel.Children.Add(AxoTheme.Text("⚠ " + CareText.Format(Strings.CleanClose, name), 13));
        panel.Children.Add(details);
        return panel;
    }

    private void UpdateButton()
    {
        var selected = _found.Where(f => f.Selected).ToList();
        _clean.IsVisible = selected.Count > 0;
        _clean.Content = CareText.Format(Strings.CleanRun, selected.Sum(f => f.Files.Count), CareText.Size(selected.Sum(f => f.Size)));
    }

    private async Task<string?> CleanAsync()
    {
        var selected = _found.Where(f => f.Selected).ToList();
        _status.Text = Strings.CleanChecking;
        // Aperçu du moteur de sécurité : chaque fichier est contrôlé et son état retenu avant la question.
        var (engine, plan) = await Task.Run(() =>
        {
            var e = WindowsSafety.CreateUserEngine();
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
        await ScanAsync();
        return CareText.Format(Strings.CleanDone, moved.Count, CareText.Size(moved.Sum(r => r.Size)))
            + (skipped > 0 ? " " + CareText.Format(Strings.CleanSkipped, skipped) : "");
    }
}
