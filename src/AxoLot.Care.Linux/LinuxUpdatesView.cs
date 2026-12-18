using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.Linux;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Mises à jour de la distribution, pilotes compris. Aucune recherche sans demande : elle utilise le réseau.</summary>
public sealed class LinuxUpdatesView : ActionView
{
    private const int Named = 12;

    private List<PackageUpdate>? _updates;
    private string? _warning;
    private bool _restart;

    public LinuxUpdatesView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true)) { }

    private LinuxUpdatesView(Button search) : base(Strings.UpdatesTitle, Strings.LinuxUpdatesIntro, search)
    {
        search.Click += (_, _) => Run(SearchAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> SearchAsync()
    {
        Progress.Show(Strings.UpdatesSearching, Strings.LinuxUpdatesSearching);
        _updates = null;
        var (packages, warning) = await LinuxElevatedClient.SearchPackagesAsync();
        (_updates, _warning) = ([.. packages], warning);
        return CareText.Format(Strings.UpdatesCount, _updates.Count);
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        if (_restart || PackageManager.RestartNeeded) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.LinuxRestart, Strings.LinuxRestartText));
        if (_updates is null)
        {
            List.Children.Add(AxoTheme.Empty(Icons.Update, Strings.UpdatesReady, Strings.LinuxUpdatesReady));
            return Task.CompletedTask;
        }
        if (_warning is not null) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.LinuxUpdatesWarning, _warning));
        if (_updates.Count == 0)
        {
            if (_warning is null) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.LinuxUpdatesNone, Strings.LinuxUpdatesNoneText));
            return Task.CompletedTask;
        }
        if (_updates.Count > 1)
        {
            var all = AxoTheme.Button($"{Strings.UpdatesAll} ({_updates.Count})", Icons.Update, accent: true);
            var every = _updates;
            all.Click += (_, _) => Run(() => UpdateAsync(every));
            List.Children.Add(all);
        }
        Show(Strings.LinuxUpdatesDrivers, Icons.Cpu, [.. _updates.Where(u => PackageManager.IsDriver(u.Name))]);
        Show(Strings.LinuxUpdatesOthers, Icons.Package, [.. _updates.Where(u => !PackageManager.IsDriver(u.Name))]);
        return Task.CompletedTask;
    }

    private void Show(string title, string icon, List<PackageUpdate> updates)
    {
        if (updates.Count == 0) return;
        List.Children.Add(Section($"{title} ({updates.Count})"));
        foreach (var update in updates)
            List.Children.Add(Row(icon, "AxoAccent", update.Name, $"{update.Version} → {update.Available}",
                Action(Strings.UpdatesOne, update.Name, () => Run(() => UpdateAsync([update])))));
    }

    /// <summary>Une seule action pour toute la liste : apt et dnf résolvent les paquets ensemble, jamais un par un.</summary>
    private async Task<string?> UpdateAsync(List<PackageUpdate> updates)
    {
        var drivers = updates.Any(u => PackageManager.IsDriver(u.Name));
        var names = string.Join(", ", updates.Take(Named).Select(u => u.Name)) + (updates.Count > Named ? "…" : "");
        var description = updates is [var one] ? CareText.Format(Strings.UpdatesAction, one.Name, one.Version, one.Available) : CareText.Format(Strings.LinuxUpdatesAction, updates.Count, names);
        var lines = string.Join("\n", updates.Take(Named).Select(u => $"• {u.Name}{Strings.Colon}{u.Version} → {u.Available}"))
            + (updates.Count > Named ? "\n" + CareText.Format(Strings.LinuxUpdatesMore, updates.Count - Named) : "");
        string? message = null;
        var results = await ApplyAsync([new(ActionKind.UpgradePackage, PackageManager.Current ?? "", string.Join(' ', updates.Select(u => $"{u.Id}={u.Available}")), description,
            drivers ? Risk.High : Risk.Medium, PackageManager.Source)], admin: true, CareText.Format(Strings.LinuxUpdatesConfirm, updates.Count, lines, PackageManager.Current == "apt" ? Strings.LinuxUpdatesApt : Strings.LinuxUpdatesDnf), text => message = text);
        if (results is not [{ State: ActionState.Verified }]) return message;
        _restart |= drivers;
        _updates = [.. _updates!.Except(updates)];
        return message;
    }
}
