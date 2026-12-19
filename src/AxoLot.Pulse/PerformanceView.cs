using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Vue simple : identité du PC, jauges, courbes des 10 dernières minutes et une carte par composant.</summary>
public sealed class PerformanceView : DockPanel
{
    private readonly PulseHost _host;
    private readonly PulseMonitor _monitor;
    private readonly TextBlock _uptime = AxoTheme.Text("", 13, weight: FontWeight.SemiBold);
    private readonly AutoGrid _gauges = new(200), _curves = new(330), _cards = new(300);
    private readonly StackPanel _alerts = new() { Spacing = 6 };
    private readonly Border _alertCard;
    private readonly ProgramsCard? _programs;
    private readonly List<Action> _refresh = [];
    private string _layout = "";
    private PulseAlert? _lastAlert;

    public PerformanceView(PulseHost host)
    {
        (_host, _monitor) = (host, host.Monitor);
        var mini = AxoTheme.Button(Strings.PulseMini, Icons.App);
        mini.Click += (_, _) => host.ToggleMini();
        var sessions = new SessionsCard(_monitor);
        var header = host.Header(new ScreenTitle(Strings.PerformanceTab, Strings.PulseTitle), sessions.Record(), mini);
        SetDock(header, Dock.Top);
        _alertCard = AxoTheme.Card(_alerts);
        _alertCard.BorderBrush = AxoTheme.Brush("AxoStatusPartial");
        _alertCard.IsVisible = false;
        Children.Add(header);
        var parts = new StackPanel { Spacing = 14, Children = { _alertCard, BuildStrip() } };
        if (_monitor.Platform.Programs is { } watch) parts.Children.Add(_programs = new(_monitor, watch));
        parts.Children.AddRange([sessions, _gauges, _curves, AxoTheme.Heading(Strings.PerformanceParts), _cards]);
        Children.Add(AxoTheme.Scroll(parts));
        _monitor.Updated += () => { if (IsEffectivelyVisible) Refresh(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host.Start(this);
        Refresh();
    }

    private Border BuildStrip()
    {
        var info = _monitor.Platform.Facts();
        var strip = new WrapPanel { ItemSpacing = 28, LineSpacing = 10 };
        void Add(string icon, string label, TextBlock value) => strip.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { AxoTheme.Icon(icon, 16, AxoTheme.Brush("AxoTextSecondary")), AxoTheme.Text(label, 13, secondary: true), value },
        });
        void Fact(string icon, string label, string? text) => Add(icon, label, AxoTheme.Text(text ?? Strings.Unavailable, 13, weight: FontWeight.SemiBold));
        Fact(Icons.Board, Strings.InfoModel, info.Model);
        Fact(Icons.Cpu, Strings.KindCpu, info.Processor is null ? null : SensorText.Format(Strings.InfoThreads, info.Processor, info.Threads));
        Fact(Icons.Memory, Strings.KindMemory, info.Memory > 0 ? SensorText.Format("{0:0.#} {1}", info.Memory / 1073741824d, Strings.SymGb) : null);
        Fact(Icons.Windows, Strings.InfoWindows, info.System);
        Fact(Icons.File, Strings.InfoBios, info.Bios);
        Add(Icons.Clock, Strings.InfoUptime, _uptime);
        return AxoTheme.Card(strip);
    }

    private void Refresh()
    {
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _uptime.Text = SensorText.Format(Strings.InfoUptimeValue, (int)up.TotalDays, up.Hours, up.Minutes);
        if (_monitor.Alerts.FirstOrDefault() is { } last && last != _lastAlert)
        {
            _lastAlert = last;
            _alertCard.IsVisible = true;
            _alerts.Children.Clear();
            _alerts.Children.Add(AxoTheme.Text("⚠ " + Strings.PulseAlerts, 14, weight: FontWeight.SemiBold));
            foreach (var alert in _monitor.Alerts.Take(3))
                _alerts.Children.Add(AxoTheme.Text($"{alert.Time.LocalDateTime:HH:mm} · {SensorText.Alert(alert)}", 13));
        }
        // Les contrôles ne sont recréés que si la liste des capteurs change, puis seuls les textes bougent.
        var layout = string.Join('|', _monitor.Sensors.Select(s => s.Reading.Id)) + _monitor.IsFull;
        if (layout != _layout && _monitor.Sensors.Count > 0)
        {
            _layout = layout;
            Build();
        }
        foreach (var refresh in _refresh) refresh();
        _programs?.Refresh();
    }

