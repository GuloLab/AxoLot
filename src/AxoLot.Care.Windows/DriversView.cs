using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Périphériques en erreur, pilotes proposés par Windows Update, puis pilotes installés. Aucune recherche en ligne sans demande.</summary>
public sealed class DriversView : ActionView
{
    private const int MaxRows = 100; // au-delà, la recherche est plus utile qu'une longue liste

    private readonly TextBox _filter = new() { PlaceholderText = Strings.SystemSearch, Width = 240 };
    private readonly CheckBox _windows = new() { Content = Strings.SystemShowWindows };
    private readonly StackPanel _rows = new() { Spacing = 10 };
    private List<DriverInfo> _installed = [];
    private List<DeviceProblem> _problems = [];
    private List<DriverUpdate>? _drivers;
    private string? _error;
    private int _firmware;
    private bool _restart;

    public DriversView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true), AxoTheme.Button(Strings.UpdatesWindows, Icons.Windows)) { }

    private DriversView(Button search, Button windows) : base(Strings.SystemDrivers, Strings.DriversIntro, windows, search)
    {
        windows.Click += (_, _) => Open("ms-settings:windowsupdate");
        search.Click += (_, _) => Run(SearchAsync);
        AutomationProperties.SetName(_filter, Strings.SystemSearch);
        _filter.TextChanged += (_, _) => ShowInstalled();
        _windows.IsCheckedChanged += (_, _) => ShowInstalled();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Children = { _filter, _windows } };
        Children.Add(AxoTheme.Scroll(new StackPanel { Spacing = 16, Children = { List, Section(Strings.DriversInstalled), filters, _rows } }));
    }

    private async Task<string?> SearchAsync()
    {
        Progress.Show(Strings.UpdatesSearching, Strings.DriversSearching);
        _error = null;
        try
        {
            (_drivers, _firmware) = await Task.Run(() => DriverUpdates.IsDisabled ? throw new SafetyException(Strings.DriversOff) : (DriverUpdates.Search(out var firmware), firmware));
        }
        catch (Exception e) when (CareText.IsExpected(e)) { (_drivers, _error) = (null, e.Message); }
        return CareText.Format(Strings.UpdatesCount, _drivers?.Count ?? 0);
    }

    protected override async Task LoadAsync()
    {
        (_installed, _problems) = await Task.Run(() => (Inventory.Drivers(), Inventory.Problems()));
        List.Children.Clear();
        AddDeviceHelp();

        // Un pilote plus ancien que celui en service ne part jamais avec les autres.
        var newer = _drivers?.Where(d => !d.IsOlder).ToList() ?? [];
        Header(Strings.DriversOffered, newer.Count > 1 ? Action(Strings.DriversAll, Strings.SystemDrivers, () => Run(() => InstallAsync(newer))) : null);
        if (_restart) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.DriversRestart, Strings.DriversRestartText));
        if (_drivers is null && _error is null) List.Children.Add(Row(Icons.Update, "AxoTextSecondary", Strings.UpdatesReady, Strings.DriversReadyText));
        else if (_drivers is not { Count: > 0 }) List.Children.Add(Nothing(_error, Strings.DriversNone, Strings.DriversNoneText));
        foreach (var driver in _drivers ?? []) List.Children.Add(DriverRow(driver));
        if (_firmware > 0) List.Children.Add(AxoTheme.Text(CareText.Format(Strings.DriversFirmware, _firmware), 13, secondary: true));
        ShowInstalled();
    }

    private void ShowInstalled()
    {
        var rows = InstalledRows();
        _rows.Children.Clear();
        _rows.Children.Add(AxoTheme.Text(CareText.Format(rows.Count > MaxRows ? Strings.SystemLimit : Strings.SystemCount, rows.Count, MaxRows), 13, secondary: true));
        foreach (var row in rows.Take(MaxRows)) _rows.Children.Add(row());
    }

    private List<Func<Control>> InstalledRows() => [.. _installed
        .Where(d => (_windows.IsChecked == true || d.Provider?.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) != true) && Contains(_filter.Text, d.Device, d.Provider, d.Class))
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
        if (Inventory.Maker() is { } maker)
            List.Children.Add(Row(Icons.Info, "AxoAccent", Strings.SystemDriverHelp, Strings.SystemDriverHelpText, Action(Strings.SystemMakerSite, maker.Maker, () => Open(maker.Url))));
    }

    private Border DriverRow(DriverUpdate driver)
    {
        var size = CareText.Format(Strings.DriversSize, CareText.Size(driver.Size));
        var details = $"{Installed(driver)} → {CareText.Format("{0:d}", driver.Date)}\n{string.Join(" · ", new[] { driver.Current?.Device, driver.Provider, size }.Where(t => !string.IsNullOrEmpty(t)))}";
        var install = Action(Strings.DriversInstall, driver.Title, () => Run(() => InstallAsync([driver])));
        return driver.IsOlder
            ? Row(Icons.Cpu, "AxoTextSecondary", driver.Title, details, AxoTheme.Badge(Strings.DriversOlder, "AxoStatusPartial"), install)
            : Row(Icons.Cpu, "AxoAccent", driver.Title, details, install);
    }

    private static string Installed(DriverUpdate driver) => driver.Current is not { Version.Length: > 0 } now ? Strings.DriversMissing
        : now.Date is { } date ? CareText.Format("{0} ({1:d})", now.Version, date) : now.Version;

    private async Task<string?> InstallAsync(IReadOnlyList<DriverUpdate> drivers)
    {
        string? message = null;
        var results = await ApplyAsync([.. drivers.Select(d => new ActionRequest(ActionKind.UpdateDriver, d.Id, d.HardwareId,
                CareText.Format(Strings.DriversAction, d.Title), Risk.High, DriverUpdates.Source))], admin: true,
            CareText.Format(Strings.DriversConfirm, string.Join("\n", drivers.Select(d => $"• {d.Title}{Strings.Colon}{Installed(d)} → {CareText.Format("{0:d}", d.Date)}"))), text => message = text);
        // Une installation en erreur a quand même eu lieu : la proposer encore ne servirait à rien.
        var done = Done(results, ActionState.Verified, ActionState.Conflict);
        _drivers = _drivers!.Where(d => !done.Contains(d.Id)).ToList();
        if (done.Count > 0) _restart = await Task.Run(() => DriverUpdates.RestartNeeded);
        return message;
    }
}
