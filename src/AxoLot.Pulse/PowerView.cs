using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;
using Microsoft.Data.Sqlite;

namespace AxoLot.Pulse;

/// <summary>Objectif, réglages proposés, application par le moteur de sécurité, retour à l'origine et bilan mesuré.</summary>
public sealed class PowerView : DockPanel
{
    private readonly PulseHost _host;
    private readonly PowerControl _power;
    private readonly TextBlock _state = AxoTheme.Text(Strings.PowerIntro, 14, weight: FontWeight.SemiBold);
    private readonly Button _apply = AxoTheme.Button(Strings.PowerApply, Icons.Ok, accent: true);
    private readonly StackPanel _marks = new() { Spacing = 12 }, _outcome = new() { Spacing = 12 };
    private readonly Border _whole = new();
    private readonly AutoGrid _sides = new(420);
    private readonly PowerGoal?[] _goals = [null, null];
    private SafetyEngine? _engine;
    private DateTimeOffset? _changed;

    private sealed record Content(SafetyEngine Engine, PowerChoices? Choices, string? Throttling, List<PowerMark> Marks, DateTimeOffset? Changed);

    public PowerView(PulseHost host)
    {
        (_host, _power) = (host, host.Monitor.Platform.Power!);
        AutomationProperties.SetLiveSetting(_state, AutomationLiveSetting.Polite);
        _apply.Click += (_, _) => Run(() => ApplyAsync([.. Chosen]));
        var header = host.Header(new ScreenTitle(Strings.PowerTab, Strings.PowerMotto), _apply, RestAudit.Button(host.Monitor, host.Rest, accent: false));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(AxoTheme.Scroll(new StackPanel
        {
            Spacing = 14,
            Children =
            {
                _state, _sides, _whole, AxoTheme.Card(_marks), AxoTheme.Card(_outcome),
                AxoTheme.Text(SensorText.Format(Strings.PowerNote, Outcome.SameLoad, Outcome.Degrees, Outcome.Percent), 12, secondary: true),
            },
        }));
        host.Rest.Changed += () => { if (IsEffectivelyVisible) ShowOutcome(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host.Start(this);
        Run();
    }

    /// <summary>Exécute une opération, bloque l'écran pendant ce temps, puis relit l'état réel.</summary>
    private async void Run(Func<Task<string?>>? operation = null)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        string? message = null;
        try { message = operation is null ? null : await operation(); }
        catch (Exception e) when (IsExpected(e)) { message = e.Message; }
        try
        {
            var loaded = await Task.Run(Load);
            (_engine, _changed) = (loaded.Engine, loaded.Changed);
            Show(loaded);
        }
        catch (Exception e) when (IsExpected(e)) { message ??= e.Message; }
        _state.Text = message ?? Strings.PowerIntro;
        IsEnabled = true;
        if (message is not null) _state.BringIntoView(); // le bouton de retour est au bas de l'écran, le résultat en haut
    }

    private Content Load()
    {
        var engine = _engine;
        if (engine is null)
        {
            engine = _power.CreateEngine();
            // Après un arrêt brutal, aligne le journal sur l'état réel. Ne modifie rien.
            try { engine.Recover(); }
            catch (SafetyException) { } // une autre fenêtre travaille : ses actions en cours ne sont pas interrompues
        }
        // Deux journaux, mais jamais la même cible dans les deux.
        List<JournalEntry> entries = [.. engine.Journal.OfKind(ActionKind.SetPowerSetting), .. _power.AdminJournal()?.OfKind(ActionKind.SetPowerSetting) ?? []];
        return new(engine, _power.Choices(), _power.Current(PowerTarget.Throttling.ToString()), PowerMark.Read(entries, _power.Current),
            entries.Where(e => e.State == ActionState.Verified).Max(e => (DateTimeOffset?)e.CreatedAt));
    }

    private void Show(Content loaded)
    {
        _whole.Child = new PowerWholeCard(loaded.Throttling, Update);
        _sides.Children.Clear();
        if (loaded.Choices is not { } choices) _sides.Children.Add(AxoTheme.Card(AxoTheme.Text(Strings.PowerUnreadable)));
        else
            foreach (var battery in choices.Battery is null ? new[] { false } : [false, true])
            {
                var index = battery ? 1 : 0;
                var card = new PowerSideCard(choices, battery, _goals[index]);
                card.Changed += () => { _goals[index] = card.Goal; Suggest(); };
                _sides.Children.Add(card);
            }
        Suggest();

        _marks.Children.Clear();
        ((Control)_marks.Parent!).IsVisible = loaded.Marks.Count > 0;
        if (loaded.Marks.Count > 0)
        {
            _marks.Children.Add(AxoTheme.Heading(Strings.PowerMarks));
            foreach (var mark in loaded.Marks) _marks.Children.Add(Line(mark));
            var back = loaded.Marks.Where(m => m.Current is not null && m.Current != m.Origin).Select(m => new PowerChange(PowerTarget.Parse(m.Request.Target)!, m.Current!, m.Origin)).ToList();
            var restore = AxoTheme.Button(Strings.PowerRestore, Icons.Undo);
            (restore.HorizontalAlignment, restore.IsEnabled) = (HorizontalAlignment.Left, back.Count > 0); // plan supprimé, ou valeur déjà revenue : rien à rendre
            // Par un nouveau plan d'actions et non par l'annulation du journal, qui refuse une valeur changée depuis.
            restore.Click += (_, _) => Run(() => ApplyAsync(back));
            _marks.Children.Add(restore);
        }
        ShowOutcome();
    }

    private IEnumerable<PowerChange> Chosen => _sides.Children.OfType<PowerSideCard>().SelectMany(c => c.Chosen).Concat(((PowerWholeCard)_whole.Child!).Chosen);

    private void Suggest()
    {
        ((PowerWholeCard)_whole.Child!).Suggest(_goals.Any(Goals.Saves));
        Update();
    }

    private void Update()
    {
        _apply.IsEnabled = Chosen.Any();
        // « La cause est ailleurs » serait faux si un changement est prévu pour tout le PC.
        var whole = ((PowerWholeCard)_whole.Child!).Chosen.Any();
        foreach (var card in _sides.Children.OfType<PowerSideCard>()) card.Nothing.Text = whole ? Strings.PowerNothingHere : Strings.PowerNothing;
    }

    private static DockPanel Line(PowerMark mark)
    {
        var target = PowerTarget.Parse(mark.Request.Target)!;
        string Value(string? value) => Goals.Show(target.Setting, value);
        var (icon, color, _) = AxoTheme.Look(mark.Drifted ? CheckState.Warning : CheckState.Ok);
        var tile = AxoTheme.IconTile(icon, color, 32);
        tile.Margin = new Thickness(0, 0, 12, 0);
        var title = $"{Goals.Side(target)} · {Goals.Name(target.Setting)}{Strings.Colon}{Value(mark.Current)}";
        return new()
        {
            Children =
            {
                tile, new StackPanel
                {
                    Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children =
                    {
                        AxoTheme.Text(title, 13),
                        AxoTheme.Text(mark.Drifted ? SensorText.Format(Strings.PowerDrift, Value(mark.Set), Value(mark.Origin)) : SensorText.Format(Strings.PowerOrigin, Value(mark.Origin)), 12, secondary: true),
                    },
                },
            },
        };
    }

    private async Task<string?> ApplyAsync(List<PowerChange> changes)
    {
        if (changes.Count == 0) return Strings.AlreadyDone;
        var engine = _engine!;
        // Refuse une valeur qui a changé depuis l'affichage : l'accord porte sur ce qui a été montré.
        static Plan Preview(Func<IEnumerable<ActionRequest>, Plan> preview, IEnumerable<PowerChange> part) => preview(part.Select(c => c.Request)).Expecting([.. part.Select(c => c.Current)]);
        var parts = changes.ToLookup(c => c.Target.Setting == PowerSetting.Throttling);
        var (plan, admin) = await Task.Run(() => (Preview(engine.Preview, parts[false]), Preview(_power.PreviewAdmin, parts[true])));
        List<PlannedAction> items = [.. plan.Items, .. admin.Items];
        string Refused() => string.Concat(items.Where(i => i.Refusal is not null).Select(i => $"\n• {i.Request.Description}{Strings.Colon}{i.Refusal}"));
        var ready = items.FindAll(i => i.Refusal is null);
        if (ready.Count == 0) return Strings.ActionRefused + Refused();
        var question = Strings.PowerConfirm + string.Concat(ready.Select(i => "\n• " + i.Request.Description)) + "\n\n"
            + SensorText.Format(Strings.ActionFacts, Strings.RiskLow, Strings.ReversibilityFull, string.Join("\n", ready.Select(i => i.Request.Source).Distinct()))
            + (Refused() is { Length: > 0 } refused ? "\n\n" + Strings.ActionRefused + refused : "");
        if (TopLevel.GetTopLevel(this) is not Window window || !await ConfirmDialog.AskAsync(window, question, Strings.PowerApply)) return null;

        if (engine.Simulated()) return SafetyEngine.SimulationNotice(ready.Count);
        // Les droits admin d'abord : s'ils sont refusés, rien n'a encore changé.
        List<JournalEntry> results = admin.Items.Any(i => i.Refusal is null) ? [.. await _power.ExecuteAdmin(admin, null)] : [];
        results.AddRange(await Task.Run(() => engine.Execute(plan.Confirm())));
        var failed = results.Where(r => r.State != ActionState.Verified).ToList();
        return failed.Count == 0 ? SensorText.Format(Strings.PowerDone, results.Count)
            : SensorText.Format(Strings.ResultPartial, results.Count - failed.Count, failed.Count) + string.Concat(failed.Select(f => $"\n• {f.Request.Description}{Strings.Colon}{f.Error}"));
    }

    private void ShowOutcome()
    {
        _outcome.Children.Clear();
        _outcome.Children.Add(AxoTheme.Heading(Strings.PowerOutcome));
        if (_changed is not { } at)
        {
            _outcome.Children.Add(AxoTheme.Text(Strings.PowerOutcomeHint, 13, secondary: true));
            return;
        }
        var settings = _host.Monitor.Settings;
        _outcome.Children.Add(AxoTheme.Text(SensorText.Format(Strings.PowerChangedAt, at.LocalDateTime), 13, secondary: true));
        Compare(Strings.PowerAtRest, settings.RestSessions, required: true);
        Compare(Strings.PowerInUse, settings.Sessions, required: false);

        void Compare(string title, List<Session> sessions, bool required)
        {
            // Les plus récentes d'abord : dernière mesure finie avant le changement, dernière commencée après.
            var (before, after) = (sessions.Find(s => s.End < at), sessions.Find(s => s.Start > at));
            if (before is null || after is null)
            {
                if (required) _outcome.Children.Add(AxoTheme.Text(before is null ? Strings.PowerNoBefore : Strings.PowerNoAfter, 13));
                return;
            }
            var result = Outcome.Compare(before, after);
            var (icon, color, _) = AxoTheme.Look(result.Verdict switch { Verdict.Better => CheckState.Ok, Verdict.Worse => CheckState.Warning, _ => CheckState.Unavailable });
            var tile = AxoTheme.IconTile(icon, color, 32);
            (tile.Margin, tile.VerticalAlignment) = (new Thickness(0, 0, 12, 0), VerticalAlignment.Top);
            var text = new StackPanel
            {
                Spacing = 4, Children =
                {
                    AxoTheme.Text($"{title}{Strings.Colon}{Strings.ResourceManager.GetString("PowerVerdict" + result.Verdict)}", 14, weight: FontWeight.SemiBold), AxoTheme.Text(result.Reason, 13),
                },
            };
            foreach (var row in result.Rows) text.Children.Add(AxoTheme.Text($"{row[0]}{Strings.Colon}{row[1]} → {row[2]}", 12, secondary: true));
            _outcome.Children.Add(new DockPanel { Children = { tile, text } });
        }
    }

    private static bool IsExpected(Exception e) => e is SafetyException or IOException or UnauthorizedAccessException or System.Security.SecurityException or Win32Exception or SqliteException;
}

/// <summary>Freinage des programmes en arrière-plan : un seul réglage pour tout le PC, donc une seule carte.</summary>
internal sealed class PowerWholeCard : Border
{
    private readonly string? _current;
    private readonly ToggleSwitch? _toggle;
    private bool _suggested;

