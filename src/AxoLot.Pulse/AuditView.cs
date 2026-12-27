using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Réglages d'alimentation, mesure au repos et dernière session, avec une preuve par constat. Ne modifie rien.</summary>
public sealed class AuditView : DockPanel
{
    private readonly PulseHost _host;
    private readonly PulseMonitor _monitor;
    private readonly TextBlock _state = AxoTheme.Text("", 14, weight: FontWeight.SemiBold);
    private readonly StackPanel _settings = new() { Spacing = 12 }, _findings = new() { Spacing = 14 };
    private object? _shown;

    public AuditView(PulseHost host)
    {
        (_host, _monitor) = (host, host.Monitor);
        AutomationProperties.SetLiveSetting(_state, AutomationLiveSetting.Polite);
        var header = host.Header(new ScreenTitle(Strings.AuditTab, Strings.AuditMotto), RestAudit.Button(_monitor, host.Rest, accent: true), SessionsCard.Record(_monitor, _ => Refresh()));
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(AxoTheme.Scroll(new StackPanel
        {
            Spacing = 14,
            Children =
            {
                _state, _findings, AxoTheme.Card(_settings),
                AxoTheme.Text(SensorText.Format(Strings.AuditNote, Audit.HighMinimum, Audit.LowPreference, Audit.Calm, Audit.WarmAtRest), 12, secondary: true),
            },
        }));
        _monitor.Updated += () => { if (IsEffectivelyVisible) Refresh(); };
        host.Rest.Changed += () => { if (IsEffectivelyVisible) Refresh(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host.Start(this);
        Refresh();
    }

    private void Refresh()
    {
        var rest = _host.Rest;
        _state.Text = rest.Running ? Strings.AuditRunning : rest.Problem ?? (rest.Result is null ? Strings.AuditHint : SensorText.Format(Strings.AuditDone, rest.Result.Session.End.LocalDateTime));

        // Relu à chaque relevé : un réglage changé dans Windows apparaît sans rouvrir l'écran. Les contrôles ne sont recréés que si quelque chose a changé.
        var power = _monitor.Platform.Power!.Read();
        var rows = Rows(power);
        var session = _monitor.Settings.Sessions.FirstOrDefault();
        var shown = (string.Join('|', rows.SelectMany(r => r)), rest.Result, session?.Start);
        if (shown.Equals(_shown)) return;
        _shown = shown;

        _settings.Children.Clear();
        _settings.Children.Add(AxoTheme.Heading(Strings.AuditSettings));
        _settings.Children.Add(Table(rows));
        var change = AxoTheme.Button(Strings.PowerOpen, Icons.Power);
        change.HorizontalAlignment = HorizontalAlignment.Left;
        change.Click += (_, _) => AxoApp.Open(Strings.PowerTab);
        _settings.Children.Add(change);
        var settings = Audit.Settings(power);
        var now = rest.Result is { } result ? settings.Concat(Audit.AtRest(result, settings.TrueForAll(f => f.State >= CheckState.Unavailable))) : settings;
        _findings.Children.Clear();
        Add(now, null);
        if (session is not null) Add(Audit.InUse(session), SensorText.Format(Strings.AuditSession, session.Start.LocalDateTime));
    }

    private void Add(IEnumerable<Finding> findings, string? title)
    {
        var sorted = findings.OrderBy(f => f.State).ToList();
        if (title is not null) _findings.Children.Add(AxoTheme.Heading(title));
        void Group(string name, List<Finding> group)
        {
            if (group.Count > 0) _findings.Children.Add(AxoTheme.Card(new StackPanel { Spacing = 14, Children = { AxoTheme.Heading(name), List(group) } }));
        }
        Group(Strings.AuditFound, sorted.FindAll(f => f.State < CheckState.Unavailable));
        Group(Strings.HomeUnknown, sorted.FindAll(f => f.State == CheckState.Unavailable));
        if (sorted.FindAll(f => f.State == CheckState.Ok) is { Count: > 0 } fine)
            _findings.Children.Add(new Expander { Header = SensorText.Format(Strings.HomeFine, fine.Count), HorizontalAlignment = HorizontalAlignment.Stretch, Content = List(fine) });
    }

    private static StackPanel List(List<Finding> findings)
    {
        var list = new StackPanel { Spacing = 16 };
        foreach (var finding in findings)
        {
            var (icon, color, state) = AxoTheme.Look(finding.State);
            var tile = AxoTheme.IconTile(icon, color, 36);
            (tile.Margin, tile.VerticalAlignment) = (new Thickness(0, 0, 14, 0), VerticalAlignment.Top);
            var text = new StackPanel { Spacing = 4, Children = { AxoTheme.Text(state is null ? finding.Title : $"{state} · {finding.Title}", 14, weight: FontWeight.SemiBold), AxoTheme.Text(finding.Proof, 13) } };
            if (finding.Why is { } why) text.Children.Add(AxoTheme.Text(why, 13, secondary: true));
            var foot = new WrapPanel { ItemSpacing = 12 };
            if (finding.Trust is { } trust) foot.Children.Add(AxoTheme.Badge(Strings.ResourceManager.GetString("Trust" + trust)!));
            if (finding.Source is { } source)
            {
                var open = AxoTheme.OpenButton(Strings.AuditSource, source);
                open.Classes.Add("link");
                AutomationProperties.SetName(open, $"{Strings.AuditSource}{Strings.Colon}{finding.Title}");
                ToolTip.SetTip(open, source);
                foot.Children.Add(open);
            }
            if (foot.Children.Count > 0) text.Children.Add(foot);
            list.Children.Add(new DockPanel { Children = { tile, text } });
        }
        return list;
    }

    /// <summary>Libellé, valeur sur secteur, valeur sur batterie. Sans batterie, la dernière colonne n'existe pas.</summary>
    private static List<string[]> Rows(PowerState? power)
    {
        if (power is null) return [[Strings.AuditPlan, Strings.Unavailable]];
        var sides = Audit.Sides(power).ToList();
        string[] Row(string name, Func<PowerSide, string> show) => [name, .. sides.Select(s => show(s.Side))];
        string[] Same(string name, string value) => [name, .. sides.Select(_ => value)];
        return
        [
            ["", .. sides.Select(s => s.Name)],
            Same(Strings.AuditPlan, power.Plan),
            Row(Strings.AuditMode, s => Audit.Show(s.Mode) + (power.ModeApplies ? "" : Strings.AuditNoEffect)),
            Row(Strings.AuditPreference, s => Audit.Show(s.Preference)),
            Row(Strings.AuditMinimum, s => Audit.Show(s.Minimum)),
            Row(Strings.AuditMaximum, s => Audit.Show(s.Maximum)),
            Row(Strings.AuditBoost, s => Audit.ShowBoost(s.Boost)),
            Row(Strings.AuditSaving, s => Audit.Saving(power, s) switch { true => Strings.AuditOn, false => Strings.AuditOff, null => Strings.Unavailable }),
        ];
    }

    private static Grid Table(List<string[]> rows)
    {
        var table = new Grid { ColumnDefinitions = new(string.Join(',', rows[^1].Select((_, i) => i == 0 ? "1.4*" : "*"))), RowSpacing = 8, ColumnSpacing = 12 };
        for (var row = 0; row < rows.Count; row++)
        {
            table.RowDefinitions.Add(new(GridLength.Auto));
            for (var column = 0; column < rows[row].Length; column++)
            {
                var cell = AxoTheme.Text(rows[row][column], 13, secondary: column == 0 || rows[row][0].Length == 0);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                table.Children.Add(cell);
            }
        }
        return table;
    }
}
