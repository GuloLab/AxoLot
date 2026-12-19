using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;
using Avalonia.Controls;

namespace AxoLot.Care;

/// <summary>Version de Windows installée, sa fin de support, et passage à une version plus récente par Windows Update.</summary>
public sealed class WindowsVersionView : ActionView
{
    private List<WindowsVersion>? _offers;
    private string? _error;
    private bool _restart;

    public WindowsVersionView() : this(AxoTheme.Button(Strings.UpdatesWindows, Icons.Windows), AxoTheme.Button(Strings.CleanScan, Icons.Refresh, accent: true)) { }

    private WindowsVersionView(Button windows, Button search) : base(new ScreenTitle(Strings.VersionTab, Strings.VersionTitle), Strings.VersionIntro, windows, search)
    {
        windows.Click += (_, _) => Open("ms-settings:windowsupdate");
        search.Click += (_, _) => Run(SearchAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> SearchAsync()
    {
        Progress.Show(Strings.UpdatesSearching, Strings.DriversSearching);
        _error = null;
        try { _offers = await Task.Run(WindowsUpgrade.Search); }
        catch (Exception e) when (CareText.IsExpected(e)) { (_offers, _error) = (null, e.Message); }
        return CareText.Format(Strings.UpdatesCount, _offers?.Count ?? 0);
    }

    protected override async Task LoadAsync()
    {
        var (windows, pinned, obstacle) = await Task.Run(() => (WindowsSupport.Current(), WindowsSupport.PinnedVersion(), WindowsUpgrade.Obstacle()));
        List.Children.Clear();
        List.Children.Add(Section(Strings.VersionInstalled));
        var ended = windows.End < DateOnly.FromDateTime(DateTime.Now);
        List.Children.Add(Row(Icons.Windows, ended ? "AxoStatusPartial" : "AxoStatusReversible", windows.Name,
            windows.End is { } end ? CareText.Format(Strings.CheckWindowsProof, windows.Name, end.ToDateTime(default), WindowsSupport.Source) : CareText.Format(Strings.CheckWindowsUnknown, windows.Name)));
        if (pinned is not null) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.VersionPinned, CareText.Format(Strings.CheckWindowsPinned, pinned)));

        List.Children.Add(Section(Strings.VersionOffered));
        if (_restart) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.DriversRestart, Strings.VersionRestart));
        else if (obstacle is not null) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.VersionBlocked, obstacle));
        if (_offers is null && _error is null) List.Children.Add(Row(Icons.Update, "AxoTextSecondary", Strings.UpdatesReady, Strings.VersionReady));
        else if (_offers is not { Count: > 0 }) List.Children.Add(Nothing(_error, Strings.VersionNone, Strings.VersionNoneText));
        foreach (var offer in _restart ? [] : _offers ?? [])
            List.Children.Add(Row(Icons.Windows, "AxoAccent", offer.Title, CareText.Format(Strings.VersionFrom, WindowsUpgrade.Current, offer.Version),
                Action(Strings.VersionInstall, offer.Title, () => Run(() => InstallAsync(offer)))));
        // Seule autre voie donnée par Microsoft. AxoLot ouvre la page et ne télécharge rien lui-même.
        if (_offers is { Count: 0 } && WindowsUpgrade.IsNewer(WindowsSupport.Newest, WindowsUpgrade.Current))
            List.Children.Add(Row(Icons.Globe, "AxoTextSecondary", CareText.Format(Strings.VersionAssistant, WindowsSupport.Newest), Strings.VersionAssistantText,
                Action(Strings.RecoveryOpen, Strings.VersionAssistantPage, () => Open(WindowsUpgrade.Assistant))));
        List.Children.Add(Section(Strings.RecoveryBack));
        if (WindowsSupport.IsRecoveryHidden) List.Children.Add(Row(Icons.Warning, "AxoStatusPartial", Strings.VersionBack, Strings.VersionBackHidden));
        else List.Children.Add(Row(Icons.Undo, "AxoAccent", Strings.VersionBack, Strings.VersionBackText, Action(Strings.RecoveryOpen, Strings.VersionBack, () => Open("ms-settings:recovery"))));
    }

    private async Task<string?> InstallAsync(WindowsVersion offer)
    {
        string? message = null;
        var results = await ApplyAsync([new(ActionKind.UpgradeWindows, offer.Id, offer.Version, CareText.Format(Strings.VersionAction, offer.Version), Risk.High, WindowsUpgrade.Source)], admin: true,
            CareText.Format(Strings.VersionConfirm, WindowsUpgrade.Current, offer.Version), text => message = text);
        if (results?[0].State != ActionState.Verified) return message;
        _restart = true;
        return Strings.VersionRestart;
    }
}