    public PowerWholeCard(string? current, Action changed)
    {
        _current = current;
        var name = AxoTheme.Text(Goals.Name(PowerSetting.Throttling), 13);
        name.VerticalAlignment = VerticalAlignment.Center;
        TextBlock change = AxoTheme.Text("", 13, weight: FontWeight.SemiBold), why = AxoTheme.Text("", 12, secondary: true);
        if (current is not null)
        {
            _toggle = new() { IsChecked = current != PowerTarget.TurnedOff };
            AutomationProperties.SetName(_toggle, name.Text!);
            _toggle.IsCheckedChanged += (_, _) => { Show(); changed(); };
        }
        Control value = _toggle ?? (Control)AxoTheme.Text(Strings.Unavailable, 13);
        Grid.SetColumn(value, 1);
        Child = AxoTheme.Card(new StackPanel
        {
            Spacing = 10,
            Children = { AxoTheme.Heading(Strings.PowerWholePc), new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Children = { name, value } }, change, why, AxoTheme.Text(Strings.PowerThrottlingNote, 12, secondary: true) },
        });
        Show();

        void Show()
        {
            var chosen = Chosen.FirstOrDefault();
            (change.IsVisible, change.Text) = (why.IsVisible, why.Text) = (chosen is not null, "");
            if (chosen is not null) (change.Text, why.Text) = (chosen.Title, chosen.Why);
        }
    }

