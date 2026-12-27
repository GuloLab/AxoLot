using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

public sealed record SessionValue([property: JsonConverter(typeof(JsonStringEnumConverter<HardwareKind>))] HardwareKind Kind, string Hardware, string Name,
    [property: JsonConverter(typeof(JsonStringEnumConverter<SensorUnit>))] SensorUnit Unit, float Min, float Average, float Max);

/// <summary>Un jeu ou un rendu, du clic de départ au clic d'arrêt.</summary>
/// <param name="OnBattery">null si la source d'énergie a changé en route, ou n'est pas connue.</param>
public sealed record Session(DateTimeOffset Start, DateTimeOffset End, SessionValue[] Values, string[] Alerts, bool? OnBattery = null)
{
    public const int Kept = 20;
}

/// <summary>Minimum, moyenne et maximum de chaque mesure utile. Continue fenêtre réduite, comme les relevés.</summary>
/// <param name="onBattery">Source d'énergie au départ.</param>
internal sealed class SessionRecorder(DateTimeOffset start, bool? onBattery = null)
{
    private readonly Dictionary<string, (Reading Reading, SensorStats Stats)> _stats = [];
    private readonly List<string> _alerts = [];

    public DateTimeOffset Start => start;

    public void Add(IReadOnlyList<SensorState> sensors)
    {
        // Les cartes choisissent déjà l'essentiel. Ni capacité ni usure : elles ne bougent pas en une session.
        var useful = Cards.Build(sensors).SelectMany(c => c.Metrics).Where(s => s.Reading.Unit is SensorUnit.Temperature or SensorUnit.Power or SensorUnit.Clock
            || s.Reading.Unit == SensorUnit.Load && s.Reading.Kind != HardwareKind.Storage).Concat(Cards.Fans(sensors))
            .Concat(sensors.Where(s => s.Reading.Unit == SensorUnit.Flag && s.Reading.Name == Cards.SlowedByHeat));
        foreach (var sensor in useful)
        {
            if (!_stats.TryGetValue(sensor.Reading.Id, out var entry)) _stats[sensor.Reading.Id] = entry = (sensor.Reading, new());
            entry.Stats.Add(sensor.Reading.Value);
        }
    }

    public void Add(PulseAlert alert) => _alerts.Add(SensorText.Alert(alert));

    /// <param name="stillOnBattery">Source d'énergie à l'arrêt.</param>
    public Session Stop(DateTimeOffset end, bool? stillOnBattery = null) => new(start, end, [.. _stats.Values.Where(s => s.Stats.Average is not null).OrderBy(s => s.Reading.Kind).ThenBy(s => s.Reading.Hardware)
        .Select(s => new SessionValue(s.Reading.Kind, s.Reading.Hardware, s.Reading.Name, s.Reading.Unit, s.Stats.Min!.Value, s.Stats.Average!.Value, s.Stats.Max!.Value))], [.. _alerts], onBattery == stillOnBattery ? onBattery : null);
}

/// <summary>Sessions enregistrées, la plus récente d'abord. Absente tant qu'il n'y en a aucune.</summary>
internal sealed class SessionsCard : Border
{
    private readonly PulseMonitor _monitor;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private Session? _open;

    public SessionsCard(PulseMonitor monitor)
    {
        _monitor = monitor;
        Child = AxoTheme.Card(new StackPanel { Spacing = 12, Children = { AxoTheme.Heading(Strings.SessionTitle), _list, AxoTheme.Text(SensorText.Format(Strings.SessionNote, Session.Kept), 12, secondary: true) } });
        monitor.SettingsChanged += Show;
        Show();
    }

    public Button Record() => Record(_monitor, session =>
    {
        _open = session;
        Show();
        Dispatcher.UIThread.Post(() => this.BringIntoView(), DispatcherPriority.Background);
    });

