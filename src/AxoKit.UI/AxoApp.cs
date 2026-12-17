using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AxoKit.UI;

/// <summary>Un écran principal, affichable seul ou dans le lanceur.</summary>
public sealed record Module(string Name, Func<Control> CreateView);

public sealed class AxoApp(string title, IReadOnlyList<Module> modules) : Application
{
    public static int Run(string[] args, string title, params Module[] modules) =>
        AppBuilder.Configure(() => new AxoApp(title, modules))
            .UsePlatformDetect()
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new Window
            {
                Title = title,
                Width = 1100,
                Height = 700,
                MinWidth = 640,
                MinHeight = 420,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = BuildContent(modules),
            };
        base.OnFrameworkInitializationCompleted();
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