    public IEnumerable<PowerChange> Chosen => _toggle is null || _toggle.IsChecked == (_current != PowerTarget.TurnedOff) ? []
        : [new(PowerTarget.Throttling, _current!, _toggle.IsChecked == true ? PowerTarget.NotSet : PowerTarget.TurnedOff)];

    /// <summary>Un objectif d'économie propose de rendre le freinage à Windows. L'utilisateur garde le dernier mot : un choix fait ensuite n'est pas repris.</summary>
    public void Suggest(bool saving)
    {
        if (saving == _suggested) return;
        _suggested = saving;
        if (_toggle is not null && _current == PowerTarget.TurnedOff) _toggle.IsChecked = saving;
    }
}

/// <summary>Objectif et réglages proposés pour une source d'énergie. Chaque ligne se décoche.</summary>
internal sealed class PowerSideCard : Border
{
    private readonly PowerChoices _choices;
    private readonly bool _battery;
    private readonly ComboBox _goal;
    private readonly StackPanel _editor = new() { Spacing = 10 }, _lines = new() { Spacing = 10 };
    private List<(CheckBox Box, PowerChange Change)> _changes = [];

    public PowerSideCard(PowerChoices choices, bool battery, PowerGoal? goal)
    {
        (_choices, _battery) = (choices, battery);
        var title = battery ? Strings.AuditBattery : Strings.AuditMains;
        _goal = new()
        {
            ItemsSource = Enum.GetNames<PowerGoal>().Select(g => Strings.ResourceManager.GetString("PowerGoal" + g)).ToArray(),
            PlaceholderText = Strings.PowerChoose, HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = goal is { } chosen ? (int)chosen : -1,
        };
        AutomationProperties.SetName(_goal, $"{Strings.PowerChoose}{Strings.Colon}{title}");
        _goal.SelectionChanged += (_, _) => Show();
        var content = new StackPanel { Spacing = 12, Children = { AxoTheme.Heading(title), _goal } };
        if (!choices.State.ModeApplies) content.Children.Add(AxoTheme.Text(SensorText.Format(Strings.PowerNoMode, choices.State.Plan), 12, secondary: true));
        else if (!Goals.CanSetMode(choices, battery))
        {
            // Avant Windows 11, aucune fonction documentée ne change ce mode : https://learn.microsoft.com/windows/apps/develop/launch/launch-settings
            var open = AxoTheme.OpenButton(Strings.PowerOpenSettings, "ms-settings:powersleep");
            open.Classes.Add("link");
            AutomationProperties.SetName(open, $"{Strings.PowerOpenSettings}{Strings.Colon}{title}");
            content.Children.Add(AxoTheme.Text(Strings.PowerModeManual, 12, secondary: true));
            content.Children.Add(open);
        }
        content.Children.Add(_editor);
        content.Children.Add(_lines);
        Child = AxoTheme.Card(content);
        Show();
    }

