using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Selection;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <param name="targets">Fichiers visés, ou actions du journal : ce que l'écran transmet au moteur de sécurité.</param>
internal sealed class PickItem(string path, string label, long size, DateTime date, IReadOnlyList<string> targets)
{
    public string Path => path;
    public string Label => label;
    public long Size => size;
    public DateTime Date => date;
    public IReadOnlyList<string> Targets => targets;
}

/// <summary>Une source d'espace et ses éléments. La sélection vit ici : trier ou filtrer ne la perd pas.</summary>
internal sealed class PickGroup(string name, string note, string icon, IReadOnlyList<PickItem> items)
{
    public string Name => name;
    public string Note => note;
    public string Icon => icon;
    public IReadOnlyList<PickItem> Items => items;
    public HashSet<PickItem> Selected { get; } = [];
    public IEnumerable<PickItem> Chosen => items.Where(Selected.Contains);
    /// <summary>Règle de nettoyage à l'origine du groupe, ou null pour des fichiers personnels.</summary>
    public CleaningRule? Rule { get; init; }
    public string? Tag { get; init; }
    /// <summary>Texte en tête du détail, comme la source de la règle.</summary>
    public string? Details { get; init; }
    /// <summary>Raison qui empêche de cocher, relue à la demande. Null : rien ne l'empêche.</summary>
    public Func<string?>? Block { get; init; }
    public string? Blocked { get; set; }
    /// <summary>Montre l'élément dans l'explorateur du système.</summary>
    public Action<string>? Reveal { get; init; }

    public void Select(IEnumerable<PickItem> some, bool on)
    {
        if (on && Blocked is null) Selected.UnionWith(some);
        else Selected.ExceptWith(some);
    }
}

/// <param name="Extra">Lignes sans case, après les groupes.</param>
internal sealed record PickSection(string Title, string Note, IReadOnlyList<PickGroup> Groups, IReadOnlyList<Control>? Extra = null);

/// <summary>Sections, sources et éléments à cocher, à trois états, avec recherche, tri et barre d'actions toujours visible.</summary>
internal sealed class PickList : DockPanel
{
    private readonly TextBox _search = new() { PlaceholderText = Strings.PickSearch, Width = 300 };
    private readonly ComboBox _sort = new() { ItemsSource = new[] { Strings.PickBySize, Strings.PickByAge, Strings.PickByName }, SelectedIndex = 0 };
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly TextBlock _summary = AxoTheme.Text("", 14, weight: FontWeight.SemiBold);
    private readonly HashSet<PickGroup> _open = [];
    private readonly List<Action> _refresh = [];
    private IReadOnlyList<PickSection> _sections = [];
    private bool _busy;

