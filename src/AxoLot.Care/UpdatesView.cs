using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Programmes par winget, pilotes par Windows Update. Aucune recherche sans demande : elle utilise le réseau.</summary>
public sealed class UpdatesView : ActionView
{
    private List<PackageUpdate>? _updates;
    private List<DriverUpdate>? _drivers;
    private string? _updatesError, _driversError;
    private int _unreadable, _firmware;
    private bool _restart;

    public UpdatesView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true), AxoTheme.Button(Strings.UpdatesWindows, Icons.Windows)) { }

    private UpdatesView(Button search, Button windows) : base(Strings.UpdatesTitle, Strings.UpdatesIntro, windows, search)
    {
        windows.Click += (_, _) => Open("ms-settings:windowsupdate");
        search.Click += (_, _) => Run(SearchAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    /// <summary>Les deux recherches avancent ensemble, et l'échec de l'une laisse l'autre.</summary>
    private async Task<string?> SearchAsync()
    {
        Progress.Show(Strings.UpdatesSearching, Strings.UpdatesSearchingText);
        (_updatesError, _driversError) = (null, null);
        var programs = Task.Run(() => (Winget.Updates(out var unreadable), unreadable));
        var drivers = Task.Run(() => DriverUpdates.IsDisabled ? throw new SafetyException(Strings.DriversOff) : (DriverUpdates.Search(out var firmware), firmware));
        try { (_updates, _unreadable) = await programs; }
        catch (Exception e) when (CareText.IsExpected(e)) { (_updates, _updatesError) = (null, e.Message); }
        Progress.Show(Strings.UpdatesSearching, Strings.DriversSearching);
        try { (_drivers, _firmware) = await drivers; }
        catch (Exception e) when (CareText.IsExpected(e)) { (_drivers, _driversError) = (null, e.Message); }
        return CareText.Format(Strings.UpdatesCount, (_updates?.Count ?? 0) + (_drivers?.Count ?? 0));
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        if (_updates is null && _drivers is null && _updatesError is null)
        {
            List.Children.Add(AxoTheme.Empty(Icons.Update, Strings.UpdatesReady, Strings.UpdatesReadyText));
            return Task.CompletedTask;
        }

        Header(Strings.UpdatesPrograms, _updates?.Count > 1 ? Action(Strings.UpdatesAll, Strings.UpdatesPrograms, () => Run(() => UpdateAsync(_updates))) : null);
        if (_updates is not { Count: > 0 }) List.Children.Add(Nothing(_updatesError, Strings.UpdatesNone, Strings.UpdatesNoneText));
        foreach (var update in _updates ?? [])
            List.Children.Add(Row(Icons.Package, "AxoAccent", update.Name, $"{update.Id}\n{update.Version} → {update.Available}",
                Action(Strings.UpdatesOne, update.Name, () => Run(() => UpdateAsync([update])))));
        if (_unreadable > 0) List.Children.Add(AxoTheme.Text(CareText.Format(Strings.UpdatesUnreadable, _unreadable), 13, secondary: true));

        // Un pilote plus ancien que celui en service ne part jamais avec les autres.
        var newer = _drivers?.Where(d => !d.IsOlder).ToList() ?? [];
        Header(Strings.SystemDrivers, newer.Count > 1 ? Action(Strings.DriversAll, Strings.SystemDrivers, () => Run(() => InstallAsync(newer))) : null);
        if (_restart) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.DriversRestart, Strings.DriversRestartText));
        if (_drivers is not { Count: > 0 }) List.Children.Add(Nothing(_driversError, Strings.DriversNone, Strings.DriversNoneText));
        foreach (var driver in _drivers ?? []) List.Children.Add(DriverRow(driver));
        if (_firmware > 0) List.Children.Add(AxoTheme.Text(CareText.Format(Strings.DriversFirmware, _firmware), 13, secondary: true));
        return Task.CompletedTask;
    }

    private void Header(string title, Control? action)
    {
        var header = new DockPanel();
        if (action is not null)
        {
            DockPanel.SetDock(action, Dock.Right);
            header.Children.Add(action);
        }
        header.Children.Add(Section(title));
        List.Children.Add(header);
    }

    private static Border Nothing(string? error, string title, string text) =>
        error is null ? Row(Icons.Ok, "AxoStatusReversible", title, text) : Row(Icons.Warning, "AxoStatusPartial", Strings.UpdatesFailed, error);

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

    private async Task<string?> UpdateAsync(IReadOnlyList<PackageUpdate> updates)
    {
        string? message = null;
        var results = await ApplyAsync([.. updates.Select(u => new ActionRequest(ActionKind.UpgradePackage, u.Id, u.Available,
                CareText.Format(Strings.UpdatesAction, u.Name, u.Version, u.Available), Risk.Medium, Winget.Source))], admin: false,
            CareText.Format(Strings.UpdatesConfirm, string.Join("\n", updates.Select(u => $"• {u.Name}{Strings.Colon}{u.Version} → {u.Available}"))), text => message = text);
        var done = Done(results, ActionState.Verified);
        _updates = _updates!.Where(u => !done.Contains(u.Id)).ToList();
        return message;
    }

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

    private static HashSet<string> Done(IReadOnlyList<JournalEntry>? results, params ActionState[] states) =>
        results?.Where(r => states.Contains(r.State)).Select(r => r.Request.Target).ToHashSet() ?? [];
}
