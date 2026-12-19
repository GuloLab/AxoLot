using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using AxoLot.Core;

namespace AxoLot.UI;

/// <summary>Retrouve un écran par son nom, son menu ou un mot de tous les jours : « lent », « batterie », « place ».</summary>
public static class PageSearch
{
    /// <summary>Mots de chaque écran, par clé de son nom : une ligne « CleanTab|cache temporaire ».</summary>
    public static Dictionary<string, string> Words => Strings.SearchWords.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.Split('|')).ToDictionary(p => p[0], p => p[1]);

    /// <summary>Tous les mots demandés doivent être trouvés, sans tenir compte des accents ni des majuscules. Ceux du nom passent devant.</summary>
    public static List<Page> Find(IEnumerable<Page> pages, string? text)
    {
        var wanted = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var words = Words.ToDictionary(w => Strings.ResourceManager.GetString(w.Key) ?? w.Key, w => w.Value);
        return [.. pages.Where(p => wanted.All(w => Has($"{p.Name} {p.Menu?.Name} {words.GetValueOrDefault(p.Name)}", w)))
            .OrderBy(p => wanted.All(w => Has(p.Name, w)) ? 0 : 1)];
    }

    private static bool Has(string text, string word) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Champ et résultats, sous le bouton de la barre latérale.</summary>
    internal static void Show(Control anchor, IReadOnlyList<Page> pages, Action<string> open)
    {
        var box = new TextBox { PlaceholderText = Strings.SearchHint };
        AutomationProperties.SetName(box, Strings.SearchHint);
        var none = AxoTheme.Text(Strings.SearchNone, 13, secondary: true);
        none.Margin = new Thickness(12, 8);
        var list = new ListBox { MaxHeight = 380 };
        AutomationProperties.SetName(list, Strings.SearchResults);
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft, Content = new StackPanel { Width = 400, Spacing = 8, Margin = new Thickness(4), Children = { box, none, list } } };
        List<Page> found = [];
        void Fill()
        {
            found = Find(pages, box.Text);
            list.ItemsSource = found.Select(Row).ToArray();
            (list.IsVisible, none.IsVisible) = (found.Count > 0, found.Count == 0);
        }
        void Choose(int index)
        {
            if (index < 0 || index >= found.Count) return;
            flyout.Hide();
            open(found[index].Name);
        }
        box.TextChanged += (_, _) => Fill();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Choose(0);
            else if (e.Key == Key.Down && found.Count > 0)
            {
                list.SelectedIndex = 0;
                list.ContainerFromIndex(0)?.Focus(NavigationMethod.Directional);
            }
            else return;
            e.Handled = true;
        };
        // Avant la liste : elle garde Entrée pour elle.
        list.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Choose(list.SelectedIndex);
        }, RoutingStrategies.Tunnel);
        list.Tapped += (_, _) => Choose(list.SelectedIndex);
        flyout.Opened += (_, _) => box.Focus();
        Fill();
        flyout.ShowAt(anchor);
    }

    private static ListBoxItem Row(Page page)
    {
        var menu = AxoTheme.Text(page.Menu?.Name ?? "", 12, secondary: true);
        (menu.VerticalAlignment, menu.Margin) = (VerticalAlignment.Center, new Thickness(12, 0, 0, 0));
        DockPanel.SetDock(menu, Dock.Right);
        var item = new ListBoxItem { Content = new DockPanel { Children = { menu, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { AxoTheme.Icon(page.Icon, 16), AxoTheme.Text(page.Name) } } } } };
        AutomationProperties.SetName(item, page.Menu is { } m ? $"{page.Name}, {m.Name}" : page.Name);
        return item;
    }
}