    /// <param name="actions">Boutons de la barre du bas, du moins au plus engageant.</param>
    public PickList(params Control[] actions)
    {
        AutomationProperties.SetName(_search, Strings.PickSearch);
        AutomationProperties.SetName(_sort, Strings.PickSort);
        AutomationProperties.SetLiveSetting(_summary, AutomationLiveSetting.Polite);
        _search.TextChanged += (_, _) => Rebuild();
        _sort.SelectionChanged += (_, _) => Rebuild();
        var tools = new WrapPanel { ItemSpacing = 12, LineSpacing = 8, Margin = new Thickness(0, 0, 0, 12), Children = { _search, _sort } };
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.AddRange(actions);
        _summary.VerticalAlignment = VerticalAlignment.Center;
        var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 16, Children = { _summary, buttons } };
        Grid.SetColumn(buttons, 1);
        var bar = AxoTheme.Card(line);
        (bar.Padding, bar.Margin) = (new Thickness(18, 10), new Thickness(0, 12, 0, 0));
        SetDock(tools, Dock.Top);
        SetDock(bar, Dock.Bottom);
        Children.AddRange([tools, bar, AxoTheme.Scroll(_rows)]);
    }

    /// <summary>La sélection a changé.</summary>
    public event Action? Changed;

    public IEnumerable<PickGroup> Groups => _sections.SelectMany(s => s.Groups);

    public void Show(IReadOnlyList<PickSection> sections)
    {
        _sections = sections;
        _open.IntersectWith(Groups);
        Rebuild();
    }

    /// <summary>Éléments montrés : tous si le nom de la source répond à la recherche, sinon ceux dont le chemin y répond.</summary>
    internal static List<PickItem> Visible(PickGroup group, string? search, int sort)
    {
        var text = (search ?? "").Trim();
        bool Has(string value) => value.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        var shown = text.Length == 0 || Has(group.Name) || Has(group.Tag ?? "") ? group.Items : group.Items.Where(i => Has(i.Path));
        return [.. sort switch
        {
            1 => shown.OrderBy(i => i.Date),
            2 => shown.OrderBy(i => i.Label, StringComparer.CurrentCultureIgnoreCase),
            _ => shown.OrderByDescending(i => i.Size),
        }];
    }

    /// <summary>Coché, décoché, ou en partie.</summary>
    internal static bool? State(IEnumerable<(PickGroup Group, List<PickItem> Items)> shown)
    {
        var (any, all) = (false, true);
        foreach (var (group, items) in shown.Where(g => g.Group.Blocked is null))
            foreach (var item in items)
                if (group.Selected.Contains(item)) any = true;
                else all = false;
        return any ? all ? true : null : false;
    }

    private void Rebuild()
    {
        _rows.Children.Clear();
        _refresh.Clear();
        foreach (var section in _sections)
        {
            var shown = section.Groups.Select(g => (Group: g, Items: Visible(g, _search.Text, _sort.SelectedIndex))).Where(g => g.Items.Count > 0 || (g.Group.Items.Count == 0 && string.IsNullOrWhiteSpace(_search.Text)));
            var groups = (_sort.SelectedIndex switch
            {
                1 => shown.OrderBy(g => g.Items.Count == 0 ? DateTime.MaxValue : g.Items[0].Date),
                2 => shown.OrderBy(g => g.Group.Name, StringComparer.CurrentCultureIgnoreCase),
                _ => shown.OrderByDescending(g => g.Items.Sum(i => i.Size)),
            }).ToList();
            var extra = string.IsNullOrWhiteSpace(_search.Text) ? section.Extra ?? [] : [];
            if (groups.Count + extra.Count == 0) continue;
            _rows.Children.Add(Heading(section, groups));
            foreach (var (group, items) in groups) _rows.Children.Add(Row(group, items));
            _rows.Children.AddRange(extra);
        }
        if (_rows.Children.Count == 0) _rows.Children.Add(AxoTheme.Card(AxoTheme.Text(Strings.PickEmpty, 13, secondary: true)));
        Refresh();
    }

    private void Refresh()
    {
        _busy = true;
        foreach (var refresh in _refresh) refresh();
        _busy = false;
        var chosen = Groups.SelectMany(g => g.Chosen).ToList();
        _summary.Text = chosen.Count == 0 ? Strings.PickNone : CareText.Format(Strings.PickChosen, chosen.Sum(i => i.Targets.Count), CareText.Size(chosen.Sum(i => i.Size)));
        Changed?.Invoke();
    }

    /// <summary>Case à trois états. Un clic coche tout, ou décoche si tout l'était déjà. Seuls les éléments montrés sont concernés.</summary>
    private CheckBox Box(string name, IReadOnlyList<(PickGroup Group, List<PickItem> Items)> shown)
    {
        var box = new CheckBox { MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        box.Click += (_, _) =>
        {
            var on = State(shown) != true;
            foreach (var (group, items) in shown) group.Select(items, on);
            Refresh();
        };
        _refresh.Add(() => (box.IsChecked, box.IsEnabled) = (State(shown), shown.Any(g => g.Group.Blocked is null && g.Items.Count > 0)));
        return box;
    }

    private DockPanel Heading(PickSection section, List<(PickGroup Group, List<PickItem> Items)> groups)
    {
        var total = groups.Sum(g => g.Items.Sum(i => i.Size));
        var head = new DockPanel { Margin = new Thickness(15, _rows.Children.Count > 0 ? 18 : 2, 8, 2) };
        if (groups.Exists(g => g.Items.Count > 0))
        {
            var box = Box($"{section.Title}, {CareText.Size(total)}", groups);
            box.Margin = new Thickness(0, 0, 14, 0);
            var size = AxoTheme.Text(CareText.Size(total), 16, weight: FontWeight.SemiBold);
            size.VerticalAlignment = VerticalAlignment.Center;
            SetDock(box, Dock.Left);
            SetDock(size, Dock.Right);
            head.Children.AddRange([box, size]);
        }
        head.Children.Add(new StackPanel { Spacing = 2, Children = { AxoTheme.Text(section.Title, 16, weight: FontWeight.SemiBold), AxoTheme.Text(section.Note, 12, secondary: true) } });
        return head;
    }

    private Border Row(PickGroup group, List<PickItem> items)
    {
        var bytes = CareText.Size(items.Sum(i => i.Size));
        var box = Box($"{group.Name}, {bytes}", [(group, items)]);
        var chevron = new ContentControl { VerticalAlignment = VerticalAlignment.Center, IsVisible = items.Count > 0 };
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { AxoTheme.Text(group.Name, 14, weight: FontWeight.SemiBold), AxoTheme.Text(group.Note, 12, secondary: true) } };
        if (group.Blocked is { } reason) text.Children.Add(AxoTheme.Text("⚠ " + reason, 13));
        var size = AxoTheme.Text(bytes, 14, weight: FontWeight.SemiBold);
        (size.MinWidth, size.TextAlignment, size.VerticalAlignment, size.IsVisible) = (76, TextAlignment.Right, VerticalAlignment.Center, items.Count > 0);
        var count = AxoTheme.Badge(CareText.Format(Strings.CleanFiles, items.Sum(i => i.Targets.Count)));
        count.IsVisible = items.Count > 0;
        var line = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto,Auto"), ColumnSpacing = 12 };
        Control[] cells = [chevron, AxoTheme.Icon(group.Icon, 18, AxoTheme.Brush("AxoAccent")), text, count, size];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            line.Children.Add(cells[i]);
        }
        var open = new ToggleButton { Content = line, Classes = { "plain" }, Padding = new Thickness(8), IsChecked = _open.Contains(group), IsHitTestVisible = items.Count > 0, Focusable = items.Count > 0 };
        AutomationProperties.SetName(open, CareText.Format(Strings.CleanDetailsOf, group.Name));
        var details = new ContentControl { Margin = new Thickness(44, 4, 8, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void Unfold()
        {
            details.IsVisible = open.IsChecked == true;
            chevron.Content = AxoTheme.Icon(details.IsVisible ? Icons.Down : Icons.Right, 14, AxoTheme.Brush("AxoTextSecondary"));
            if (!details.IsVisible) _open.Remove(group);
            else
            {
                _open.Add(group);
                details.Content ??= Details(group, items); // construit à la demande : des milliers de lignes possibles
            }
        }
        open.IsCheckedChanged += (_, _) => Unfold();
        Unfold();
        var panel = new DockPanel();
        SetDock(details, Dock.Bottom);
        SetDock(box, Dock.Left);
        panel.Children.AddRange([details, box]);
        if (group.Blocked is not null)
        {
            var again = new Button { Content = Strings.CleanRecheck, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 4, 0) };
            AutomationProperties.SetName(again, $"{Strings.CleanRecheck}{Strings.Colon}{group.Name}");
            again.Click += (_, _) =>
            {
                group.Blocked = group.Block?.Invoke();
                group.Select(group.Items, group.Blocked is null);
                Rebuild();
            };
            SetDock(again, Dock.Right);
            panel.Children.Add(again);
        }
        panel.Children.Add(open);
        var card = AxoTheme.Card(panel);
        card.Padding = new Thickness(14, 4, 8, 4);
        return card;
    }

    /// <summary>La sélection de la liste sert de coche : Espace, Maj+clic et Ctrl+A viennent avec elle, et seules les lignes visibles sont créées.</summary>
    private StackPanel Details(PickGroup group, List<PickItem> items)
    {
        var list = new ListBox
        {
            MaxHeight = 320, SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle, Classes = { "check" }, ItemsSource = items, IsEnabled = group.Blocked is null,
            ItemTemplate = new FuncDataTemplate<PickItem>((item, _) => item is null ? null : Line(group, item)),
        };
        AutomationProperties.SetName(list, group.Name);
        list.SelectionChanged += (_, e) =>
        {
            if (_busy) return;
            group.Select(e.RemovedItems.OfType<PickItem>(), false);
            group.Select(e.AddedItems.OfType<PickItem>(), true);
            Refresh();
        };
        list.AddHandler(KeyDownEvent, (_, e) => Move(list, e), RoutingStrategies.Tunnel);
        void Sync()
        {
            if (list.Selection.Count == items.Count(group.Selected.Contains) && list.Selection.SelectedItems.OfType<PickItem>().All(group.Selected.Contains)) return;
            using var _ = list.Selection.BatchUpdate();
            list.Selection.Clear();
            for (var i = 0; i < items.Count; i++)
            {
                if (!group.Selected.Contains(items[i])) continue;
                var first = i;
                while (i + 1 < items.Count && group.Selected.Contains(items[i + 1])) i++;
                list.Selection.SelectRange(first, i);
            }
        }
        _refresh.Add(Sync);
        var busy = _busy;
        _busy = true;
        Sync();
        _busy = busy;
        var panel = new StackPanel { Spacing = 8, Children = { list } };
        if (group.Details is { } details) panel.Children.Insert(0, AxoTheme.Text(details, 12, secondary: true));
        return panel;
    }

    /// <summary>Les flèches déplacent le curseur sans rien cocher. Seuls un clic, Espace, Maj et Ctrl+A changent les coches.</summary>
    private static void Move(ListBox list, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { } line) return;
        var (from, last) = (list.IndexFromContainer(line), list.ItemCount - 1);
        int? to = e.Key switch { Key.Up => from - 1, Key.Down => from + 1, Key.PageUp => from - 8, Key.PageDown => from + 8, Key.Home => 0, Key.End => last, _ => null };
        if (to is not { } index) return;
        e.Handled = true;
        index = Math.Clamp(index, 0, last);
        list.ScrollIntoView(index);
        list.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
    }

    private static Grid Line(PickGroup group, PickItem item)
    {
        var label = AxoTheme.Text(item.Label, 12).OneLine();
        (label.TextTrimming, label.VerticalAlignment) = (TextTrimming.LeadingCharacterEllipsis, VerticalAlignment.Center);
        ToolTip.SetTip(label, item.Path);
        var date = AxoTheme.Text(item.Date == default ? "" : CareText.Format("{0:d}", item.Date), 12, secondary: true);
        var size = AxoTheme.Text(CareText.Size(item.Size), 12);
        (date.VerticalAlignment, size.VerticalAlignment, size.TextAlignment, size.MinWidth) = (VerticalAlignment.Center, VerticalAlignment.Center, TextAlignment.Right, 70);
        var line = new Grid { ColumnDefinitions = new("*,Auto,Auto,Auto"), ColumnSpacing = 14, Children = { label, date, size } };
        Grid.SetColumn(date, 1);
        Grid.SetColumn(size, 2);
        if (group.Reveal is { } reveal)
        {
            var show = new Button { Content = Strings.DiskOpen, Classes = { "link" }, FontSize = 12 };
            AutomationProperties.SetName(show, CareText.Format(Strings.DiskOpenOf, item.Path));
            show.Click += (_, _) => reveal(item.Path);
            Grid.SetColumn(show, 3);
            line.Children.Add(show);
        }
        return line;
    }
}
