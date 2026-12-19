using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>« Qu'est-ce qui a changé ? » : changements et problèmes sur une même ligne de temps.</summary>
public sealed class TimelineView : ActionView
{
    private const int MaxRows = 150;
    private static readonly int[] Days = [7, 30, 90, 0];

    private readonly ComboBox _period = new() { ItemsSource = new[] { Strings.Last7Days, Strings.Last30Days, Strings.Last90Days, Strings.AllTime }, SelectedIndex = 1, MinWidth = 170 };
    private readonly ComboBox _kind = new() { ItemsSource = new[] { Strings.TimelineAll, Strings.TimelineChanges, Strings.TimelineProblems }, SelectedIndex = 0, MinWidth = 190 };
    private readonly TextBox _search = new() { PlaceholderText = Strings.TimelineSearch, Width = 240 };
    private FactSheet? _facts;

    public TimelineView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private TimelineView(Button refresh) : base(new ScreenTitle(Strings.TimelineTab, Strings.TimelineTitle), CareText.Os("TimelineIntro"), refresh)
    {
        refresh.Click += (_, _) => Run(async () => { await Task.Run(() => Facts.Read(force: true)); return null; });
        AutomationProperties.SetName(_period, Strings.TimelinePeriod);
        AutomationProperties.SetName(_kind, Strings.TimelineKind);
        _period.SelectionChanged += (_, _) => Show();
        _kind.SelectionChanged += (_, _) => Show();
        AutomationProperties.SetName(_search, Strings.TimelineSearch);
        _search.TextChanged += (_, _) => Show();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(0, 0, 0, 12), Children = { _period, _kind, _search } };
        SetDock(filters, Dock.Top);
        Children.Add(filters);
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override async Task LoadAsync()
    {
        _facts = await Task.Run(() => Facts.Read());
        Show();
    }

    private void Show()
    {
        List.Children.Clear();
        if (_facts is null) return;
        var days = Days[Math.Max(0, _period.SelectedIndex)];
        var from = days == 0 ? DateTimeOffset.MinValue : DateTimeOffset.Now.AddDays(-days);
        var rows = _facts.Events.Where(e => e.Time >= from && (_kind.SelectedIndex switch { 1 => e.IsChange, 2 => e.IsProblem, _ => true })
                && Contains(_search.Text, FactText.Title(e), e.Detail, e.Subject, FactText.Kind(e.Kind)))
            // Vingt lignes identiques le même jour en cachent une importante.
            .GroupBy(e => (e.Time.LocalDateTime.Date, e.Kind, FactText.Title(e))).Select(g => (Event: g.First(), Count: g.Count())).ToList();
        if (_facts.Unread.Count > 0) List.Children.Add(Row(Icons.Unknown, "AxoTextSecondary", CareText.Os("TimelineUnread"), string.Join(", ", _facts.Unread)));
        if (rows.Count == 0) List.Children.Add(AxoTheme.Empty(Icons.History, Strings.TimelineEmpty, CareText.Os("TimelineEmptyText")));
        else List.Children.Add(AxoTheme.Text(CareText.Format(rows.Count > MaxRows ? Strings.TimelineLimit : Strings.TimelineCount, rows.Count, MaxRows), 13, secondary: true));
        foreach (var day in rows.Take(MaxRows).GroupBy(r => r.Event.Time.LocalDateTime.Date))
        {
            List.Children.Add(Section(CareText.Format(Strings.DayLong, day.Key)));
            foreach (var (e, count) in day) List.Children.Add(FactRow(e, count));
        }
    }

    private static Border FactRow(PcEvent e, int count)
    {
        var (icon, color) = Look(e.Kind);
        string?[] facts = [e.DayOnly ? null : CareText.Format("{0:HH:mm}", e.Time.LocalDateTime), FactText.Detail(e), CareText.Format(Strings.TimelineProof, FactText.Proof(e))];
        var right = new List<Control> { AxoTheme.Badge(FactText.Kind(e.Kind) + (count > 1 ? $" ×{count}" : ""), color) };
        if (e.Kind == EventKind.Crash) right.Add(Action(Strings.TimelineExplain, FactText.Title(e), () => CrashView.Show(e)));
        else if (e.IsChange) right.Add(Action(Strings.CompareTab, FactText.Title(e), () => CompareView.Show(e)));
        return Row(icon, color, FactText.Title(e), string.Join(" · ", facts.Where(f => !string.IsNullOrEmpty(f))), [.. right]);
    }

    internal static (string Icon, string Color) Look(EventKind kind) => kind switch
    {
        EventKind.Program or EventKind.ProgramUpdated => (Icons.App, "AxoAccent"),
        EventKind.ProgramRemoved => (Icons.Trash, "AxoTextSecondary"),
        EventKind.Driver => (Icons.Cpu, "AxoAccent"),
        EventKind.Update => (Icons.Update, "AxoPulseCyan"),
        EventKind.Action => (Icons.Clean, "AxoStatusReversible"),
        EventKind.Crash => (Icons.Warning, "AxoStatusIrreversible"),
        EventKind.Heat => (Icons.Temperature, "AxoStatusPartial"),
        EventKind.Disk => (Icons.Disk, "AxoStatusPartial"),
        EventKind.Hardware => (Icons.Board, "AxoStatusPartial"),
        _ => (Icons.Warning, "AxoStatusPartial"),
    };
}
