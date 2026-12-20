using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AxoLot.UI;

/// <summary>Version, confidentialité et licences des éléments livrés avec AxoLot.</summary>
public sealed class AboutView : DockPanel
{
    public AboutView(params Control[] extra)
    {
        var header = AxoTheme.Header(Strings.AboutTab, AxoTheme.Text(Strings.SettingsPrivacy, 13, secondary: true));
        SetDock(header, Dock.Top);
        Children.Add(header);
        var sections = new StackPanel { Spacing = 14 };
        sections.Children.AddRange([.. extra, Card(), Updates()]);
        Children.Add(AxoTheme.Scroll(sections));
    }

    /// <param name="extra">Réglages d'AxoCare, trop peu nombreux pour un écran à part.</param>
    public static Page Page(params Func<Control>[] extra) =>
        new(Strings.AboutTab, Icons.Info, Menus.Settings, () => new AboutView([.. extra.Select(e => e())]));

    /// <summary>Version de l'application lancée : Linux et Windows n'avancent pas ensemble.</summary>
    public static string Version { get; } = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    /// <summary>Installe une version depuis cette fenêtre. Null quand ce programme ne sait pas le faire : il ouvre alors la page de la version.</summary>
    public static Func<string, Control>? InstallUpdate { get; set; }

    /// <summary>Version trouvée à l'ouverture par la vérification que l'utilisateur a activée.</summary>
    internal static string? Found { get; set; }

    private const string Support = "axolot@gulolab.fr";

    private static Border Card()
    {
        var support = AxoTheme.OpenButton(string.Format(Strings.AboutSupport, Support), "mailto:" + Support);
        support.HorizontalAlignment = HorizontalAlignment.Left;
        var files = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Document(Strings.AboutGuide, "guide.html"), Document(Strings.AboutLicences, "LICENCES.txt") } };
        return Section(string.Format(Strings.SettingsAbout, Version),
            AxoTheme.Text(Strings.SettingsPrivacy, 13), AxoTheme.Text(Strings.SettingsCredits, 13, secondary: true), files, support);
    }

    /// <summary>Seul accès à Internet d'AxoLot lui-même : sur un clic, ou à l'ouverture si l'utilisateur l'a activé.</summary>
    private static Border Updates()
    {
        var status = AxoTheme.Text(Strings.ReleaseText, 13, secondary: true);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var check = AxoTheme.Button(Strings.ReleaseCheck, Icons.Update);
        check.HorizontalAlignment = HorizontalAlignment.Left;
        var found = new StackPanel { Spacing = 12 };
        void Show(string? newer)
        {
            found.Children.Clear();
            status.Text = newer is null ? Strings.ReleaseNone : string.Format(Strings.ReleaseFound, newer);
            if (newer is null) return;
            if (InstallUpdate is not null) found.Children.Add(InstallUpdate(newer));
            var page = AxoTheme.OpenButton(Strings.ReleaseOpen, Core.Releases.PageOf(newer));
            page.HorizontalAlignment = HorizontalAlignment.Left;
            found.Children.Add(page);
        }
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            try { Show(await Core.Releases.NewerAsync(Version)); }
            catch (Core.SafetyException e) { status.Text = e.Message; }
            check.IsEnabled = true;
        };
        if (Found is not null) Show(Found);

        var toggle = new ToggleSwitch { IsChecked = Core.UpdateCheck.Shared.On, VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0) };
        AutomationProperties.SetName(toggle, Strings.UpdateAuto);
        toggle.IsCheckedChanged += (_, _) => Core.UpdateCheck.Shared.On = toggle.IsChecked == true;
        SetDock(toggle, Dock.Right);
        return Section(Strings.UpdateTitle, status, found, check, new DockPanel { Children = { toggle, AxoTheme.Text(Strings.UpdateAutoText, 13, secondary: true) } });
    }

    /// <summary>Français, anglais ou langue de Windows. Les noms de langue ne se traduisent pas.</summary>
    public static Border Language()
    {
        string?[] codes = [null, "fr", "en"];
        var choice = new ComboBox { ItemsSource = new[] { Strings.LanguageAuto, "Français", "English" }, MinWidth = 170, VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0) };
        AutomationProperties.SetName(choice, Strings.LanguageTitle);
        choice.SelectedIndex = Array.IndexOf(codes, Core.Language.Choice);
        choice.SelectionChanged += (_, _) => Core.Language.Choice = codes[Math.Max(choice.SelectedIndex, 0)];
        SetDock(choice, Dock.Right);
        return Section(Strings.LanguageTitle, new DockPanel { Children = { choice, AxoTheme.Text(Strings.LanguageText, 13, secondary: true) } });
    }

    public static Border Section(string title, params Control[] content)
    {
        var panel = new StackPanel { Spacing = 12, Children = { AxoTheme.Text(title, 16, weight: FontWeight.SemiBold) } };
        panel.Children.AddRange(content);
        return AxoTheme.Card(panel);
    }

    /// <summary>Document livré à côté de l'exe.</summary>
    private static Button Document(string text, string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, file);
        if (OperatingSystem.IsMacOS()) path = Path.Combine(AppContext.BaseDirectory, "..", "Resources", file);
        var button = AxoTheme.OpenButton(text, path);
        button.IsVisible = File.Exists(path);
        return button;
    }
}
