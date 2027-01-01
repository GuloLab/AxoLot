using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Toutes les mesures, par composant puis par grandeur : valeur, minimum, moyenne et maximum.</summary>
public sealed class SensorsView : Grid
{
    private const string Columns = "*,106,92,92,92";

    private readonly PulseHost _host;
    private readonly PulseMonitor _monitor;
    private readonly SensorDetail _detail;
    private readonly ListBox _table;
    private readonly TextBox _search = new() { PlaceholderText = Strings.SensorsSearch, Width = 240 };
    private readonly TextBlock _count = AxoTheme.Text("", 12, secondary: true);
    private readonly HashSet<string> _closed = [];
    private Row[] _rows = [];
    private string _layout = "";

    public SensorsView(PulseHost host)
    {
        (_host, _monitor) = (host, host.Monitor);
        RowDefinitions = new("Auto,Auto,*,Auto");
        _detail = new(_monitor);
        _detail.Shown += visible => RowDefinitions[3].Height = visible ? new GridLength(340) : GridLength.Auto;
        _table = BuildTable();

        var export = AxoTheme.Button(Strings.PulseExport, Icons.Update);
        export.Click += (_, _) => host.Export();
        var reset = AxoTheme.Button(Strings.PulseReset, Icons.Refresh);
        reset.Click += (_, _) => _monitor.ResetStats();
        AutomationProperties.SetName(_search, Strings.SensorsSearch);
        _search.TextChanged += (_, _) => BuildRows();
        _count.VerticalAlignment = VerticalAlignment.Center;
        var tools = new WrapPanel
        {
            ItemSpacing = 8, LineSpacing = 8, Margin = new Thickness(0, 0, 0, 12),
            Children = { _search, Fold(Strings.SensorsOpenAll, close: false), Fold(Strings.SensorsCloseAll, close: true), _count },
        };

        var titles = new Grid { ColumnDefinitions = new(Columns), Margin = new Thickness(12, 12, 12, 8) };
        string[] columns = [Strings.SensorsColName, Strings.PulseColCurrent, Strings.PulseColMin, Strings.PulseColAvg, Strings.PulseColMax];
        for (var i = 0; i < columns.Length; i++)
        {
            var title = AxoTheme.Heading(columns[i]);
            if (i > 0) title.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(title, i);
            titles.Children.Add(title);
        }
        DockPanel.SetDock(titles, Dock.Top);
        var card = AxoTheme.Card(new DockPanel { Children = { titles, _table } });
        card.Padding = new Thickness(0, 0, 0, 4);

        var detail = AxoTheme.Card(_detail);
        detail.Margin = new Thickness(0, 12, 0, 0);
        detail.Bind(IsVisibleProperty, _detail.GetObservable(IsVisibleProperty));
        Control[] rows = [host.Header(Strings.SensorsTab, export, reset), tools, card, detail];
        for (var i = 0; i < rows.Length; i++)
        {
            SetRow(rows[i], i);
            Children.Add(rows[i]);
        }
        _monitor.Updated += () => { if (IsEffectivelyVisible) Refresh(); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host.Start(this);
        Refresh();
        if (_host.Selected is not { } wanted) return;
        _host.Selected = null;
        _closed.Remove(Cards.Device(wanted.Reading.Id));
        _search.Text = "";
        BuildRows();
        if (_rows.FirstOrDefault(r => r.Sensor == wanted) is not { } row) return;
        _table.SelectedItem = row;
        _table.ScrollIntoView(row);
        _detail.Show(wanted); // déjà choisi puis fermé : la sélection n'a pas changé
    }

    private Button Fold(string text, bool close)
    {
        var button = new Button { Content = text, Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) =>
        {
            _closed.Clear();
            if (close) _closed.UnionWith(_monitor.Sensors.Select(s => Cards.Device(s.Reading.Id)));
            BuildRows();
        };
        return button;
    }

    private void Refresh()
    {
        var layout = string.Join('|', _monitor.Sensors.Select(s => s.Reading.Id));
        if (layout != _layout)
        {
            _layout = layout;
            BuildRows();
        }
        foreach (var row in _rows) row.Update();
        _detail.Refresh();
    }

    private void BuildRows()
    {
        var search = _search.Text?.Trim() ?? "";
        var selected = (_table.SelectedItem as Row)?.Sensor;
        var rows = new List<Row>();
        var shown = 0;
        foreach (var device in _monitor.Sensors.GroupBy(s => (s.Reading.Kind, s.Reading.Hardware, Device: Cards.Device(s.Reading.Id))).OrderBy(g => g.Key.Kind))
        {
            var title = SensorText.Name(device.Key.Hardware);
            // Chercher le nom d'un composant montre tous ses capteurs.
            var found = device.Where(s => Match(title) || Match(SensorText.Name(s.Reading.Name)) || Match(SensorText.Group(s.Reading))).ToList();
            if (found.Count == 0) continue;
            shown += found.Count;
            var open = search.Length > 0 || !_closed.Contains(device.Key.Device);
            rows.Add(new(title, null, _monitor) { Device = device.Key.Device, Kind = device.Key.Kind, Open = open, Count = found.Count });
            if (!open) continue;
            foreach (var group in found.OrderBy(s => s.Reading.Unit).GroupBy(s => SensorText.Group(s.Reading)))
            {
                rows.Add(new(group.Key, null, _monitor));
                rows.AddRange(group.Select(s => new Row(SensorText.Name(s.Reading.Name), s, _monitor)));
            }
        }
        _count.Text = SensorText.Format(Strings.SensorsCount, shown);
        _rows = [.. rows];
        _table.ItemsSource = _rows;
        _table.SelectedItem = _rows.FirstOrDefault(r => r.Sensor is not null && r.Sensor == selected);

        bool Match(string text) => text.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>Ligne du tableau : composant repliable, grandeur, ou capteur.</summary>
    private sealed class Row(string title, SensorState? sensor, PulseMonitor monitor) : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs All = new(null);

        public event PropertyChangedEventHandler? PropertyChanged;

        public SensorState? Sensor => sensor;
        public string? Device { get; init; }
        public HardwareKind Kind { get; init; }
        public bool Open { get; init; }
        public int Count { get; init; }
        public string Name => sensor is null ? title
            : (sensor.Alert.Active ? "⚠ " : "") + title + (monitor.Offset(sensor.Reading) != 0 ? $" ({Strings.PulseCorrected})" : "");
        public string Current => Text(sensor?.Stats.Current);
        public string Min => Extra(sensor?.Stats.Min);
        /// <summary>Vide pour un « oui / non », dont la moyenne n'a pas de sens.</summary>
        public string Average => sensor?.Reading.Unit == SensorUnit.Flag ? "" : Extra(sensor?.Stats.Average);
        public string Max => Extra(sensor?.Stats.Max);

        /// <summary>Lu par les lecteurs d'écran.</summary>
        public override string ToString() => sensor is null ? title : $"{Name}{Strings.Colon}{Current}";

        public void Update()
        {
            if (sensor is not null) PropertyChanged?.Invoke(this, All);
        }

        private string Text(float? value) => sensor is null ? "" : SensorText.Value(sensor.Reading.Unit, value);

        /// <summary>« Non disponible » n'est écrit qu'une fois par ligne.</summary>
        private string Extra(float? value) => sensor is not null && value is null ? "—" : Text(value);
    }

    private ListBox BuildTable()
    {
        var list = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<Row>((row, _) => row switch
            {
                null => new Panel(),
                { Device: not null } => DeviceRow(row),
                { Sensor: null } => new Border { Padding = new Thickness(30, 6, 0, 0), Child = AxoTheme.Heading(row.Name) },
                _ => SensorRow(),
            }),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Row { Sensor: { } sensor }) _detail.Show(sensor);
        };
        // Au clavier, la ligne a le focus et non son bouton.
        list.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) || list.SelectedItem is not Row { Device: { } device }) return;
            e.Handled = true;
            Toggle(device);
            list.SelectedItem = _rows.FirstOrDefault(r => r.Device == device);
            // La nouvelle ligne n'existe qu'après la mise en page.
            Dispatcher.UIThread.Post(() => { if (list.SelectedItem is { } item) list.ContainerFromItem(item)?.Focus(); }, DispatcherPriority.Loaded);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel); // avant la liste, qui garde Espace pour elle
        return list;
    }

    private Button DeviceRow(Row row)
    {
        var name = AxoTheme.Text(row.Name, 14, weight: FontWeight.SemiBold);
        name.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button
        {
            Classes = { "plain" }, Padding = new Thickness(6, 4), Margin = new Thickness(-6, -2), MinHeight = 34,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children =
                {
                    AxoTheme.Icon(row.Open ? Icons.Down : Icons.Right, 14, AxoTheme.Brush("AxoTextSecondary")),
                    AxoTheme.Icon(PerformanceView.Icon(row.Kind), 18, AxoTheme.Brush("AxoAccent")),
                    name, AxoTheme.Badge(SensorText.Kind(row.Kind)), AxoTheme.Badge(SensorText.Format(Strings.SensorsCount, row.Count)),
                },
            },
        };
        AutomationProperties.SetName(button, SensorText.Format(row.Open ? Strings.SensorsClose : Strings.SensorsOpen, row.Name));
        button.Click += (_, _) => Toggle(row.Device!);
        return button;
    }

    private void Toggle(string device)
    {
        if (!_closed.Remove(device)) _closed.Add(device);
        BuildRows();
    }

    private static Grid SensorRow()
    {
        var grid = new Grid { ColumnDefinitions = new(Columns) };
        CompiledBinding[] properties = [CompiledBinding.Create((Row r) => r.Name), CompiledBinding.Create((Row r) => r.Current), CompiledBinding.Create((Row r) => r.Min),
            CompiledBinding.Create((Row r) => r.Average), CompiledBinding.Create((Row r) => r.Max)];
        for (var i = 0; i < properties.Length; i++)
        {
            var text = AxoTheme.Text("", 13, secondary: i > 1, weight: i == 1 ? FontWeight.SemiBold : FontWeight.Normal).OneLine();
            text.Bind(TextBlock.TextProperty, properties[i]);
            if (i == 0) text.Margin = new Thickness(30, 0, 8, 0);
            else text.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(text, i);
            grid.Children.Add(text);
        }
        return grid;
    }
}
