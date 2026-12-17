using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;

namespace AxoKit.UI;

/// <summary>Un écran principal, affichable seul ou dans le lanceur.</summary>
public sealed record Module(string Name, Func<Control> CreateView);

public sealed class AxoApp(string title, IReadOnlyList<Module> modules) : Application
{
    public static int Run(string[] args, string title, params Module[] modules) =>
        AppBuilder.Configure(() => new AxoApp(title, modules))
            .UsePlatformDetect()
            // Le rendu logiciel suffit à ces écrans : près de 70 Mo de RAM en moins, et la carte graphique reste en veille.
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        Resources.MergedDictionaries.Add(new ResourceInclude((Uri?)null) { Source = new("avares://AxoKit.UI/AxoBrandTokens.axaml") });
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources
        {
            Accent = (Color)this.FindResource(title switch { "AxoCare" => "AxoCareMintColor", "AxoPulse" => "AxoPulseCyanColor", _ => "AxoBrandCoralColor" })!,
            RegionColor = Color.Parse("#090C12"),
        };
        Styles.Add(fluent);
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Window
            {
                Title = title,
                Icon = LoadIcon(title),
                Width = 1100,
                Height = 780,
                MinWidth = 640,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = BuildContent(modules),
            };
        base.OnFrameworkInitializationCompleted();
    }

    public static WindowIcon LoadIcon(string app) => new(AssetLoader.Open(new($"avares://AxoKit.UI/Icons/{app}.ico")));

    /// <summary>Affiche un autre module de la même fenêtre, et au besoin l'un de ses onglets.</summary>
    public static void Open(Control from, string module, int? tab = null)
    {
        if (from.FindAncestorOfType<TabControl>() is not { } tabs
            || tabs.Items.OfType<TabItem>().FirstOrDefault(t => Equals(t.Header, module)) is not { } item) return;
        if (tab is { } index && item.Content is TabControl inner) inner.SelectedIndex = index;
        tabs.SelectedItem = item;
        item.Focus(); // le clavier suit l'écran affiché
    }

    private static Control BuildContent(IReadOnlyList<Module> modules) =>
        modules.Count == 1
            ? modules[0].CreateView()
            : new TabControl
            {
                ItemsSource = modules
                    .Select(m => new TabItem { Header = m.Name, Content = m.CreateView() })
                    .ToList(),
            };
}