    /// <summary>Bouton de départ et d'arrêt, avec la durée écoulée.</summary>
    internal static Button Record(PulseMonitor monitor, Action<Session> stopped)
    {
        var button = AxoTheme.Button(Strings.SessionStart, Icons.Counter);
        button.Click += (_, _) =>
        {
            if (monitor.Recording is null) monitor.StartSession();
            else if (monitor.StopSession() is { } session) stopped(session);
            Update();
        };
        monitor.Updated += Update;
        Update();
        return button;

        void Update()
        {
            var text = monitor.Recording is { } running ? SensorText.Format(Strings.SessionStop, Duration(DateTimeOffset.Now - running.Start)) : Strings.SessionStart;
            if (AutomationProperties.GetName(button) != text) AxoTheme.SetContent(button, text, monitor.Recording is null ? Icons.Counter : Icons.Close);
        }
    }

    private void Show()
    {
        var sessions = _monitor.Settings.Sessions;
        IsVisible = sessions.Count > 0;
        _list.Children.Clear();
        foreach (var session in sessions)
        {
            var open = session.Start == _open?.Start;
            var hottest = session.Values.Where(v => v.Unit == SensorUnit.Temperature).MaxBy(v => v.Max);
            string?[] facts = [Duration(session.End - session.Start), hottest is null ? null : SensorText.Format(Strings.SessionHot, SensorText.Kind(hottest.Kind), SensorText.Value(hottest.Unit, hottest.Max)),
                session.Alerts.Length > 0 ? SensorText.Format(Strings.SessionAlerts, session.Alerts.Length) : null];
            var name = SensorText.Format("{0:g}", session.Start.LocalDateTime);
            var details = Link(open ? Strings.SessionHide : Strings.SessionDetails, name, () => { _open = open ? null : session; Show(); });
            var forget = Link(Strings.SessionForget, name, () => _monitor.Change(s => s.Sessions.RemoveAll(x => x.Start == session.Start)));
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { details, forget } };
            DockPanel.SetDock(tools, Dock.Right);
            _list.Children.Add(new DockPanel { Children = { tools, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { AxoTheme.Text(name, 14, weight: FontWeight.SemiBold), AxoTheme.Text(string.Join(" · ", facts.OfType<string>()), 12, secondary: true) } } } });
            if (open) _list.Children.Add(Table(session));
        }
    }

    private static StackPanel Table(Session session)
    {
        var table = new Grid { ColumnDefinitions = new("*,92,92,92"), RowSpacing = 6 };
        void Line(int row, bool head, params string[] texts)
        {
            table.RowDefinitions.Add(new(GridLength.Auto));
            for (var c = 0; c < texts.Length; c++)
            {
                var cell = AxoTheme.Text(texts[c], head ? 12 : 13, secondary: head);
                if (c > 0) cell.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, c);
                table.Children.Add(cell);
            }
        }
        Line(0, true, "", Strings.PulseColMin, Strings.PulseColAvg, Strings.PulseColMax);
        var row = 1;
        foreach (var v in session.Values.Where(v => v.Unit != SensorUnit.Flag)) // un oui ou non n'a pas de moyenne lisible : l'audit l'explique
            Line(row++, false, $"{(v.Kind == HardwareKind.Battery ? SensorText.Kind(v.Kind) : SensorText.Name(v.Hardware))} · {SensorText.Short(new("", v.Hardware, v.Kind, v.Name, v.Unit, null))}",
                SensorText.Value(v.Unit, v.Min), SensorText.Value(v.Unit, v.Average), SensorText.Value(v.Unit, v.Max));
        var content = new StackPanel { Spacing = 8, Margin = new Thickness(0, 4, 0, 12), Children = { table } };
        foreach (var alert in session.Alerts) content.Children.Add(AxoTheme.Text("⚠ " + alert, 13));
        return content;
    }

    private static Button Link(string text, string target, Action run)
    {
        var button = new Button { Content = text, Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, $"{text}{Strings.Colon}{target}");
        button.Click += (_, _) => run();
        return button;
    }

    private static string Duration(TimeSpan span) => span.ToString(span.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", null);
}