    public event Action? Changed;

    /// <summary>Montré quand un objectif ne demande aucun changement.</summary>
    public TextBlock Nothing { get; } = AxoTheme.Text("", 13);

    public PowerGoal? Goal => _goal.SelectedIndex < 0 ? null : (PowerGoal)_goal.SelectedIndex;

    public IEnumerable<PowerChange> Chosen => _changes.Where(c => c.Box.IsChecked == true).Select(c => c.Change);

    private void Show()
    {
        _editor.Children.Clear();
        if (Goal is null) Propose([]);
        else if (Goal == PowerGoal.Custom) Edit();
        else Propose(Goals.Propose(_choices, _battery, Goal.Value));
    }

    private void Propose(List<PowerChange> changes)
    {
        _lines.Children.Clear();
        _changes = [.. changes.Select(change =>
        {
            var box = new CheckBox
            {
                IsChecked = true, HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel { Spacing = 2, Children = { AxoTheme.Text(change.Title, 13, weight: FontWeight.SemiBold), AxoTheme.Text(change.Why, 12, secondary: true) } },
            };
            AutomationProperties.SetName(box, $"{change.Side} · {change.Title}");
            box.IsCheckedChanged += (_, _) => Changed?.Invoke();
            return (box, change);
        })];
        _lines.Children.AddRange(_changes.Select(c => c.Box));
        if (Goal is not null && changes.Count == 0) _lines.Children.Add(Nothing);
        Changed?.Invoke();
    }

