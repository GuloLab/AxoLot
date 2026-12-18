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
        sections.Children.AddRange([.. extra, Card()]);
        Children.Add(AxoTheme.Scroll(sections));
    }

    /// <summary>Pour AxoCare, dont les quelques réglages tiennent sur cet écran.</summary>
    public static Page Page(params Func<Control>[] extra) =>
        new(Strings.AboutTab, Icons.Info, null, () => new AboutView([.. extra.Select(e => e())]), AtBottom: true);

    public static Border Card()
    {
        var files = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Document(Strings.AboutGuide, "guide.html"), Document(Strings.AboutLicences, "LICENCES.txt") } };
        // Version de l'application lancée : Linux et Windows n'avancent pas ensemble.
        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        return Section(string.Format(Strings.SettingsAbout, version),
            AxoTheme.Text(Strings.SettingsPrivacy, 13), AxoTheme.Text(Strings.SettingsCredits, 13, secondary: true), files);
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