    private void Build()
    {
        _refresh.Clear();
        foreach (var grid in new Panel[] { _gauges, _curves, _cards }) grid.Children.Clear();
        foreach (var card in Cards.Build(_monitor.Sensors))
        {
            SensorState? Find(SensorUnit unit) => card.Metrics.FirstOrDefault(m => m.Reading.Unit == unit);
            SensorState? Named(string name) => card.All.FirstOrDefault(m => m.Reading.Name == name);
            var isDisk = card.Kind == HardwareKind.Storage;
            if (isDisk || card.Kind is HardwareKind.Cpu or HardwareKind.Gpu or HardwareKind.Memory)
            {
                if ((isDisk ? Named("Total Activity") : Find(SensorUnit.Load)) is { } load)
                {
                    _gauges.Children.Add(BuildGauge(card, load, card.Kind switch
                    {
                        HardwareKind.Memory => () => Named("Memory Used")?.Reading.Value is { } used && Named("Memory Available")?.Reading.Value is { } free
                            ? SensorText.Format(Strings.GaugeMemory, SensorText.Value(SensorUnit.Data, used), SensorText.Value(SensorUnit.Data, used + free)) : "",
                        HardwareKind.Storage => () => SensorText.Format(Strings.GaugeDisk,
                            SensorText.Value(SensorUnit.Throughput, Named("Read Rate")?.Reading.Value), SensorText.Value(SensorUnit.Throughput, Named("Write Rate")?.Reading.Value)),
                        _ => () => string.Join(" · ", new[] { Find(SensorUnit.Temperature), Find(SensorUnit.Power) }
                            .Where(s => s?.Reading.Value is not null).Select(s => SensorText.Value(s!.Reading.Unit, s.Reading.Value))),
                    }));
                    if (!isDisk) _curves.Children.Add(BuildCurve(card, load));
                }
                if (!isDisk && Find(SensorUnit.Temperature) is { } temperature) _curves.Children.Add(BuildCurve(card, temperature));
            }
            _cards.Children.Add(BuildCard(Icon(card.Kind), SensorText.Kind(card.Kind), card.Hardware, card.Metrics, null));
        }
        var fans = Cards.Fans(_monitor.Sensors);
        _cards.Children.Add(BuildCard(Icons.Fan, Strings.KindFans, null, fans,
            fans.Count > 0 ? null : _monitor.IsFull || _monitor.Platform.Full is null ? Strings.PulseNoFan : Strings.PulseNeedsFull));
    }

