using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Programmes par winget. Aucune recherche sans demande : elle utilise le réseau.</summary>
public sealed class UpdatesView : ActionView
{
    private List<PackageUpdate>? _updates;
    private string? _error;
    private int _unreadable;

    public UpdatesView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true)) { }

    private UpdatesView(Button search) : base(Strings.UpdatesTitle, Strings.UpdatesIntro, search)
    {
        search.Click += (_, _) => Run(SearchAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> SearchAsync()
    {
        Progress.Show(Strings.UpdatesSearching, Strings.UpdatesPrograms);
        _error = null;
        try { (_updates, _unreadable) = await Task.Run(() => (Winget.Updates(out var unreadable), unreadable)); }
        catch (Exception e) when (CareText.IsExpected(e)) { (_updates, _error) = (null, e.Message); }
        return CareText.Format(Strings.UpdatesCount, _updates?.Count ?? 0);
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        if (_updates is null && _error is null)
        {
            List.Children.Add(AxoTheme.Empty(Icons.Update, Strings.UpdatesReady, Strings.UpdatesReadyText));
            return Task.CompletedTask;
        }

        Header(Strings.UpdatesPrograms, _updates?.Count > 1 ? Action(Strings.UpdatesAll, Strings.UpdatesPrograms, () => Run(() => UpdateAsync(_updates))) : null);
        if (_updates is not { Count: > 0 }) List.Children.Add(Nothing(_error, Strings.UpdatesNone, Strings.UpdatesNoneText));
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
        var done = Done(results, ActionState.Verified);
        _updates = _updates!.Where(u => !done.Contains(u.Id)).ToList();
        return message;
    }
}
