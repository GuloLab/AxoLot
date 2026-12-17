using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using AxoKit.Core;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.Pulse;

/// <summary>Écran principal d'AxoPulse : vue simple par composant ou tableau expert.</summary>
public sealed class PulseView : Grid
{
    private readonly PulseMonitor _monitor = new();
    private readonly TextBlock _status = AxoTheme.Text(Strings.PulseStarting, 13, secondary: true);
    private readonly Button _full = new() { Content = Strings.PulseGoFull };
    private readonly ContentControl _body = new();
    private readonly StackPanel _alerts = new() { Spacing = 4, Margin = new Thickness(0, 0, 0, 12), IsVisible = false };
    private readonly SensorDetail _detail;
    private readonly WrapPanel _cards = new() { ItemSpacing = 12, LineSpacing = 12 };
    private readonly ScrollViewer _simple;
    private readonly List<Action> _refreshCards = [];
    private readonly ListBox _table;
    private readonly List<Row> _rows = [];
    private string _layout = "";
    private string? _notice;
    private bool _started;
    private Window? _window;
    private MiniWindow? _mini;
    private TrayIcon? _tray;

    public PulseView()
    {
        Margin = new Thickness(24, 16, 24, 16);
        RowDefinitions = new("Auto,Auto,*,Auto");
        _detail = new(_monitor);
        _detail.Shown += visible => RowDefinitions[3].Height = visible ? new GridLength(330) : GridLength.Auto;
        _table = BuildTable();
        _simple = new() { Content = _cards };

        var detailCard = AxoTheme.Card(_detail);
        detailCard.Margin = new Thickness(0, 12, 0, 0);
        detailCard.Bind(IsVisibleProperty, _detail.GetObservable(IsVisibleProperty));
        Control[] rows = [BuildHeader(), _alerts, _body, detailCard];
        for (var i = 0; i < rows.Length; i++)
        {
            SetRow(rows[i], i);
            Children.Add(rows[i]);
        }
        _monitor.Updated += Refresh;
        _monitor.AlertRaised += alert =>
        {
            new AlertWindow(SensorText.Alert(alert)).Show();
            ShowAlerts();
        };
        ShowBody();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_started || TopLevel.GetTopLevel(this) is not Window window) return;
        _started = true;
        _window = window;
        // Dans le lanceur, les capteurs ne sont lus qu'à partir de la première visite de l'onglet.
        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Window.WindowStateProperty && window.WindowState == WindowState.Minimized && _monitor.Settings.MinimizeToTray)
                HideToTray();
        };
        window.Closed += (_, _) =>
        {
            _mini?.Close();
            _tray?.Dispose();
            _monitor.Dispose();
        };
        _ = _monitor.StartAsync();
    }

    private StackPanel BuildHeader()
    {
        _full.Classes.Add("accent");
        _full.Click += (_, _) => GoFull();
        var mini = new Button { Content = Strings.PulseMini };
        mini.Click += (_, _) => ToggleMini();
        var export = new Button { Content = Strings.PulseExport };
        export.Click += (_, _) => Export();
        var reset = new Button { Content = Strings.PulseReset };
        reset.Click += (_, _) => _monitor.ResetStats();

        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        return new()
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                AxoTheme.Text(Strings.PulseTitle, 26, weight: FontWeight.SemiBold),
                _status,
                new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { _full, mini, export, reset } },
                new WrapPanel
                {
                    ItemSpacing = 20,
                    Children =
                    {
                        Option(Strings.PulseExpert, s => s.Expert, (s, v) => s.Expert = v, ShowBody),
                        Option(Strings.PulseFullAtStart, s => s.FullAtStart, (s, v) => s.FullAtStart = v),
                        Option(Strings.PulseTray, s => s.MinimizeToTray, (s, v) => s.MinimizeToTray = v),
                    },
                },
            },
        };
    }

    private CheckBox Option(string text, Func<PulseSettings, bool> get, Action<PulseSettings, bool> set, Action? after = null)
    {
        var box = new CheckBox { Content = text, IsChecked = get(_monitor.Settings) };
        box.IsCheckedChanged += (_, _) =>
        {
            set(_monitor.Settings, box.IsChecked == true);
            _monitor.Save();
            after?.Invoke();
        };
        return box;
    }

    private void ShowBody()
    {
        _body.Content = _monitor.Settings.Expert ? _table : _simple;
        Refresh();
    }

    private void Refresh()
    {
        UpdateTray();
        if (_window is { IsVisible: false }) return; // réduit : rien à redessiner

        _full.IsVisible = !_monitor.IsFull;
        _full.IsEnabled = !_monitor.IsStartingFull;
        _full.Content = _monitor.IsStartingFull ? Strings.PulseGoingFull : Strings.PulseGoFull;
        string?[] status =
        [
            _monitor.Sensors.Count == 0 ? Strings.PulseStarting : _monitor.IsFull ? Strings.PulseFull : Strings.PulseLimited,
            _monitor.GpuPaused ? Strings.PulseGpuPaused : null, _monitor.Message, _notice,
        ];
        _status.Text = string.Join("\n", status.Where(s => s is not null));

        // Les contrôles ne sont recréés que si la liste des capteurs change, puis seuls les textes bougent.
        var layout = string.Join('|', _monitor.Sensors.Select(s => s.Reading.Id)) + _monitor.IsFull;
        if (layout != _layout && _monitor.Sensors.Count > 0)
        {
            _layout = layout;
            BuildCards();
            BuildRows();
        }
        if (_monitor.Settings.Expert) foreach (var row in _rows) row.Update();
        else foreach (var refresh in _refreshCards) refresh();
        _detail.Refresh();
    }

    private void BuildCards()
    {
        _cards.Children.Clear();
        _refreshCards.Clear();
        foreach (var card in Cards.Build(_monitor.Sensors)) _cards.Children.Add(BuildCard(SensorText.Kind(card.Kind), card.Hardware, card.Metrics, null));
        var fans = Cards.Fans(_monitor.Sensors);
        _cards.Children.Add(BuildCard(Strings.KindFans, null, fans,
            fans.Count > 0 ? null : _monitor.IsFull ? Strings.PulseNoFan : Strings.PulseNeedsFull));
    }

    private Border BuildCard(string title, string? hardware, List<SensorState> metrics, string? empty)
    {
        var lines = new StackPanel { Spacing = 2 };
        lines.Children.Add(AxoTheme.Text(title, 15, weight: FontWeight.SemiBold));
        if (hardware is not null) lines.Children.Add(AxoTheme.Text(SensorText.Name(hardware), 12, secondary: true));
        for (var i = 0; i < metrics.Count; i++) lines.Children.Add(BuildMetric(metrics[i], first: i == 0));
        if (empty is not null)
        {
            lines.Children.Add(AxoTheme.Text(Strings.Unavailable, 18));
            lines.Children.Add(AxoTheme.Text(empty, 12, secondary: true));
        }
        var border = AxoTheme.Card(lines);
        (border.Width, border.MinHeight) = (320, 150);
        return border;
    }

    private Button BuildMetric(SensorState sensor, bool first)
    {
        var name = SensorText.Short(sensor.Reading);
        var value = AxoTheme.Text("", first ? 28 : 14, weight: first ? FontWeight.SemiBold : FontWeight.Normal);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        Control content;
        if (first) content = new StackPanel { Children = { Left(value), AxoTheme.Text(name, 12, secondary: true) } };
        else
        {
            DockPanel.SetDock(value, Dock.Right);
            content = new DockPanel { Children = { value, AxoTheme.Text(name, 13, secondary: true) } };
        }
        var button = new Button
        {
            Content = content,
            Background = Brushes.Transparent,
            Padding = new Thickness(6, 3),
            Margin = new Thickness(-6, first ? 6 : 0, -6, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        button.Click += (_, _) => _detail.Show(sensor);
        _refreshCards.Add(() =>
        {
            var text = SensorText.Value(sensor.Reading.Unit, sensor.Reading.Value);
            if (first) value.FontSize = sensor.Reading.Value is null ? 18 : 28;
            value.Text = sensor.Alert.Active ? "⚠ " + text : text;
            AutomationProperties.SetName(button, $"{SensorText.Name(sensor.Reading.Hardware)}, {name} : {text}");
        });
        return button;

        static TextBlock Left(TextBlock block)
        {
            block.HorizontalAlignment = HorizontalAlignment.Left;
            return block;
        }
    }

    /// <summary>Ligne du tableau expert : titre d'un composant, ou capteur.</summary>
    private sealed class Row(string title, SensorState? sensor, PulseMonitor monitor) : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs All = new(null);

        public event PropertyChangedEventHandler? PropertyChanged;

        public SensorState? Sensor => sensor;
        public bool IsTitle => sensor is null;
        public string Name => sensor is null ? title
            : (sensor.Alert.Active ? "⚠ " : "") + title + (monitor.Offset(sensor.Reading) != 0 ? $" ({Strings.PulseCorrected})" : "");
        public string Current => Text(sensor?.Stats.Current, Strings.PulseColCurrent);
        public string Min => Text(sensor?.Stats.Min, Strings.PulseColMin);
        public string Average => Text(sensor?.Stats.Average, Strings.PulseColAvg);
        public string Max => Text(sensor?.Stats.Max, Strings.PulseColMax);

        public void Update()
        {
            if (sensor is not null) PropertyChanged?.Invoke(this, All);
        }

        private string Text(float? value, string column) => sensor is null ? column : SensorText.Value(sensor.Reading.Unit, value);
    }

    private const string Columns = "*,130,120,120,120";

    private ListBox BuildTable()
    {
        var list = new ListBox
        {
            Background = AxoTheme.Brush("AxoBgSurface"),
            ItemTemplate = new FuncDataTemplate<Row>((row, _) =>
            {
                var grid = new Grid { ColumnDefinitions = new(Columns) };
                if (row is null) return grid;
                Cell(grid, 0, nameof(Row.Name), row.IsTitle);
                Cell(grid, 1, nameof(Row.Current), row.IsTitle);
                Cell(grid, 2, nameof(Row.Min), row.IsTitle);
                Cell(grid, 3, nameof(Row.Average), row.IsTitle);
                Cell(grid, 4, nameof(Row.Max), row.IsTitle);
                return grid;
            }),
        };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Row { Sensor: { } sensor }) _detail.Show(sensor);
        };
        return list;

        static void Cell(Grid grid, int column, string property, bool title)
        {
            var text = AxoTheme.Text("", title && column == 0 ? 14 : 13, secondary: title ? column > 0 : column != 1, weight: title ? FontWeight.SemiBold : FontWeight.Normal);
            text.TextWrapping = TextWrapping.NoWrap;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Bind(TextBlock.TextProperty, new Binding(property));
            if (column > 0) text.HorizontalAlignment = HorizontalAlignment.Right;
            SetColumn(text, column);
            grid.Children.Add(text);
        }
    }

    private void BuildRows()
    {
        _rows.Clear();
        foreach (var device in _monitor.Sensors.GroupBy(s => (s.Reading.Kind, s.Reading.Hardware, Cards.Device(s.Reading.Id))).OrderBy(g => g.Key.Kind))
        {
            _rows.Add(new($"{SensorText.Kind(device.Key.Kind)} · {SensorText.Name(device.Key.Hardware)}", null, _monitor));
            foreach (var sensor in device.OrderBy(s => s.Reading.Unit))
                _rows.Add(new(SensorText.Name(sensor.Reading.Name), sensor, _monitor));
        }
        _table.ItemsSource = _rows.ToArray();
    }

    private void ShowAlerts()
    {
        _alerts.IsVisible = _monitor.Alerts.Count > 0;
        _alerts.Children.Clear();
        _alerts.Children.Add(AxoTheme.Text("⚠ " + Strings.PulseAlerts, 14, weight: FontWeight.SemiBold));
        foreach (var alert in _monitor.Alerts.Take(3))
            _alerts.Children.Add(AxoTheme.Text($"{alert.Time.LocalDateTime:HH:mm} · {SensorText.Alert(alert)}", 13));
    }

    private async void GoFull()
    {
        _notice = null;
        if (!SensorReader.IsPawnIoInstalled && !await InstallDriverAsync()) return;
        await _monitor.StartFullAsync();
    }

    /// <summary>Passe par le moteur de sécurité : confirmation, journal et désinstallation depuis l'historique.</summary>
    private async Task<bool> InstallDriverAsync()
    {
        if (!await ConfirmDialog.AskAsync(_window!, Strings.PulseInstallDriver)) return false;
        _full.IsEnabled = false;
        try
        {
            var result = await Task.Run(() =>
            {
                var engine = WindowsSafety.CreateUserEngine();
                return engine.Execute(engine.Preview([new(ActionKind.InstallPackage, SensorReader.PawnIoPackage, null,
                    Strings.PulseInstallDescription, Risk.Medium, Strings.PulseInstallSource)]).Confirm())[0];
            });
            _notice = result.Error;
            return result.State == ActionState.Verified;
        }
        catch (Exception e) when (e is SafetyException or IOException or Microsoft.Data.Sqlite.SqliteException)
        {
            _notice = e.Message;
            return false;
        }
        finally { Refresh(); }
    }

    private async void Export()
    {
        if (!_monitor.HasHistory) _notice = Strings.PulseNothingToExport;
        else
        {
            var file = await _window!.StorageProvider.SaveFilePickerAsync(new()
            {
                SuggestedFileName = $"AxoPulse-{DateTime.Now:yyyy-MM-dd-HHmm}.csv",
                DefaultExtension = "csv",
                FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
            });
            if (file is null) return;
            try
            {
                await using var stream = await file.OpenWriteAsync();
                _notice = SensorText.Format(Strings.PulseExported, await _monitor.ExportAsync(stream));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _notice = e.Message; }
        }
        Refresh();
    }

    private void ToggleMini()
    {
        if (_mini is not null)
        {
            _mini.Close();
            return;
        }
        _mini = new(_monitor);
        _mini.Closed += (_, _) => _mini = null;
        _mini.Show();
    }

    private void HideToTray()
    {
        if (_tray is null)
        {
            var show = new NativeMenuItem(Strings.PulseShow);
            show.Click += (_, _) => Restore();
            var quit = new NativeMenuItem(Strings.PulseQuit);
            quit.Click += (_, _) => (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
            _tray = new() { Icon = AxoApp.LoadIcon("AxoPulse"), Menu = [show, quit] };
            _tray.Clicked += (_, _) => Restore();
        }
        _tray.IsVisible = true;
        UpdateTray();
        _window!.Hide();
    }

    private void Restore()
    {
        _window!.Show();
        _window.WindowState = WindowState.Normal;
        _window.Activate();
        _tray!.IsVisible = false;
        Refresh();
    }

    private void UpdateTray()
    {
        if (_tray is not { IsVisible: true }) return;
        var cards = Cards.Build(_monitor.Sensors);
        string Main(HardwareKind kind) => cards.Where(c => c.Kind == kind).SelectMany(c => c.Metrics).FirstOrDefault(m => m.Reading.Value is not null) is { } m
            ? SensorText.Value(m.Reading.Unit, m.Reading.Value) : "—";
        _tray.ToolTipText = SensorText.Format(Strings.PulseTrayText, Main(HardwareKind.Cpu), Main(HardwareKind.Gpu));
    }
}
