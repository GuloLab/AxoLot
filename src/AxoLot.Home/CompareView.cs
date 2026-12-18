using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <param name="Delta">« 4,2 s de moins », ou null sans mesure des deux côtés.</param>
/// <param name="Basis">D'où viennent les chiffres.</param>
public sealed record CompareLine(string Icon, string Title, string Before, string After, string? Delta, string Basis);

/// <summary>Avant/après : les mesures de part et d'autre d'un changement, jamais une estimation.</summary>
public sealed class CompareView : ActionView
{
    private static readonly int[] Days = [3, 7, 14];
    private static string? _wanted;

    private readonly ComboBox _change = new() { MinWidth = 320, MaxWidth = 620 };
    private readonly ComboBox _span = new() { ItemsSource = Days.Select(d => CareText.Format(Strings.CompareDays, d)).ToArray(), SelectedIndex = 1, MinWidth = 170 };
    private List<PcEvent> _changes = [];
    private FactSheet? _facts;
    private bool _filling;

    public CompareView() : this(AxoTheme.Button(Strings.CompareReadBoots, Icons.Shield)) { }

    private CompareView(Button admin) : base(Strings.CompareTitle, Strings.CompareIntro, admin)
    {
        admin.IsVisible = HomeModule.Platform.AdminReports is not null;
        admin.Click += (_, _) => Run(async () => CareText.Format(Strings.CompareBootsRead, (await Facts.ReadReportsAsync()).Boots));
        AutomationProperties.SetName(_change, Strings.CompareChange);
        AutomationProperties.SetName(_span, Strings.CompareSpan);
        _change.SelectionChanged += (_, _) => { if (!_filling) Run(); };
        _span.SelectionChanged += (_, _) => Run();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(0, 0, 0, 12), Children = { _change, _span } };
        SetDock(filters, Dock.Top);
        Children.Add(filters);
        Children.Add(AxoTheme.Scroll(List));
    }

    internal static void Show(PcEvent change)
    {
        _wanted = change.Key;
        AxoApp.Open(Strings.CompareTab);
    }

    protected override async Task LoadAsync()
    {
        var facts = await Task.Run(() => Facts.Read());
        if (facts != _facts || _wanted is not null)
        {
            var keep = _wanted ?? (_change.SelectedIndex >= 0 ? _changes[_change.SelectedIndex].Key : null);
            (_facts, _wanted, _filling) = (facts, null, true);
            _changes = [.. facts.Events.Where(e => e.IsChange).Take(200)];
            if (keep is not null && _changes.All(c => c.Key != keep)) _changes.AddRange(facts.Events.Where(c => c.IsChange && c.Key == keep));
            _change.ItemsSource = _changes.Select(c => $"{FactText.When(c)} · {FactText.Title(c)}").ToArray();
            _change.SelectedIndex = _changes.Count == 0 ? -1 : Math.Max(0, _changes.FindIndex(c => c.Key == keep));
            _filling = false;
        }
        List.Children.Clear();
        if (_change.SelectedIndex < 0)
        {
            List.Children.Add(AxoTheme.Empty(Icons.History, Strings.TimelineEmpty, CareText.Os("TimelineEmptyText")));
            return;
        }
        var change = _changes[_change.SelectedIndex];
        var span = TimeSpan.FromDays(Days[Math.Max(0, _span.SelectedIndex)]);
        var lines = await Task.Run(() => Measure(facts, change.Time, span));
        var others = facts.Events.Count(e => e.IsChange && e.Key != change.Key && e.Time >= change.Time - span && e.Time <= change.Time + span);
        List.Children.Add(Row(Icons.Info, "AxoPulseCyan", FactText.Title(change), CareText.Format(Strings.CompareOthers, others)));
        foreach (var line in lines)
        {
            var color = line.Delta is null ? "AxoTextSecondary" : "AxoAccent";
            List.Children.Add(Row(line.Icon, color, line.Title, $"{CareText.Format(Strings.CompareValues, line.Before, line.After)}\n{line.Basis}",
                AxoTheme.Badge(line.Delta ?? Strings.CompareNothing, color)));
        }
    }

    internal static List<CompareLine> Measure(FactSheet facts, DateTimeOffset at, TimeSpan span)
    {
        static string Seconds(double ms) => CareText.Format(Strings.CompareSeconds, ms / 1000);
        static string Degrees(double c) => SensorText.Value(SensorUnit.Temperature, (float)c);

        var boots = BeforeAfter.Compare(facts.Measures.Where(m => m.Kind == EventKind.Boot), at, span);
        var lines = new List<CompareLine> { Line(Icons.Startup, Strings.CompareBoot, boots, Seconds, CareText.Format(CareText.Os("CompareBootBasis"), boots.BeforeCount, boots.AfterCount)) };
        foreach (var drive in facts.Measures.Where(m => m.Kind == EventKind.Space).GroupBy(m => m.Title).OrderBy(g => g.Key))
            lines.Add(Line(Icons.Disk, CareText.Format(Strings.CompareSpace, drive.Key), BeforeAfter.Nearest(drive, at, span), v => CareText.Size((long)v), Strings.CompareSpaceBasis));

        var series = SensorArchive.Minutes(HomeModule.UserData, at - span, at + span, CrashView.Wanted);
        var measured = false;
        foreach (var temperature in series.Where(s => s.Unit == SensorUnit.Temperature))
        {
            // Un disque n'a pas de charge comparable : seuls le processeur et les cartes graphiques en ont une.
            if (series.Find(s => s.Unit == SensorUnit.Load && s.Hardware == temperature.Hardware) is not { } load) continue;
            measured = true;
            foreach (var ((from, to), result) in BeforeAfter.Temperatures(temperature.Points, load.Points, at, span))
                lines.Add(Line(Icons.Temperature, CareText.Format(Strings.CompareTemperature, SensorText.Name(temperature.Hardware), from, Math.Min(to, 100)), result, Degrees,
                    CareText.Format(Strings.CompareTemperatureBasis, result.BeforeCount, result.AfterCount, BeforeAfter.EnoughMinutes)));
        }
        if (!measured) lines.Add(new(Icons.Temperature, Strings.CompareNoTemperature, Strings.Unavailable, Strings.Unavailable, null, Strings.CompareNoTemperatureText));
        return lines;
    }

    internal static CompareLine Line(string icon, string title, Comparison c, Func<double, string> show, string basis)
    {
        string? delta = null;
        if (c is { Before: { } before, After: { } after })
            // « 0 de plus » n'apprend rien : sous la précision affichée, c'est identique.
            delta = show(before) == show(after) ? Strings.CompareSame : CareText.Format(after > before ? Strings.CompareMore : Strings.CompareLess, show(Math.Abs(after - before)));
        return new(icon, title, c.Before is { } b ? show(b) : Strings.Unavailable, c.After is { } a ? show(a) : Strings.Unavailable, delta, basis);
    }
}
