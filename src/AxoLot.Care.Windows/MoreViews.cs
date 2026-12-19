using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Entrées ajoutées au clic droit par des programmes : un interrupteur par entrée, rien n'est supprimé.</summary>
public sealed class ContextMenuView : ActionView
{
    public ContextMenuView() : base(Strings.ContextTitle, Strings.ContextIntro) => Children.Add(AxoTheme.Scroll(List));

    protected override async Task LoadAsync()
    {
        var entries = await Task.Run(ContextMenus.Read);
        List.Children.Clear();
        if (entries.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.ContextNone, Strings.ContextNoneText));
        foreach (var entry in entries)
        {
            var places = string.Join(", ", entry.Places.Select(Place).Distinct());
            var description = CareText.Format(entry.Hidden ? Strings.ContextShow : Strings.ContextHide, entry.Title);
            var toggle = new ToggleSwitch { IsChecked = !entry.Hidden };
            AutomationProperties.SetName(toggle, entry.Title);
            toggle.IsCheckedChanged += (_, _) => Run(() => ApplyAsync([.. entry.Set(!entry.Hidden, description)], entry.Admin, description + "\n" + entry.File));
            Control[] right = entry.Admin ? [AxoTheme.Badge(Strings.RegEveryone), toggle] : [toggle];
            List.Children.Add(Row(Icons.App, entry.Hidden ? "AxoTextSecondary" : "AxoAccent", entry.Title, $"{places}\n{entry.File}", right));
        }
    }

    private static string Place(string key) => key switch
    {
        "*" => Strings.ContextFiles,
        "AllFilesystemObjects" => Strings.ContextAll,
        @"Directory\Background" => Strings.ContextBackground,
        "Drive" => Strings.ContextDrives,
        _ => Strings.ContextFolders,
    };
}

/// <summary>Qui peut recevoir des connexions. Lecture seule : les changements se font dans Windows.</summary>
public sealed class FirewallView : ActionView
{
    public FirewallView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh), AxoTheme.Button(Strings.FirewallOpen, Icons.Shield)) { }

    private FirewallView(Button refresh, Button open) : base(Strings.FirewallTitle, Strings.FirewallIntro, open, refresh)
    {
        refresh.Click += (_, _) => Run();
        open.Click += (_, _) => Open(Path.Combine(Environment.SystemDirectory, "wf.msc"));
        Children.Add(AxoTheme.Scroll(List));
    }

    protected override async Task LoadAsync()
    {
        var rules = await Task.Run(FirewallRules.Read);
        List.Children.Clear();
        foreach (var group in rules.GroupBy(r => r.Issue))
        {
            var fine = group.Key == FirewallIssue.None;
            List.Children.Add(Section(CareText.Get("Firewall" + group.Key)));
            List.Children.Add(AxoTheme.Text(CareText.Get($"Firewall{group.Key}Text"), 13, secondary: true));
            foreach (var rule in group)
                List.Children.Add(Row(fine ? Icons.App : Icons.Warning, fine ? "AxoTextSecondary" : "AxoStatusPartial", rule.Name,
                    (rule.Program ?? Strings.FirewallAnyProgram) + (rule.Ports.Length > 0 ? "\n" + CareText.Format(Strings.FirewallPorts, rule.Ports) : ""),
                    rule.Public ? [AxoTheme.Badge(Strings.FirewallPublic, "AxoStatusPartial")] : []));
        }
        if (rules.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.FirewallEmpty, Strings.FirewallEmptyText));
        List.Children.Add(AxoTheme.Text(CareText.Format(Strings.WearSourceLine, FirewallRules.Source), 12, secondary: true));
    }
}

/// <summary>Place prise par chaque programme : son dossier, puis ses données dans le profil.</summary>
public sealed class AppSpaceView : ActionView
{
    private List<AppUsage>? _apps;

    public AppSpaceView() : this(AxoTheme.Button(Strings.DiskScan, Icons.Disk, accent: true)) { }

    private AppSpaceView(Button measure) : base(Strings.AppSpaceTitle, Strings.AppSpaceIntro, measure)
    {
        measure.Click += (_, _) => Run(MeasureAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> MeasureAsync()
    {
        _apps = await Task.Run(() => AppSpace.Measure());
        return CareText.Format(Strings.AppSpaceFound, _apps.Count, CareText.Size(_apps.Sum(a => a.Total)));
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        if (_apps is null) List.Children.Add(AxoTheme.Empty(Icons.Disk, Strings.UpdatesReady, Strings.AppSpaceReady));
        foreach (var app in _apps ?? [])
        {
            string?[] facts = [app.Program > 0 ? CareText.Format(app.Announced ? Strings.AppSpaceAnnounced : Strings.AppSpaceProgram, CareText.Size(app.Program)) : null, app.Data > 0 ? CareText.Format(Strings.AppSpaceData, CareText.Size(app.Data)) : null];
            var size = AxoTheme.Text(CareText.Size(app.Total), 14, weight: Avalonia.Media.FontWeight.SemiBold);
            (size.MinWidth, size.TextAlignment) = (76, Avalonia.Media.TextAlignment.Right);
            var remove = Action(Strings.ProgramsRemove, app.Name, () => ProgramsView.Show(app.Name));
            Control[] right = app.Folder is { } folder ? [Action(Strings.DiskOpen, app.Name, () => DiskView.Reveal(folder)), remove, size] : [remove, size];
            List.Children.Add(Row(Icons.App, "AxoTextSecondary", app.Name, string.Join(" · ", facts.OfType<string>()), right));
        }
        return Task.CompletedTask;
    }
}
