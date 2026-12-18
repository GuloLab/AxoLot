using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Entrées du registre dont le fichier a disparu. Rien n'est coché d'office, et tout s'annule depuis l'historique.</summary>
public sealed class RegistryCleanView : ActionView
{
    private const int MaxNames = 15; // dans la demande d'accord

    private readonly Button _remove;
    private readonly HashSet<string> _selected = [];
    private List<RegistryOrphan>? _found;

    public RegistryCleanView() : this(AxoTheme.Button(Strings.UpdatesSearch, Icons.Refresh, accent: true), new() { IsVisible = false, Classes = { "accent" } }) { }

    private RegistryCleanView(Button search, Button remove) : base(Strings.RegTitle, Strings.RegIntro, search, remove)
    {
        _remove = remove;
        search.Click += (_, _) => Run(SearchAsync);
        remove.Click += (_, _) => Run(RemoveAsync);
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task<string?> SearchAsync()
    {
        _selected.Clear();
        _found = await Task.Run(RegistryOrphans.Find);
        return CareText.Format(Strings.RegFound, _found.Count);
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        Update();
        if (_found is null) List.Children.Add(AxoTheme.Empty(Icons.Archive, Strings.UpdatesReady, Strings.RegReadyText));
        else if (_found.Count == 0) List.Children.Add(Row(Icons.Ok, "AxoStatusReversible", Strings.RegNone, Strings.RegNoneText));
        foreach (var group in (_found ?? []).GroupBy(o => o.Kind)) Show(CareText.Get("Orphan" + group.Key), CareText.Get($"Orphan{group.Key}Text"), group);
        return Task.CompletedTask;
    }

    private void Show(string title, string text, IEnumerable<RegistryOrphan> orphans)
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
            List.Children.Add(Row(Icons.File, "AxoTextSecondary", orphan.Name, CareText.Format(Strings.RegMissing, orphan.File), right));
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
            var results = await ApplyAsync([.. group.Select(o => new ActionRequest(ActionKind.RemoveRegistryEntry, o.Target, null, CareText.Format(Strings.RegAction, o.Name), Risk.Medium, o.Source))],
                admin: group[0].Admin, CareText.Format(Strings.RegConfirm, group.Count, names), messages.Add);
            var done = Done(results, ActionState.Verified);
            _found!.RemoveAll(o => done.Contains(o.Target));
            _selected.ExceptWith(done);
        }
        return messages.Count > 0 ? string.Join("\n", messages) : null;
    }
}
