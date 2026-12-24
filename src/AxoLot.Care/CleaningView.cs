using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Nettoyage : tout ce qui peut rendre de la place, rangé par risque, à cocher jusqu'au fichier. Puis quarantaine ou libération, et bilan.</summary>
public sealed class CleaningView : DockPanel
{
    private sealed record Scan(List<PickGroup> Safe, List<PickGroup> Personal, BinContent Bin, string? BinError, bool OldSystem);

    private readonly TextBlock _status = AxoTheme.Text(Strings.CleanIntro, 13, secondary: true);
    private readonly Button _keep = AxoTheme.Button(Strings.CleanRun, Icons.Archive), _free = new() { Classes = { "accent" } };
    private readonly PickList _list;
    private Scan? _scan;
    private long? _oldSystem;
    private CancellationTokenSource? _measure;

    public CleaningView()
    {
        var scan = AxoTheme.Button(Strings.CleanRescan, Icons.Refresh);
        scan.Click += (_, _) => Run(ScanAsync);
        _keep.Click += (_, _) => Run(() => CleanAsync(free: false));
        _free.Click += (_, _) => Run(() => CleanAsync(free: true));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(new ScreenTitle(Strings.CleanTab, Strings.CleanTitle), _status, scan);
        SetDock(header, Dock.Top);
        _list = new PickList(_keep, _free);
        _list.Changed += UpdateButtons;
        UpdateButtons();
        Children.AddRange([header, _list]);
    }

    /// <summary>Analyse courte, en lecture seule : elle part à la première ouverture.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_scan is null) Run(ScanAsync);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _measure?.Cancel(); // écran quitté : le disque n'est plus lu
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
        _scan = await Task.Run(Read);
        Show();
        var (safe, personal) = (Total(_scan.Safe), Total(_scan.Personal));
        return safe + personal == 0 ? Strings.CleanNothing : CareText.Format(Strings.CleanFound, CareText.Size(safe), CareText.Size(personal));

