using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;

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
        var licences = new Expander { Header = Strings.AboutLicences, HorizontalAlignment = HorizontalAlignment.Stretch };
        licences.Expanding += (_, _) => licences.Content ??= new StackPanel
        {
            Spacing = 16, Children = { Licence("Fonts/Outfit-OFL.txt"), Licence("Icons/Lucide-LICENSE.txt") },
        };
        var version = typeof(AboutView).Assembly.GetName().Version!.ToString(3);
        return Section(string.Format(CultureInfo.GetCultureInfo("fr-FR"), Strings.SettingsAbout, version),
            AxoTheme.Text(Strings.SettingsPrivacy, 13), AxoTheme.Text(Strings.SettingsCredits, 13, secondary: true), licences);
    }

    public static Border Section(string title, params Control[] content)
    {
        var panel = new StackPanel { Spacing = 12, Children = { AxoTheme.Text(title, 16, weight: FontWeight.SemiBold) } };
        panel.Children.AddRange(content);
        return AxoTheme.Card(panel);
    }

    private static TextBlock Licence(string file)
    {
        using var reader = new StreamReader(AssetLoader.Open(new($"avares://AxoLot.UI/{file}")));
        var text = AxoTheme.Text(reader.ReadToEnd(), 12, secondary: true);
        text.FontFamily = AxoTheme.CodeFont;
        return text;
    }
}
