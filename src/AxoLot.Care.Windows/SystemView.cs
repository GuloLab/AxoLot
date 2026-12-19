using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Services, ou tâches planifiées.</summary>
public sealed class SystemView : ActionView
{
    private const int MaxRows = 100; // au-delà, la recherche est plus utile qu'une longue liste

    private static readonly ServiceStart[] Starts = [ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled];

    private readonly bool _showTasks;
    private readonly TextBox _search = new() { PlaceholderText = Strings.SystemSearch, Width = 240 };
    private readonly CheckBox _windows = new() { Content = Strings.SystemShowWindows };
    private List<ServiceInfo> _services = [];
    private List<ScheduledTask> _tasks = [];

    public SystemView(bool tasks) : this(tasks, AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private SystemView(bool tasks, Button refresh) : base(tasks ? Strings.SystemTasks : Strings.SystemServices, tasks ? Strings.TasksIntro : Strings.ServicesIntro, refresh)
    {
        _showTasks = tasks;
        _windows.IsVisible = !tasks; // les tâches de Windows ne sont jamais proposées
        refresh.Click += (_, _) => Run();
        AutomationProperties.SetName(_search, Strings.SystemSearch);
        _search.TextChanged += (_, _) => Show();
        _windows.IsCheckedChanged += (_, _) => Show();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(0, 0, 0, 12), Children = { _search, _windows } };
        SetDock(filters, Dock.Top);
        Children.Add(filters);
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override async Task LoadAsync()
    {
        if (_showTasks) _tasks = await Task.Run(ScheduledTasks.Read);
        else _services = await Task.Run(Inventory.Services);
        Show();
    }

    private void Show()
    {
        List.Children.Clear();
        var rows = _showTasks ? TaskRows() : ServiceRows();
        List.Children.Add(AxoTheme.Text(CareText.Format(rows.Count > MaxRows ? Strings.SystemLimit : Strings.SystemCount, rows.Count, MaxRows), 13, secondary: true));
        foreach (var row in rows.Take(MaxRows)) List.Children.Add(row());
    }

    private List<Func<Control>> ServiceRows() => [.. _services
        .Where(s => (_windows.IsChecked == true || !s.IsWindows) && Contains(_search.Text, s.Name, s.Title, s.Description))
        .Select(s => (Func<Control>)(() => ServiceRow(s)))];

    private Border ServiceRow(ServiceInfo service)
    {
        var details = service.Name + (service.Description is { } text ? " · " + text : "");
        var state = AxoTheme.Badge(service.Running ? Strings.SystemRunning : Strings.SystemStopped, service.Running ? "AxoStatusReversible" : "AxoTextSecondary");
        if (service.Locked) return Row(Icons.Expert, "AxoTextSecondary", service.Title, details, state, AxoTheme.Badge(Strings.SystemLocked));

        var start = new ComboBox { ItemsSource = Starts.Select(StartName).ToArray(), SelectedIndex = Array.IndexOf(Starts, service.Start), MinWidth = 170 };
        AutomationProperties.SetName(start, CareText.Format(Strings.SystemStartOf, service.Title));
        // Pas à chaque flèche du clavier : seulement quand la liste se referme sur un autre choix.
        start.DropDownClosed += (_, _) =>
        {
            if (start.SelectedIndex < 0 || Starts[start.SelectedIndex] is var wanted && wanted == service.Start) return;
            var description = CareText.Format(Strings.SystemServiceAction, service.Title, StartName(service.Start), StartName(wanted));
            Run(() => ApplyAsync([new(ActionKind.SetServiceStartMode, service.Name, wanted.ToString(), description, service.IsWindows ? Risk.High : Risk.Medium, Inventory.ServiceSource)],
                admin: true, description + "\n\n" + (service.IsWindows ? Strings.SystemWindowsWarning : Strings.SystemServiceText)));
        };
        return Row(Icons.Expert, "AxoAccent", service.Title, details, state, start);
    }

    private static string StartName(ServiceStart start) => CareText.Get("Start" + start);

    private List<Func<Control>> TaskRows() =>
        [.. _tasks.Where(t => Contains(_search.Text, t.Title, t.Path, t.Author, t.Command)).Select(t => (Func<Control>)(() => TaskRow(t)))];

    private Border TaskRow(ScheduledTask task)
    {
        var toggle = new ToggleSwitch { IsChecked = task.Enabled };
        AutomationProperties.SetName(toggle, task.Title is null ? task.Path : $"{task.Title} ({task.Path})");
        var description = CareText.Format(task.Enabled ? Strings.SystemTaskOff : Strings.SystemTaskOn, task.Title is null ? task.Path : $"{task.Title} ({task.Path})");
        toggle.IsCheckedChanged += (_, _) => Run(() => ApplyAsync(
            [new(ActionKind.SetTaskEnabled, task.Path, (!task.Enabled).ToString(), description, Risk.Medium, ScheduledTasks.Source)], admin: true, description + "\n" + task.Command));
        string?[] facts = [task.Title is null ? null : task.Path, task.Author, task.NextRun is { } next ? CareText.Format(Strings.SystemNextRun, next) : null];
        return Row(Icons.Clock, task.Enabled ? "AxoAccent" : "AxoTextSecondary", task.Title ?? task.Path,
            (string.Join(" · ", facts.Where(f => !string.IsNullOrEmpty(f))) + "\n" + task.Command).Trim(), toggle);
    }
}