        static long Total(List<PickGroup> groups) => groups.Sum(g => g.Items.Sum(i => i.Size));
    }

    private static Scan Read()
    {
        var platform = CareModule.Platform;
        var rules = platform.Rules.Select(r => (Rule: r, Files: platform.Scan(r))).Where(r => r.Files.Count > 0 || r.Files.Recent >= Shown).ToList();
        var (bin, error) = (default(BinContent), (string?)null);
        try { bin = platform.Bin?.Read() ?? default; }
        catch (SafetyException e) { error = e.Message; } // le reste de l'analyse reste utile
        return new([.. rules.Where(r => r.Rule.Risk == Risk.Low).Select(r => Group(r.Rule, r.Files))],
            [.. rules.Where(r => r.Rule.Risk != Risk.Low).Select(r => Group(r.Rule, r.Files)), .. (platform.Personal?.Invoke() ?? []).Where(s => s.Items.Count > 0).Select(Group)], bin, error, platform.OldSystem?.Exists() == true);
    }

    /// <summary>En dessous, dire ce qui est gardé n'apprend rien.</summary>
    private const long Shown = 100L << 20;

    private static PickGroup Group(CleaningRule rule, FoundFiles files)
    {
        var name = CareText.Get("Rule_" + rule.Id);
        var note = CareText.Get("RuleNote_" + rule.Id) + (files.Recent >= Shown ? "\n" + CareText.Format(Strings.CleanRecent, CareText.Size(files.Recent)) : "");
        string? Block() => ToClose(rule, name) is { } programs ? CareText.Format(Strings.CleanClose, programs) : null;
        var group = new PickGroup(name, note, Icon(rule.Category), [.. files.Select(f => new PickItem(f.Path, f.Path, f.Size, f.NewestUtc.ToLocalTime(), [f.Path]))])
        {
            Rule = rule, Tag = CareText.Get("RuleCategory" + rule.Category), Details = CareText.Format(Strings.CleanSource, rule.Source, rule.License), Block = Block, Blocked = Block(),
        };
        group.Select(group.Items, rule is { Selected: true, Risk: Risk.Low });
        return group;
    }

    /// <summary>Programme à fermer, ou null. Une règle de paquets ne porte pas le nom d'un programme : les siens sont nommés.</summary>
    private static string? ToClose(CleaningRule rule, string name) =>
        rule.RunningProcesses() is { Length: > 0 } running ? rule.Whole ? string.Join(", ", running) : name : null;

    private static PickGroup Group(PersonalSource source) => new(source.Folder ?? Strings.DownTab,
        source.Folder is null ? CareText.Format(Strings.DownIntro, source.Days) : source.Days == 0 ? Strings.CustomAnyAge : CareText.Format(Strings.CustomAge, source.Days),
        source.Folder is null ? Icons.Update : Icons.Folder,
        [.. source.Items.Select(i => new PickItem(i.Path, source.Folder is null ? Path.GetFileName(i.Path) : i.Path, i.Size, i.Date, [.. i.Files.Select(f => f.Path)]))])
    { Reveal = CareModule.Platform.Reveal };

    private static string Icon(string category) => category switch
    {
        "Browsers" => Icons.Globe, "Apps" => Icons.App, "Games" => Icons.Games, "Dev" => Icons.Package, "Linux" or "Mac" => Icons.Disk, _ => Icons.Windows,
    };

    private void Show()
    {
        var (safe, personal, bin, error, old) = _scan!;
        var others = new List<Control>();
        if (old) others.Add(OldSystem(CareModule.Platform.OldSystem!));
        if (error is not null) others.Add(AxoTheme.Card(AxoTheme.Text(error, 13, secondary: true)));
        if (bin.Items > 0)
        {
            var empty = new Button { Content = Strings.BinRun };
            empty.Click += (_, _) => Run(EmptyBinAsync);
            others.Add(Line(Icons.Trash, CareText.Format(Strings.BinTitle, CareText.Size(bin.Size)), CareText.Format(Strings.BinNote, bin.Items), empty));
        }
        if (OperatingSystem.IsWindows()) others.Add(Further());
        _list.Show([new(Strings.CleanSafeTitle, Strings.CleanSafe, safe), new(Strings.CleanCheckTitle, Strings.CleanCheck, personal), new(Strings.CleanOtherTitle, Strings.CleanOther, [], others)]);
    }

    /// <summary>Mesurée à la demande et à part : le reste de l'écran reste utilisable.</summary>
    private Border OldSystem(OldSystemAccess old)
    {
        var open = new Button { Content = Strings.OldWindowsOpen };
        open.Click += (_, _) => old.Open();
        if (_oldSystem is { } size) return Line(Icons.Windows, CareText.Format(Strings.OldWindowsTitle, CareText.Size(size)), Strings.OldWindowsNote, open);
        var measure = new Button { Content = _measure is null ? Strings.OldWindowsMeasure : Strings.OldWindowsMeasuring, IsEnabled = _measure is null };
        measure.Click += async (_, _) =>
        {
            (measure.Content, measure.IsEnabled) = (Strings.OldWindowsMeasuring, false);
            using var cancel = _measure = new CancellationTokenSource();
            try { _oldSystem = await Task.Run(() => old.Measure(cancel.Token)); }
            catch (Exception e) when (e is OperationCanceledException || CareText.IsExpected(e)) { } // écran quitté : à redemander
            _measure = null;
            Show();
        };
        return Line(Icons.Windows, Strings.OldWindows, Strings.OldWindowsNote, measure, open);
    }

    private static Border Line(string icon, string title, string note, params Button[] actions)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        buttons.Children.AddRange(actions);
        SetDock(buttons, Dock.Right);
        var mark = AxoTheme.Icon(icon, 18, AxoTheme.Brush("AxoAccent"));
        mark.Margin = new Thickness(0, 0, 14, 0);
        return AxoTheme.Card(new DockPanel { Children = { buttons, mark, new StackPanel { Spacing = 2, Children = { AxoTheme.Text(title, 14, weight: FontWeight.SemiBold), AxoTheme.Text(note, 12, secondary: true) } } } });
    }

    private static WrapPanel Further()
    {
        var links = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var page in new[] { Strings.WinSpaceTab, Strings.DupTab, Strings.DiskTab, Strings.ProgramsTab, Strings.EmptyTab, Strings.CustomTab })
        {
            var link = new Button { Content = page };
            link.Click += (_, _) => AxoApp.Open(page);
            links.Children.Add(link);
        }
        return links;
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

    private void UpdateButtons()
    {
        var safe = _list.Groups.Where(IsSafe).Sum(g => g.Chosen.Sum(i => i.Size));
        _keep.IsEnabled = _list.Groups.Any(g => g.Selected.Count > 0);
        _free.IsEnabled = _list.Groups.Any(g => IsSafe(g) && g.Selected.Count > 0);
        AxoTheme.SetContent(_free, _free.IsEnabled ? CareText.Format(Strings.CleanFree, CareText.Size(safe)) : Strings.CleanFreeNone, Icons.Trash);
    }

    /// <summary>Seuls les caches sans risque peuvent être supprimés sans passer par la quarantaine.</summary>
    private static bool IsSafe(PickGroup group) => group.Rule?.Risk == Risk.Low;

    private static bool IsSafe(ActionRequest request) => request is { Kind: ActionKind.QuarantineFile, Risk: Risk.Low };

    private static IEnumerable<ActionRequest> Requests(PickGroup group) => group.Chosen.SelectMany(i => i.Targets).Select(path => group.Rule is { } rule
        ? new ActionRequest(rule.Whole ? ActionKind.QuarantineFolder : ActionKind.QuarantineFile, path, null, CareText.Format(Strings.CleanAction, group.Name), rule.Risk, rule.Source)
        : Chosen(path));

    /// <summary>Fichier personnel choisi par l'utilisateur.</summary>
    internal static ActionRequest Chosen(string path) => new(ActionKind.QuarantineChosen, path, null, CareText.Format(Strings.DownAction, Path.GetFileName(path)), Risk.Medium, Strings.ChosenSource);

    /// <param name="free">Supprime aussitôt les caches sans risque. Tout passe d'abord par la quarantaine : une coupure ne perd rien.</param>
    private async Task<string?> CleanAsync(bool free)
    {
        var chosen = _list.Groups.Where(g => g.Selected.Count > 0).ToList();
        _status.Text = Strings.CleanChecking;
        // Aperçu du moteur de sécurité : chaque fichier est contrôlé et son état retenu avant la question.
        var (engine, plan) = await Task.Run(() =>
        {
            var e = CareModule.Platform.CreateUserEngine();
            e.Recover();
            return (e, e.Preview(chosen.SelectMany(Requests)));
        });
        var ready = plan.Items.Where(i => i.Snapshot is not null).ToList();
        if (ready.Count == 0) return plan.Items.FirstOrDefault()?.Refusal ?? Strings.CleanNothing;
        if (!await CareText.AskAsync(this, Question(free, chosen, ready, plan.Items.Count - ready.Count), free ? Strings.QuarPurge : Strings.CleanRun)) return Strings.CleanCancelled;

        var running = chosen.Select(g => g.Rule is { } rule ? ToClose(rule, g.Name) : null).OfType<string>().ToList();
        if (running.Count > 0) return CareText.Format(Strings.CleanClose, string.Join(", ", running)); // rouvert entre-temps
        var progress = new Progress<int>(done => _status.Text = CareText.Format(Strings.CleanProgress, done, plan.Items.Count));
        var results = await Task.Run(() => engine.Execute(plan.Confirm(), progress));
        var kept = results.Where(r => r.State == ActionState.Verified).ToList();
        var freed = new List<JournalEntry>();
        if (free)
        {
            var ids = kept.Where(r => IsSafe(r.Request)).Select(r => r.Id).ToList();
            var purging = new Progress<int>(done => _status.Text = CareText.Format(Strings.FreeRunning, done, ids.Count));
            freed = await Task.Run(() => engine.Purge(ids, purging).Where(r => r.State == ActionState.Purged).ToList());
            var gone = freed.Select(r => r.Id).ToHashSet();
            kept.RemoveAll(r => gone.Contains(r.Id));
        }
        await ScanAsync();
        return Report(freed, kept, [.. results.Where(r => r.State != ActionState.Verified)]);
    }

    private static string Question(bool free, List<PickGroup> chosen, List<PlannedAction> ready, int refused)
    {
        var names = string.Join("\n", chosen.Take(MaxNames).Select(g => "• " + g.Name)) + (chosen.Count > MaxNames ? "\n…" : "");
        var caches = ready.Where(i => free && IsSafe(i.Request)).ToList();
        var others = ready.Except(caches).ToList();
        var parts = new List<string>();
        if (caches.Count > 0) parts.Add(CareText.Format(Strings.CleanFreeConfirm, caches.Count, CareText.Size(caches.Sum(i => i.Snapshot!.Size))));
        if (others.Count > 0) parts.Add(CareText.Format(Strings.CleanConfirm, others.Count, CareText.Size(others.Sum(i => i.Snapshot!.Size))));
        parts.Add(names);
        if (refused > 0) parts.Add(CareText.Format(Strings.CleanRefused, refused));
        return string.Join("\n\n", parts);
    }

    private const int MaxNames = 12, MaxReasons = 3;

    /// <summary>Bilan : place rendue, place encore prise par la quarantaine, puis ce qui est resté et pourquoi.</summary>
    internal static string Report(IReadOnlyCollection<JournalEntry> freed, IReadOnlyCollection<JournalEntry> kept, IReadOnlyCollection<JournalEntry> left)
    {
        var lines = new List<string>();
        if (freed.Count > 0) lines.Add(CareText.Format(Strings.FreeDone, CareText.Size(freed.Sum(r => r.Size)), freed.Count));
        if (kept.Count > 0) lines.Add(CareText.Format(Strings.CleanDone, kept.Count, CareText.Size(kept.Sum(r => r.Size))));
        if (left.Count > 0)
        {
            lines.Add(CareText.Format(Strings.CleanSkipped, left.Count));
            // Le même motif sur mille fichiers ne fait qu'une ligne : le chemin est retiré du message.
            var reasons = left.GroupBy(r => (r.Error ?? "").Replace(r.Request.Target, "…", StringComparison.OrdinalIgnoreCase).TrimEnd('…', ' ', '\u00A0', '\u202F', ':')).OrderByDescending(g => g.Count()).ToList();
            lines.AddRange(reasons.Take(MaxReasons).Select(g => $"• {g.Count()} × {g.Key}"));
        }
        return string.Join("\n", lines);
    }
}
