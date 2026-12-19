using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Traducteur de pannes : ce qui s'est passé, les preuves, la confiance, puis quoi essayer.</summary>
public sealed class CrashView : ActionView
{
    private const int MaxCrashes = 10;
    private static string? _wanted;

    private readonly PulseHost _pulse;

    public CrashView(PulseHost pulse) : this(pulse, AxoTheme.Button(Strings.CrashReadReports, Icons.Shield, accent: true)) { }

    private CrashView(PulseHost pulse, Button admin) : base(new ScreenTitle(Strings.CrashTab, Strings.CrashTitle), Strings.CrashIntro, admin)
    {
        _pulse = pulse;
        admin.IsVisible = HomeModule.Platform.AdminReports is not null;
        admin.Click += (_, _) => Run(async () =>
        {
            var (dumps, boots) = await Facts.ReadReportsAsync();
            return CareText.Format(Strings.CrashReportsRead, dumps, boots);
        });
        Children.Add(AxoTheme.Scroll(List));
    }

    /// <summary>Ouvre la page sur une panne choisie ailleurs.</summary>
    internal static void Show(PcEvent crash)
    {
        _wanted = crash.Key;
        AxoApp.Open(Strings.CrashTab);
    }

    protected override async Task LoadAsync()
    {
        _pulse.Start(this);
        var wanted = _wanted;
        _wanted = null;
        var (facts, stories, boxes) = await Task.Run(() =>
        {
            var facts = Facts.Read();
            var crashes = facts.Crashes.ToList();
            var shown = crashes.Take(MaxCrashes).ToList();
            if (wanted is not null && shown.All(c => c.Key != wanted)) shown.InsertRange(0, crashes.Where(c => c.Key == wanted));
            var stories = shown.Select(facts.Explain).ToList();
            return (facts, stories, stories.ToDictionary(s => s.Crash.Key, s => BlackBox(s.Crash)));
        });
        List.Children.Clear();
        if (!_pulse.Monitor.Settings.BlackBox)
        {
            var on = new Button { Content = Strings.BlackBoxOn };
            on.Click += (_, _) => { _pulse.Monitor.Change(s => s.BlackBox = true); Run(); };
            List.Children.Add(Row(Icons.Archive, "AxoPulseCyan", Strings.BlackBoxOffTitle, Strings.SettingsBlackBoxText, on));
        }
        var total = facts.Crashes.Count();
        if (total == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.CrashNone, CareText.Os("CrashNoneText")));
        else List.Children.Add(Section(CareText.Format(Strings.CrashCount, total)));
        if (total > MaxCrashes) List.Children.Add(AxoTheme.Text(CareText.Format(Strings.CrashLimit, MaxCrashes), 13, secondary: true));
        for (var i = 0; i < stories.Count; i++)
            List.Children.Add(Story(stories[i], boxes[stories[i].Crash.Key], open: wanted is null ? i == 0 : stories[i].Crash.Key == wanted));

