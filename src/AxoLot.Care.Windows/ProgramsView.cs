using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Programmes et place qu'ils prennent. Désinstallation par l'éditeur, puis recherche des dossiers restants dans le profil.</summary>
public sealed class ProgramsView : ActionView
{
    private readonly TextBox _search = new() { PlaceholderText = Strings.ProgramsSearch, Width = 240 };
    private readonly ComboBox _sort = new() { ItemsSource = new[] { Strings.ProgramsByName, Strings.ProgramsBySize }, SelectedIndex = 0 };
    private Dictionary<string, AppUsage>? _usage;
    private readonly StackPanel _leftovers = new() { Spacing = 8 };
    private List<InstalledProgram> _programs = [];

    public ProgramsView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private ProgramsView(Button refresh) : base(Strings.ProgramsTab, Strings.ProgramsIntro, refresh)
    {
        refresh.Click += (_, _) => Run(() =>
        {
            _usage = null;
            return Task.FromResult<string?>(null);
        });
        AutomationProperties.SetName(_sort, Strings.ProgramsSort);
        _sort.SelectionChanged += (_, _) => Run();
        AutomationProperties.SetName(_search, Strings.ProgramsSearch);
        _search.TextChanged += (_, _) => Show();
        var filters = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new(0, 0, 0, 12), Children = { _search, _sort } };
        SetDock(filters, Dock.Top);
        Children.Add(filters);
        Children.Add(AxoTheme.Scroll(new StackPanel { Spacing = 16, Children = { _leftovers, List } }));
    }

    protected override async Task LoadAsync()
    {
        _programs = await Task.Run(InstalledPrograms.Read);
        // Mesurée seulement si on la demande : elle lit chaque dossier de programme.
        if (_sort.SelectedIndex == 1) _usage ??= await Task.Run(() => AppSpace.Measure().ToDictionary(a => a.Key));
        Show();
    }

    private void Show()
    {
        List.Children.Clear();
        var usage = _sort.SelectedIndex == 1 ? _usage : null;
        var shown = _programs.Where(p => Contains(_search.Text, p.Name, p.Publisher)).OrderByDescending(p => usage?.GetValueOrDefault(p.Key)?.Total ?? 0).ToList();
        List.Children.Add(AxoTheme.Text(CareText.Format(Strings.ProgramsCount, shown.Count)
            + (usage is null ? "" : " " + CareText.Format(Strings.ProgramsTotal, CareText.Size(usage.Values.Sum(a => a.Total)))), 13, secondary: true));
        foreach (var program in shown)
        {
            var place = usage?.GetValueOrDefault(program.Key);
            string?[] facts = [program.Publisher, program.Version, place is null && program.Size > 0 ? CareText.Size(program.Size) : null,
                program.Date is { } date ? CareText.Format(Strings.ProgramsDate, date.ToDateTime(default)) : null];
            string?[] parts = [place is { Program: > 0 } ? CareText.Format(place.Announced ? Strings.AppSpaceAnnounced : Strings.AppSpaceProgram, CareText.Size(place.Program)) : null,
                place is { Data: > 0 } ? CareText.Format(Strings.AppSpaceData, CareText.Size(place.Data)) : null];
            var right = new List<Control>();
            if (place?.Folder is { } folder) right.Add(Action(Strings.DiskOpen, program.Name, () => DiskUsage.Reveal(folder)));
            right.Add(Action(Strings.ProgramsRemove, program.Name, () => Run(() => RemoveAsync(program))));
            if (usage is not null)
            {
                var size = AxoTheme.Text(place is null ? "—" : CareText.Size(place.Total), 14, weight: Avalonia.Media.FontWeight.SemiBold);
                (size.MinWidth, size.TextAlignment) = (76, Avalonia.Media.TextAlignment.Right);
                right.Add(size);
            }
            List.Children.Add(Row(Icons.App, "AxoTextSecondary", program.Name, string.Join(" · ", facts.OfType<string>()) + string.Concat(parts.OfType<string>().Select((p, i) => (i == 0 ? "\n" : " · ") + p)), [.. right]));
        }
    }

    private async Task<string?> RemoveAsync(InstalledProgram program)
    {
        string? message = null;
        var results = await ApplyAsync([new(ActionKind.UninstallProgram, program.Key, null, CareText.Format(Strings.ProgramsAction, program.Name),
            Risk.High, InstalledProgram.Source)], admin: false, CareText.Format(Strings.ProgramsConfirm, program.Name, program.Command), text => message = text);
        if (results?[0].State != ActionState.Verified) return message;

        var found = await Task.Run(() => Leftovers.Find(program, InstalledPrograms.Read()));
        _leftovers.Children.Clear();
        if (found.Count == 0) return CareText.Format(Strings.LeftoversNone, program.Name);
        _leftovers.Children.Add(Section(CareText.Format(Strings.LeftoversTitle, program.Name)));
        _leftovers.Children.Add(AxoTheme.Text(Strings.LeftoversText, 13, secondary: true));
        foreach (var folder in found)
        {
            Border? row = null;
            row = Row(Icons.Folder, "AxoStatusPartial", folder.Path, CareText.Format(Strings.LeftoversSize, folder.Files.Count, CareText.Size(folder.Files.Sum(f => f.Size))),
                Action(Strings.LeftoversMove, folder.Path, () => Run(async () =>
                {
                    var text = await MoveAsync(folder, program.Name);
                    if (text is not null) _leftovers.Children.Remove(row!);
                    return text;
                })));
            _leftovers.Children.Add(row);
        }
        return message;
    }

    /// <summary>Fichier par fichier en quarantaine : tout revient à sa place depuis l'historique.</summary>
    private async Task<string?> MoveAsync(LeftoverFolder folder, string program)
    {
        if (folder.Files.Count == 0) return Strings.LeftoversEmpty;
        if (!await CareText.AskAsync(this, CareText.Format(Strings.LeftoversConfirm, folder.Path, folder.Files.Count, CareText.Size(folder.Files.Sum(f => f.Size))))) return null;
        var results = await Task.Run(() =>
        {
            var engine = WindowsSafety.CreateUserEngine(folder.Path);
            return engine.Execute(engine.Preview(folder.Files.Select(f => new ActionRequest(ActionKind.QuarantineFile, f.Path, null,
                CareText.Format(Strings.LeftoversAction, program), Risk.Medium, Strings.LeftoversSource))).Confirm());
        });
        return CareText.Report(results, folder.Files.Count, ActionState.Verified);
    }
}
