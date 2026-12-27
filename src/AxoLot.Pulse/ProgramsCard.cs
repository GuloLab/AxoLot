using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Répond à « pourquoi mon PC est lent ? » : ce qui sature, et les programmes qui occupent le plus.</summary>
internal sealed class ProgramsCard : Border
{
    internal const int Busy = 80, Full = 90;
    private const int Rows = 5;

    private readonly PulseMonitor _monitor;
    private readonly ProgramWatch _watch;
    private readonly TextBlock _verdict = AxoTheme.Text(Strings.SlowMeasuring, 14, weight: FontWeight.SemiBold);
    private readonly ComboBox _sort = new() { ItemsSource = new[] { Strings.KindCpu, Strings.KindMemory, Strings.SlowTransfer }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _table = new() { ColumnDefinitions = new("*,96,96,120"), RowSpacing = 8 };
    private readonly List<TextBlock[]> _cells = [];
    private IReadOnlyList<ProgramLoad> _programs = [];
    private bool _reading;

    public ProgramsCard(PulseMonitor monitor, ProgramWatch watch)
    {
        (_monitor, _watch) = (monitor, watch);
        AutomationProperties.SetName(_sort, Strings.SlowSort);
        _sort.SelectionChanged += (_, _) => Show();
        var open = AxoTheme.OpenButton(Strings.SlowManager, watch.Manager);
        var title = AxoTheme.Heading(Strings.SlowTitle);
        title.VerticalAlignment = VerticalAlignment.Center;
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _sort, open } };
        DockPanel.SetDock(tools, Dock.Right);

        string[] heads = [Strings.SlowProgram, Strings.KindCpu, Strings.KindMemory, Strings.SlowTransfer];
        for (var row = 0; row <= Rows; row++)
        {
            _table.RowDefinitions.Add(new(GridLength.Auto));
            TextBlock[] cells = [.. heads.Select((head, column) =>
            {
                var cell = row == 0 ? AxoTheme.Text(head, 12, secondary: true) : AxoTheme.Text("", 13, weight: column == 0 ? FontWeight.SemiBold : FontWeight.Normal).OneLine();
                if (column > 0) (cell.HorizontalAlignment, cell.TextAlignment) = (HorizontalAlignment.Right, TextAlignment.Right);
                else cell.Margin = new Thickness(0, 0, 12, 0);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                _table.Children.Add(cell);
                return cell;
            })];
            if (row > 0) _cells.Add(cells);
        }
        Child = AxoTheme.Card(new StackPanel
        {
            Spacing = 12,
            Children = { new DockPanel { Children = { tools, title } }, _verdict, _table, AxoTheme.Text(SensorText.Format(Strings.SlowBasis, Busy, Full), 12, secondary: true) },
        });
    }

    /// <summary>Appelé à chaque relevé tant que l'écran est visible.</summary>
    public async void Refresh()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            if (await Task.Run(_watch.Read) is { } programs) (_programs, _verdict.Text) = (programs, string.Join("\n", Verdict(programs, Load(HardwareKind.Memory, "Memory"), Load(HardwareKind.Storage, "Total Activity"))));
            Show();
        }
        catch (SafetyException e) { (_programs, _verdict.Text) = ([], e.Message); Show(); }
        finally { _reading = false; }
    }

    private float? Load(HardwareKind kind, string name) =>
        _monitor.Sensors.Where(s => s.Reading.Kind == kind && s.Reading.Unit == SensorUnit.Load && s.Reading.Name == name).Max(s => s.Reading.Value);

    private void Show()
    {
        Func<ProgramLoad, double> order = _sort.SelectedIndex switch { 1 => p => p.Memory, 2 => p => p.Transfer, _ => p => p.Processor };
        var top = _programs.OrderByDescending(order).ThenByDescending(p => p.Memory).Take(Rows).ToList();
        for (var i = 0; i < Rows; i++)
        {
            var program = i < top.Count ? top[i] : null;
            string[] texts = program is null ? ["", "", "", ""] : [Title(program), SensorText.Format("{0:0.0} %", program.Processor), Size(program.Memory), Rate(program.Transfer)];
            for (var c = 0; c < texts.Length; c++) _cells[i][c].Text = texts[c];
            ToolTip.SetTip(_cells[i][0], program is null ? null : texts[0]);
        }
    }

    /// <summary>« Google Chrome · chrome, 23 processus ». Un nom du système est expliqué d'après ce seul nom, et le texte le dit.</summary>
    private static string Title(ProgramLoad program)
    {
        var name = Explained(program);
        return program.Count > 1 ? SensorText.Format(Strings.SlowCount, name, program.Count) : name;
    }

    internal static string Explained(ProgramLoad program)
    {
        var known = Strings.ResourceManager.GetString("Proc_" + program.Process.Replace(' ', '_'));
        return program.Name == program.Process && known is not null ? $"{program.Process} ({known})" : program.Name;
    }

    private static string Size(long bytes) => bytes < 1L << 30 ? SensorText.Value(SensorUnit.SmallData, bytes / 1048576f) : SensorText.Value(SensorUnit.Data, bytes / 1073741824f);

    private static string Rate(double bytes) => SensorText.Value(SensorUnit.Throughput, (float)bytes);

    /// <summary>Une phrase par ressource saturée. Les seuils sont des choix d'AxoLot, écrits dans la carte.</summary>
    internal static List<string> Verdict(IReadOnlyList<ProgramLoad> programs, float? memory, float? disk)
    {
        var lines = new List<string>();
        var processor = programs.Sum(p => p.Processor);
        if (programs.Count == 0) return [Strings.Unavailable];
        if (processor >= Busy && programs.MaxBy(p => p.Processor) is { } busy) lines.Add(SensorText.Format(Strings.SlowProcessor, Math.Min(100, processor), busy.Name, busy.Processor));
        if (memory >= Full && programs.MaxBy(p => p.Memory) is { } big) lines.Add(SensorText.Format(Strings.SlowMemory, memory, big.Name, Size(big.Memory)));
        if (disk >= Full && programs.MaxBy(p => p.Transfer) is { } active) lines.Add(SensorText.Format(Strings.SlowDisk, disk, active.Name, Rate(active.Transfer)));
        return lines.Count > 0 ? lines : [Strings.SlowNothing];
    }
}
