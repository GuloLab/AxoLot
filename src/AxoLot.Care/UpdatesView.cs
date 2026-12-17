using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Mises à jour d'applications par winget. Aucune recherche sans demande : elle utilise le réseau.</summary>
public sealed class UpdatesView : ActionView
{
    private readonly Button _all = AxoTheme.Button(Strings.UpdatesAll, Icons.Update);
    private List<PackageUpdate>? _updates;
    private int _unreadable;

    public UpdatesView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true), AxoTheme.Button(Strings.UpdatesWindows, Icons.Windows)) { }

    private UpdatesView(Button search, Button windows) : base(Strings.UpdatesTitle, Strings.UpdatesIntro, windows, search)
    {
        windows.Click += (_, _) => Open("ms-settings:windowsupdate");
        search.Click += (_, _) => Run(SearchAsync);
        _all.Click += (_, _) => Run(() => UpdateAsync(_updates!));
        _all.Margin = new(0, 0, 0, 12);
        SetDock(_all, Dock.Top);
        Children.Add(_all);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> SearchAsync()
    {
        (_updates, _unreadable) = await Task.Run(() => (Winget.Updates(out var unreadable), unreadable));
        return _updates.Count == 0 ? Strings.UpdatesNone : CareText.Format(Strings.UpdatesCount, _updates.Count);
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        _all.IsVisible = _updates?.Count > 1;
        if (_updates is not { Count: > 0 })
            List.Children.Add(AxoTheme.Empty(_updates is null ? Icons.Update : Icons.Ok, _updates is null ? Strings.UpdatesReady : Strings.UpdatesNone, Strings.UpdatesReadyText));
        foreach (var update in _updates ?? [])
            List.Children.Add(Row(Icons.Package, "AxoAccent", update.Name, $"{update.Id}\n{update.Version} → {update.Available}",
                Action(Strings.UpdatesOne, update.Name, () => Run(() => UpdateAsync([update])))));
        if (_unreadable > 0) List.Children.Add(AxoTheme.Text(CareText.Format(Strings.UpdatesUnreadable, _unreadable), 13, secondary: true));
        return Task.CompletedTask;
    }

    private async Task<string?> UpdateAsync(IReadOnlyList<PackageUpdate> updates)
    {
        string? message = null;
        var results = await ApplyAsync([.. updates.Select(u => new ActionRequest(ActionKind.UpgradePackage, u.Id, u.Available,
                CareText.Format(Strings.UpdatesAction, u.Name, u.Version, u.Available), Risk.Medium, Winget.Source))], admin: false,
            CareText.Format(Strings.UpdatesConfirm, string.Join("\n", updates.Select(u => $"• {u.Name}{Strings.Colon}{u.Version} → {u.Available}"))), text => message = text);
        var done = results?.Where(r => r.State == ActionState.Verified).Select(r => r.Request.Target).ToHashSet() ?? [];
        _updates = _updates!.Where(u => !done.Contains(u.Id)).ToList();
        return message;
    }
}
