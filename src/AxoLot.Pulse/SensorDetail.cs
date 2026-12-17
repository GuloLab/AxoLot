using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Courbe, alerte et correction du capteur choisi.</summary>
internal sealed class SensorDetail : DockPanel
{
    private static readonly (string Label, TimeSpan Span)[] Ranges =
    [
        (Strings.PulseRange10m, TimeSpan.FromMinutes(10)), (Strings.PulseRange1h, TimeSpan.FromHours(1)),
        (Strings.PulseRange24h, TimeSpan.FromHours(24)), (Strings.PulseRange30d, TimeSpan.FromDays(30)),
        (Strings.PulseRange90d, TimeSpan.FromDays(90)),
    ];

    private readonly PulseMonitor _monitor;
    private readonly TextBlock _title = AxoTheme.Text("", 16, weight: Avalonia.Media.FontWeight.SemiBold);
    private readonly TextBlock _note = AxoTheme.Text("", 12, secondary: true);
    private readonly SensorChart _chart = new() { MinHeight = 120 };
    private readonly NumericUpDown _above = Number(Strings.PulseAlertAbove), _below = Number(Strings.PulseAlertBelow),
        _seconds = Number(Strings.PulseAlertSeconds), _offset = Number(Strings.PulseOffset);
    private readonly List<RadioButton> _ranges = [];
    private TimeSpan _span = Ranges[0].Span;
    private SensorState? _sensor;
    private DateTime _drawn;
    private int _request;

    public SensorDetail(PulseMonitor monitor)
    {
        _monitor = monitor;
        (_seconds.Minimum, _seconds.Maximum, _seconds.FormatString) = (2, 3600, "0");

        var close = AxoTheme.Button(Strings.PulseClose, Icons.Close);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Click += (_, _) => Show(null);
        var ranges = new WrapPanel { ItemSpacing = 12 };
        foreach (var (label, span) in Ranges)
        {
            var button = new RadioButton { Content = label, GroupName = "periode", IsChecked = span == _span };
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true) return;
                _span = span;
                Draw();
            };
            _ranges.Add(button);
            ranges.Children.Add(button);
        }
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new StackPanel { Spacing = 4, Children = { _title, ranges } });

        var save = new Button { Content = Strings.PulseSave };
        save.Click += (_, _) => Save();
        var defaults = new Button { Content = Strings.PulseDefaults };
        defaults.Click += (_, _) =>
        {
            _monitor.Configure(_sensor!.Reading.Id, null);
            Fill();
            _note.Text = Strings.PulseSaved;
        };
        var settings = new WrapPanel
        {
            ItemSpacing = 12, LineSpacing = 8, Margin = new Thickness(0, 8, 0, 0),
            Children = { Field(_above), Field(_below), Field(_seconds), Field(_offset), Bottom(save), Bottom(defaults), Bottom(_note) },
        };
        SetDock(header, Dock.Top);
        SetDock(settings, Dock.Bottom);
        Children.Add(header);
        Children.Add(settings);
        Children.Add(_chart);
        IsVisible = false;
    }

    public event Action<bool>? Shown;

    public void Show(SensorState? sensor)
    {
        _sensor = sensor;
        IsVisible = sensor is not null;
        Shown?.Invoke(IsVisible);
        if (sensor is null) return;
        // Le détail par cœur n'est pas enregistré sur le disque.
        var longRange = _monitor.HasHistory && !sensor.Reading.IsDetail;
        foreach (var button in _ranges.Skip(1)) button.IsEnabled = longRange;
        if (!longRange) _ranges[0].IsChecked = true;
        Fill();
        _note.Text = sensor.Reading.IsDetail ? Strings.PulseDetailOnly : "";
        Draw();
    }

    /// <summary>À chaque relevé. Les longues périodes sont relues moins souvent, elles changent à peine.</summary>
    public void Refresh()
    {
        if (_sensor is null) return;
        Title();
        if (DateTime.UtcNow - _drawn >= _span / 300) Draw();
    }

    private async void Draw()
    {
        if (_sensor is not { } sensor) return;
        _drawn = DateTime.UtcNow;
        var (request, span) = (++_request, _span);
        var points = await _monitor.SeriesAsync(sensor, span, 400);
        if (request == _request) // une demande plus récente a pu partir entre-temps
            _chart.Show(SensorText.Name(sensor.Reading.Name), points, span, sensor.Reading.Unit, _monitor.Rule(sensor.Reading));
    }

    private void Title() => _title.Text =
        $"{SensorText.Name(_sensor!.Reading.Hardware)} · {SensorText.Name(_sensor.Reading.Name)}{Strings.Colon}{SensorText.Value(_sensor.Reading.Unit, _sensor.Reading.Value)}";

    private void Fill()
    {
        Title();
        var rule = _monitor.Rule(_sensor!.Reading);
        _above.Value = (decimal?)rule?.Above;
        _below.Value = (decimal?)rule?.Below;
        _seconds.Value = rule?.Seconds ?? 60;
        _offset.Value = (decimal)_monitor.Offset(_sensor.Reading);
        var unit = SensorText.Symbol(_sensor.Reading.Unit);
        foreach (var box in new[] { _above, _below, _offset }) box.PlaceholderText = unit;
    }

    private void Save()
    {
        var rule = _above.Value is null && _below.Value is null
            ? null
            : new AlertRule((float?)_above.Value, (float?)_below.Value, (int)(_seconds.Value ?? 60));
        _monitor.Configure(_sensor!.Reading.Id, new((float)(_offset.Value ?? 0), rule));
        _note.Text = Strings.PulseSaved;
        Draw();
    }

    private static NumericUpDown Number(string label)
    {
        var box = new NumericUpDown { Width = 130, ShowButtonSpinner = false, FormatString = "0.###" };
        AutomationProperties.SetName(box, label);
        // Le clavier arrive dans la zone de texte interne : c'est elle qu'un lecteur d'écran annonce.
        box.TemplateApplied += (_, e) => { if (e.NameScope.Find<TextBox>("PART_TextBox") is { } text) AutomationProperties.SetName(text, label); };
        return box;
    }

    private static StackPanel Field(NumericUpDown box) =>
        new() { Spacing = 2, Children = { AxoTheme.Text(AutomationProperties.GetName(box)!, 12, secondary: true), box } };

    private static T Bottom<T>(T control) where T : Control
    {
        control.VerticalAlignment = VerticalAlignment.Bottom;
        return control;
    }
}
