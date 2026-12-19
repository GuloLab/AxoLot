using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Entrées du registre et raccourcis dont le fichier a disparu. Rien n'est coché d'office, et tout s'annule depuis l'historique.</summary>
public sealed class RegistryCleanView : ActionView
{
    private sealed record Entry(string Group, string Icon, string Target, string Name, string File, bool Admin, ActionRequest Request);

    private const int MaxNames = 15; // dans la demande d'accord

    private readonly Button _remove;
    private readonly HashSet<string> _selected = [];
    private List<Entry>? _found;

    public RegistryCleanView() : this(AxoTheme.Button(Strings.CleanRescan, Icons.Refresh), new() { IsVisible = false, Classes = { "accent" } }) { }

    private RegistryCleanView(Button search, Button remove) : base(Strings.RegTab, Strings.RegIntro + " " + Strings.RegReadyText, search, remove)
    {
        _remove = remove;
        search.Click += (_, _) => Run(SearchAsync);
        remove.Click += (_, _) => Run(RemoveAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private static List<Entry> Find() =>
    [
        .. Shortcuts.Find().Select(s => new Entry("OrphanShortcut", Icons.Copy, s.Path, Path.GetFileNameWithoutExtension(s.Path), s.File, s.Admin,
            new(ActionKind.QuarantineShortcut, s.Path, null, CareText.Format(Strings.ShortcutAction, Path.GetFileNameWithoutExtension(s.Path)), Risk.Low, Shortcuts.Source))),
        .. RegistryOrphans.Find().Select(o => new Entry("Orphan" + o.Kind, Icons.File, o.Target, o.Name, o.File, o.Admin,
            new(ActionKind.RemoveRegistryEntry, o.Target, null, CareText.Format(Strings.RegAction, o.Name), Risk.Medium, o.Source))),
    ];

    private async Task<string?> SearchAsync()
    {
        _selected.Clear();
        _found = await Task.Run(Find);
        return CareText.Format(Strings.RegFound, _found.Count);
    }

    protected override async Task LoadAsync()
    {
        _found ??= await Task.Run(Find);
        List.Children.Clear();
        Update();
        if (_found.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.RegNone, Strings.RegNoneText));
        foreach (var group in _found.GroupBy(o => o.Group)) Show(CareText.Get(group.Key), CareText.Get(group.Key + "Text"), group);
    }

    private void Show(string title, string text, IEnumerable<Entry> orphans)
    {
        var boxes = new List<CheckBox>();
        Header(title, Action(Strings.RegAll, title, () =>
        {
            var check = boxes.Exists(b => b.IsChecked != true);
            foreach (var box in boxes) box.IsChecked = check;
        }));
        List.Children.Add(AxoTheme.Text(text, 13, secondary: true));
        foreach (var orphan in orphans)
        {
            var box = new CheckBox { IsChecked = _selected.Contains(orphan.Target), MinWidth = 0 };
            AutomationProperties.SetName(box, orphan.Name);
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _selected.Add(orphan.Target);
                else _selected.Remove(orphan.Target);
                Update();
            };
            boxes.Add(box);
            Control[] right = orphan.Admin ? [AxoTheme.Badge(Strings.RegEveryone), box] : [box];
            List.Children.Add(Row(orphan.Icon, "AxoTextSecondary", orphan.Name, CareText.Format(Strings.RegMissing, orphan.File), right));
        }
    }

    private void Update()
    {
        _remove.IsVisible = _selected.Count > 0;
        AxoTheme.SetContent(_remove, CareText.Format(Strings.RegRemove, _selected.Count), Icons.Trash);
    }

    /// <summary>Un accord pour les entrées du compte, un autre pour celles de tous les comptes, qui demandent les droits admin.</summary>
    private async Task<string?> RemoveAsync()
    {
        var messages = new List<string>();
        foreach (var group in _found!.Where(o => _selected.Contains(o.Target)).GroupBy(o => o.Admin).OrderBy(g => g.Key).Select(g => g.ToList()).ToList())
        {
            var names = string.Join("\n", group.Take(MaxNames).Select(o => $"• {o.Name}{Strings.Colon}{o.File}")) + (group.Count > MaxNames ? "\n…" : "");
            var results = await ApplyAsync([.. group.Select(o => o.Request)],
                admin: group[0].Admin, CareText.Format(Strings.RegConfirm, group.Count, names), messages.Add);
            var done = Done(results, ActionState.Verified);
            _found!.RemoveAll(o => done.Contains(o.Target));
            _selected.ExceptWith(done);
        }
        return messages.Count > 0 ? string.Join("\n", messages) : null;
    }
}
