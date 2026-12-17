using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Vue expert : services, tâches planifiées et pilotes.</summary>
public sealed class SystemView : ActionView
{
    private const int MaxRows = 100; // au-delà, la recherche est plus utile qu'une longue liste
    private const int Services = 0, Tasks = 1;

    private static readonly ServiceStart[] Starts = [ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled];

    private readonly ComboBox _kind = new() { ItemsSource = new[] { Strings.SystemServices, Strings.SystemTasks, Strings.SystemDrivers }, SelectedIndex = Services, MinWidth = 190 };
    private readonly TextBox _search = new() { PlaceholderText = Strings.SystemSearch, Width = 240 };
    private readonly CheckBox _windows = new() { Content = Strings.SystemShowWindows };
    private List<ServiceInfo> _services = [];
    private List<ScheduledTask> _tasks = [];
    private List<DriverInfo> _drivers = [];
    private List<DeviceProblem> _problems = [];

    public SystemView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private SystemView(Button refresh) : base(Strings.SystemTitle, Strings.SystemIntro, refresh)
    {
        refresh.Click += (_, _) => Run();
        AutomationProperties.SetName(_kind, Strings.SystemTitle);
        _kind.SelectionChanged += (_, _) => Run();
        AutomationProperties.SetName(_search, Strings.SystemSearch);
        _search.TextChanged += (_, _) => Show();
        _windows.IsCheckedChanged += (_, _) => Show();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(0, 0, 0, 12), Children = { _kind, _search, _windows } };
        SetDock(filters, Dock.Top);
        Children.Add(filters);
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override async Task LoadAsync()
    {
        switch (_kind.SelectedIndex)
        {
            case Services: _services = await Task.Run(Inventory.Services); break;
            case Tasks: _tasks = await Task.Run(ScheduledTasks.Read); break;
            default: (_drivers, _problems) = await Task.Run(() => (Inventory.Drivers(), Inventory.Problems())); break;
        }
        Show();
    }

    private void Show()
    {
        List.Children.Clear();
        _windows.IsVisible = _kind.SelectedIndex != Tasks; // les tâches de Windows ne sont jamais proposées
        var rows = _kind.SelectedIndex switch { Services => ServiceRows(), Tasks => TaskRows(), _ => DriverRows() };
        if (_kind.SelectedIndex > Tasks) AddDeviceHelp();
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
        [.. _tasks.Where(t => Contains(_search.Text, t.Path, t.Author, t.Command)).Select(t => (Func<Control>)(() => TaskRow(t)))];

    private Border TaskRow(ScheduledTask task)
    {
        var toggle = new ToggleSwitch { IsChecked = task.Enabled };
        AutomationProperties.SetName(toggle, task.Path);
        var description = CareText.Format(task.Enabled ? Strings.SystemTaskOff : Strings.SystemTaskOn, task.Path);
        toggle.IsCheckedChanged += (_, _) => Run(() => ApplyAsync(
            [new(ActionKind.SetTaskEnabled, task.Path, (!task.Enabled).ToString(), description, Risk.Medium, ScheduledTasks.Source)], admin: true, description + "\n" + task.Command));
        string?[] facts = [task.Author, task.NextRun is { } next ? CareText.Format(Strings.SystemNextRun, next) : null];
        return Row(Icons.Clock, task.Enabled ? "AxoAccent" : "AxoTextSecondary", task.Path,
            (string.Join(" · ", facts.Where(f => !string.IsNullOrEmpty(f))) + "\n" + task.Command).Trim(), toggle);
    }

    private List<Func<Control>> DriverRows() => [.. _drivers
        .Where(d => (_windows.IsChecked == true || d.Provider?.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) != true) && Contains(_search.Text, d.Device, d.Provider, d.Class))
        .Select(d => (Func<Control>)(() =>
        {
            string?[] facts = [d.Provider, d.Version, d.Date is { } date ? CareText.Format("{0:d}", date) : null, d.Class];
            return Row(Icons.Cpu, "AxoTextSecondary", d.Device, string.Join(" · ", facts.Where(f => !string.IsNullOrEmpty(f))),
                AxoTheme.Badge(d.Signed ? Strings.StartupSigned : Strings.StartupUnsigned, d.Signed ? "AxoStatusReversible" : "AxoStatusPartial"));
        }))];

    /// <summary>Périphériques en erreur d'abord, puis les seules sources de pilotes conseillées.</summary>
    private void AddDeviceHelp()
    {
        foreach (var problem in _problems)
            List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", problem.Name, CareText.Format(Strings.SystemProblem, problem.Code),
                Action(Strings.SystemExplain, problem.Name, () => Open(Inventory.DeviceCodes))));
        if (_problems.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.SystemNoProblem, Strings.SystemNoProblemText));
        var update = Action(Strings.SystemDriverUpdate, "Windows Update", () => Open("ms-settings:windowsupdate-optionalupdates"));
        Control[] links = Inventory.Maker() is { } maker ? [Action(Strings.SystemMakerSite, maker.Maker, () => Open(maker.Url)), update] : [update];
        List.Children.Add(Row(Icons.Update, "AxoAccent", Strings.SystemDriverHelp, Strings.SystemDriverHelpText, links));
    }
}
