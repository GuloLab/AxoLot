using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Désinstallation par le programme de l'éditeur, puis recherche de ses dossiers restants dans le profil.</summary>
public sealed class ProgramsView : ActionView
{
    private readonly TextBox _search = new() { PlaceholderText = Strings.ProgramsSearch, Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 12) };
    private static string? _wanted;
    private readonly StackPanel _leftovers = new() { Spacing = 8 };
    private List<InstalledProgram> _programs = [];

    public ProgramsView() : this(AxoTheme.Button(Strings.Refresh, Icons.Refresh)) { }

    private ProgramsView(Button refresh) : base(Strings.ProgramsTitle, Strings.ProgramsIntro, refresh)
    {
        refresh.Click += (_, _) => Run();
        AutomationProperties.SetName(_search, Strings.ProgramsSearch);
        _search.TextChanged += (_, _) => Show();
        SetDock(_search, Dock.Top);
        Children.Add(_search);
        Children.Add(AxoTheme.Scroll(new StackPanel { Spacing = 16, Children = { _leftovers, List } }));
    }

    /// <summary>Ouvre l'écran sur un programme. Rien n'est désinstallé sans la confirmation habituelle.</summary>
    internal static void Show(string program)
    {
        _wanted = program;
        AxoApp.Open(Strings.ProgramsTab);
    }

    protected override async Task LoadAsync()
    {
        if (_wanted is not null) (_search.Text, _wanted) = (_wanted, null);
        _programs = await Task.Run(InstalledPrograms.Read);
        Show();
    }

    private void Show()
    {
        List.Children.Clear();
        var shown = _programs.Where(p => Contains(_search.Text, p.Name, p.Publisher)).ToList();
        List.Children.Add(AxoTheme.Text(CareText.Format(Strings.ProgramsCount, shown.Count), 13, secondary: true));
        foreach (var program in shown)
        {
            string?[] facts = [program.Publisher, program.Version, program.Size > 0 ? CareText.Size(program.Size) : null,
                program.Date is { } date ? CareText.Format(Strings.ProgramsDate, date.ToDateTime(default)) : null];
            List.Children.Add(Row(Icons.App, "AxoTextSecondary", program.Name, string.Join(" · ", facts.Where(f => f is not null)),
                Action(Strings.ProgramsRemove, program.Name, () => Run(() => RemoveAsync(program)))));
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