    private Button BuildGauge(Card card, SensorState load, Func<string> detail)
    {
        var ring = new Ring();
        var name = AxoTheme.Text(SensorText.Kind(card.Kind), 14, weight: FontWeight.SemiBold);
        var hardware = AxoTheme.Text(SensorText.Name(card.Hardware), 12, secondary: true).OneLine();
        var sub = AxoTheme.Text("", 12);
        foreach (var text in new[] { name, hardware, sub }) (text.HorizontalAlignment, text.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        name.Margin = new Thickness(0, 8, 0, 0);
        var button = Clickable(AxoTheme.Card(new StackPanel { Spacing = 3, Children = { ring, name, hardware, sub } }), load);
        ToolTip.SetTip(button, hardware.Text);
        _refresh.Add(() =>
        {
            var value = load.Reading.Value;
            ring.Show(value / 100, value is { } v ? SensorText.Format("{0:0}", v) : "—", value is null ? "" : "%");
            sub.Text = value is null ? Strings.Unavailable : detail();
            AutomationProperties.SetName(button, $"{name.Text}, {hardware.Text}{Strings.Colon}{SensorText.Value(load.Reading.Unit, value)}. {sub.Text}");
        });
        return button;
    }

    private Border BuildCurve(Card card, SensorState sensor)
    {
        var value = AxoTheme.Text("", 14, weight: FontWeight.SemiBold);
        var part = card.Kind == HardwareKind.Gpu ? SensorText.Name(card.Hardware) : SensorText.Kind(card.Kind);
        var title = AxoTheme.Text(card.Kind == HardwareKind.Memory ? part : $"{SensorText.Short(sensor.Reading)} · {part}", 13, secondary: true).OneLine();
        var chart = new SensorChart { Height = 130, Margin = new Thickness(0, 10, 0, 0) };
        SetDock(value, Dock.Right);
        var head = new DockPanel { Children = { value, title } };
        SetDock(head, Dock.Top);
        _refresh.Add(() =>
        {
            value.Text = SensorText.Value(sensor.Reading.Unit, sensor.Reading.Value);
            chart.Show(title.Text!, [.. sensor.Recent], TimeSpan.FromMinutes(10), sensor.Reading.Unit, _monitor.Rule(sensor.Reading));
        });
        return AxoTheme.Card(new DockPanel { Children = { head, chart } });
    }

    private Border BuildCard(string icon, string title, string? hardware, List<SensorState> metrics, string? empty)
    {
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { AxoTheme.Text(title, 14, weight: FontWeight.SemiBold) } };
        if (hardware is not null) names.Children.Add(AxoTheme.Text(SensorText.Name(hardware), 12, secondary: true).OneLine());
        var tile = AxoTheme.IconTile(icon, "AxoAccent", 36);
        tile.Margin = new Thickness(0, 0, 12, 0);
        var lines = new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { tile, names } } } };
        foreach (var metric in metrics) lines.Children.Add(BuildMetric(metric));
        if (empty is not null)
        {
            lines.Children.Add(AxoTheme.Text(Strings.Unavailable));
            lines.Children.Add(AxoTheme.Text(empty, 12, secondary: true));
        }
        return AxoTheme.Card(lines);
    }

    private Button BuildMetric(SensorState sensor)
    {
        var name = SensorText.Short(sensor.Reading);
        var value = AxoTheme.Text("", 13, weight: FontWeight.SemiBold);
        SetDock(value, Dock.Right);
        var button = Clickable(new DockPanel { Children = { value, AxoTheme.Text(name, 13, secondary: true).OneLine() } }, sensor);
        (button.Padding, button.Margin, button.MinHeight) = (new Thickness(8, 5), new Thickness(-8, 0), 28);
        _refresh.Add(() =>
        {
            var text = SensorText.Value(sensor.Reading.Unit, sensor.Reading.Value);
            value.Text = sensor.Alert.Active ? "⚠ " + text : text;
            AutomationProperties.SetName(button, $"{SensorText.Name(sensor.Reading.Hardware)}, {name}{Strings.Colon}{text}");
        });
        return button;
    }

    private Button Clickable(Control content, SensorState sensor)
    {
        var button = new Button { Content = content, Padding = default, Classes = { "plain" } };
        button.Click += (_, _) => _host.Open(sensor);
        return button;
    }

    internal static string Icon(HardwareKind kind) => kind switch
    {
        HardwareKind.Cpu => Icons.Cpu,
        HardwareKind.Gpu => Icons.Gpu,
        HardwareKind.Memory => Icons.Memory,
        HardwareKind.Motherboard => Icons.Board,
        HardwareKind.Storage => Icons.Disk,
        HardwareKind.Battery => Icons.Battery,
        HardwareKind.Network => Icons.Network,
        HardwareKind.Cooling => Icons.Fan,
        _ => Icons.Gauge,
    };
}