    /// <summary>Chaque valeur dans ses bornes. Un réglage illisible n'a pas de commande, et un réglage fixé par le mode choisi la perd.</summary>
    private void Edit()
    {
        var options = _battery ? _choices.Battery! : _choices.Mains;
        var mode = (_battery ? _choices.State.Battery! : _choices.State.Mains).Mode;
        var wanted = new Dictionary<PowerSetting, int[]>(options.Plan);
        var fields = new List<(Control Field, PowerSetting Setting)>();
        void Refresh()
        {
            foreach (var (field, setting) in fields) field.IsEnabled = !Goals.Overridden(_choices, _battery, mode, setting);
            Propose(Goals.Changes(_choices, _battery, mode, wanted));
        }

        void Field(PowerSetting setting, Control? control)
        {
            var label = AxoTheme.Text(Goals.Name(setting), 13, secondary: true);
            label.VerticalAlignment = VerticalAlignment.Center;
            var right = control ?? AxoTheme.Text(Strings.Unavailable, 13);
            AutomationProperties.SetName(right, $"{Goals.Name(setting)}{Strings.Colon}{(_battery ? Strings.AuditBattery : Strings.AuditMains)}");
            Grid.SetColumn(right, 1);
            _editor.Children.Add(new Grid { ColumnDefinitions = new("*,190"), ColumnSpacing = 12, Children = { label, right } });
            if (control is not null) fields.Add((control, setting));
        }

        if (Goals.CanSetMode(_choices, _battery))
        {
            PowerMode[] modes = [PowerMode.Efficiency, PowerMode.Balanced, PowerMode.BestPerformance];
            var box = new ComboBox { ItemsSource = modes.Select(Audit.Show).ToArray(), SelectedIndex = Array.IndexOf(modes, mode), HorizontalAlignment = HorizontalAlignment.Stretch };
            box.SelectionChanged += (_, _) => { mode = modes[Math.Max(0, box.SelectedIndex)]; Refresh(); };
            Field(PowerSetting.Mode, box);
            fields.Clear(); // le mode lui-même reste toujours modifiable
        }
        foreach (var (setting, low) in new[] { (PowerSetting.Preference, 0), (PowerSetting.Minimum, 0), (PowerSetting.Maximum, Goals.LowestMaximum) })
            Field(setting, options.Plan.TryGetValue(setting, out var values) ? Number(setting, values, low) : null);
        var boost = options.Plan.GetValueOrDefault(PowerSetting.Boost);
        var toggle = boost is null ? null : new ToggleSwitch { IsChecked = boost[0] != 0 };
        if (toggle is not null)
            toggle.IsCheckedChanged += (_, _) =>
            {
                // Rendu : la valeur trouvée, sinon celle de Windows. Entre elles, Microsoft ne voit pas de différence sur un processeur récent.
                wanted[PowerSetting.Boost] = toggle.IsChecked != true ? [0] : boost![0] != 0 ? boost : options.Default.GetValueOrDefault(PowerSetting.Boost, [1]);
                Refresh();
            };
        Field(PowerSetting.Boost, toggle);
        _editor.Children.Add(AxoTheme.Text(Strings.PowerCustomNote, 12, secondary: true));
        Refresh();

        NumericUpDown Number(PowerSetting setting, int[] values, int low)
        {
            // Deux sortes de cœurs peuvent avoir deux valeurs : elles sont gardées tant que la case n'est pas modifiée, puis reçoivent la même.
            var box = new NumericUpDown { Minimum = Math.Min(low, values.Max()), Maximum = 100, Increment = 5, Value = values.Max(), FormatString = "0", ClipValueToMinMax = true };
            box.TemplateApplied += (_, e) => { if (e.NameScope.Find<TextBox>("PART_TextBox") is { } text) AutomationProperties.SetName(text, AutomationProperties.GetName(box)); };
            box.ValueChanged += (_, _) =>
            {
                wanted[setting] = box.Value is { } value ? [.. values.Select(_ => (int)value)] : values;
                // Un minimum au-dessus du maximum n'a pas de sens : le maximum l'emporte.
                if (wanted.TryGetValue(PowerSetting.Maximum, out var top) && wanted.TryGetValue(PowerSetting.Minimum, out var bottom)) wanted[PowerSetting.Minimum] = [.. bottom.Zip(top, Math.Min)];
                Refresh();
            };
            return box;
        }
    }
}