        AddGroups(facts, Strings.CrashApps, e => e.Kind is EventKind.AppCrash or EventKind.AppHang, FactText.Detail);
        AddGroups(facts, Strings.CrashHardware, e => e.Kind is EventKind.Hardware or EventKind.Disk or EventKind.Display or EventKind.Heat,
            e => CareText.Os("Meaning" + e.Kind) + "\n" + FactText.Detail(e));
    }

    /// <summary>Alertes qui n'ont pas arrêté le PC : regroupées, avec leur nombre et leur dernière date.</summary>
    private void AddGroups(FactSheet facts, string title, Func<PcEvent, bool> wanted, Func<PcEvent, string> explain)
    {
        var recent = facts.Events.Where(e => wanted(e) && e.Time > DateTimeOffset.Now.AddDays(-90))
            .GroupBy(e => (e.Kind, Name: FactText.Title(e))).OrderByDescending(g => g.Count()).Take(10).ToList();
        if (recent.Count == 0) return;
        List.Children.Add(Section(title));
        foreach (var group in recent)
        {
            var (icon, color) = TimelineView.Look(group.Key.Kind);
            // Les événements matériels sont déjà groupés par heure : leur valeur porte le nombre réel.
            var count = group.Sum(e => e.Kind is EventKind.Hardware or EventKind.Disk ? e.Value ?? 1 : 1);
            var last = group.First();
            List.Children.Add(Row(icon, color, group.Key.Name, $"{explain(last)}\n{CareText.Format(Strings.CrashLast, FactText.When(last), last.Proof)}",
                AxoTheme.Badge($"{FactText.Kind(group.Key.Kind)} ×{count:0}", color)));
        }
    }

    private static Expander Story(CrashStory story, List<ArchiveSeries> box, bool open)
    {
        var body = new StackPanel { Spacing = 14, Margin = new(0, 4, 0, 4) };
        void Part(string title, params string[] lines)
        {
            var part = new StackPanel { Spacing = 4, Children = { AxoTheme.Text(title, 14, weight: FontWeight.SemiBold) } };
            part.Children.AddRange(lines.Select(l => AxoTheme.Text(l, 13, secondary: true)));
            body.Children.Add(part);
        }
        Part(Strings.CrashCause, FactText.Cause(story), CareText.Get("TrustWhy" + story.Confidence));
        Part(Strings.CrashProofs, [.. FactText.Evidence(story).Select(l => "• " + l)]);
        Part(Strings.CrashAdvice, FactText.Advice(story));
        Part(Strings.CrashNearby, story.Nearby.Count == 0 ? [Strings.CrashNoNearby]
            : [Strings.CrashNearbyText, .. story.Nearby.Take(8).Select(e => $"• {FactText.When(e)} · {FactText.Kind(e.Kind)} · {FactText.Title(e)}"),
                .. story.Nearby.Count > 8 ? new[] { CareText.Format(Strings.CrashNearbyMore, story.Nearby.Count - 8) } : []]);
        body.Children.Add(Box(box));
        var source = story.Code?.Source ?? HomeModule.Platform.CrashSource;
        body.Children.Add(Action(CareText.Os("CrashOfficial"), FactText.Title(story.Crash), () => Open(source)));

        var tile = AxoTheme.IconTile(Icons.Warning, "AxoStatusIrreversible", 36);
        var title = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                AxoTheme.Text(FactText.Title(story.Crash), 14, weight: FontWeight.SemiBold),
                AxoTheme.Text($"{FactText.CrashTime(story.Crash)} · {FactText.Trust(story.Confidence)}", 12, secondary: true),
            },
        };
        Grid.SetColumn(title, 1);
        var expander = new Expander
        {
            Header = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 14, Margin = new(0, 8), Children = { tile, title } },
            Content = body, IsExpanded = open, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(expander, FactText.Title(story.Crash));
        return expander;
    }

    private static List<ArchiveSeries> BlackBox(PcEvent crash)
    {
        try
        {
            // Les relevés peuvent dépasser de peu la dernière trace de Windows : ce sont eux les plus proches de l'arrêt.
            var last = SensorArchive.LastTime(HomeModule.UserData, crash.Crash!.BootedAt);
            return last is null || last < crash.Time.AddMinutes(-10) ? [] : SensorArchive.LastMinutes(HomeModule.UserData, last.Value, Wanted);
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { return []; }
    }

    internal static bool Wanted(SensorUnit unit, string name) => unit switch
    {
        SensorUnit.Temperature => AlertRule.Default(unit, name) is not null,
        SensorUnit.Load => name is "CPU Total" or "GPU Core" or "Memory",
        _ => false,
    };

    private static StackPanel Box(List<ArchiveSeries> series)
    {
        var panel = new StackPanel { Spacing = 8, Children = { AxoTheme.Text(Strings.BlackBoxTitle, 14, weight: FontWeight.SemiBold) } };
        if (series.Count == 0)
        {
            panel.Children.Add(AxoTheme.Text(Strings.BlackBoxEmpty, 13, secondary: true));
            return panel;
        }
        var end = series.Max(s => s.Points[^1].Time);
        panel.Children.Add(AxoTheme.Text(CareText.Format(Strings.BlackBoxText, end.LocalDateTime), 13, secondary: true));
        var charts = new AutoGrid(320);
        foreach (var s in series)
        {
            var name = $"{SensorText.Name(s.Hardware)} · {SensorText.Name(s.Name)}";
            var chart = new SensorChart { Height = 120 };
            chart.Show(name, s.Points, SensorHistory.BlackBoxSpan, s.Unit, AlertRule.Default(s.Unit, s.Name), end);
            charts.Children.Add(AxoTheme.Card(new StackPanel
            {
                Spacing = 6,
                Children = { AxoTheme.Text(name, 12, secondary: true), AxoTheme.Text(CareText.Format(Strings.BlackBoxLast, SensorText.Value(s.Unit, s.Points[^1].Average)), weight: FontWeight.SemiBold), chart },
            }));
        }
        panel.Children.Add(charts);
        return panel;
    }
}
