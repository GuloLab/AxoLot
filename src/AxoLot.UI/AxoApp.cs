using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using AxoLot.Core;

namespace AxoLot.UI;

/// <summary>Un écran de la barre latérale, créé à sa première visite.</summary>
/// <param name="Group">Titre de la section, ou null en tête de barre.</param>
/// <param name="AtBottom">Rangé en bas de la barre, comme les réglages.</param>
public sealed record Page(string Name, string Icon, string? Group, Func<Control> CreateView, bool AtBottom = false);

public sealed class AxoApp(string title, IReadOnlyList<Page> pages, Func<Window>? notice = null) : Application
{
    private static Shell? _shell;
    private static string? _notice;

    /// <param name="authorize">Demande l'autorisation administrateur. Sans elle, l'application ne s'ouvre pas.</param>
    public static int Run(string[] args, string title, Action authorize, params Page[] pages)
    {
        try { authorize(); }
        catch (SafetyException e)
        {
            RunNotice(title, () =>
            {
                var retry = new Button { Content = Strings.AdminRetry, Classes = { "accent" } };
                retry.Click += (_, _) => Process.Start(Environment.ProcessPath!)?.Dispose();
                return new NoticeWindow(title, string.Format(Strings.AdminRequired, title), e.Message + "\n\n" + Strings.AdminRequiredText, null, retry);
            });
            return 1;
        }
        return Start(() => new(title, pages), args);
    }

    /// <summary>Affiche un seul message, sans la fenêtre principale.</summary>
    public static int RunNotice(string title, Func<Window> window) => Start(() => new(title, [], window), []);

    /// <summary>Rappel permanent en haut de la fenêtre, ou null.</summary>
    public static string? Notice
    {
        get => _notice;
        set
        {
            _notice = value;
            _shell?.ShowNotice();
        }
    }

    private static int Start(Func<AxoApp> create, string[] args) =>
        AppBuilder.Configure(create)
            .UsePlatformDetect()
            // Le rendu logiciel suffit à ces écrans : près de 70 Mo de RAM en moins, et la carte graphique reste en veille.
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
            .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
            .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] })
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        Name = title; // menu de macOS
        Resources.MergedDictionaries.Add(new ResourceInclude((Uri?)null) { Source = new("avares://AxoLot.UI/AxoBrandTokens.axaml") });
        var accent = (Color)this.FindResource(title switch { "AxoCare" => "AxoCareMintColor", "AxoPulse" => "AxoPulseCyanColor", _ => "AxoBrandCoralColor" })!;
        Resources["AxoAccent"] = new SolidColorBrush(accent);
        Resources["AxoAccentSoft"] = new SolidColorBrush(accent, 0.11);
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = accent, RegionColor = Color.Parse("#090C12") };
        Styles.Add(fluent);
        Styles.Add(new StyleInclude((Uri?)null) { Source = new("avares://AxoLot.UI/AxoStyles.axaml") });
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = notice?.Invoke() ?? new Window
            {
                Title = title,
                Icon = LoadIcon(title),
                Width = 1240,
                Height = 820,
                MinWidth = 720,
                MinHeight = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = _shell = new Shell(title, pages),
            };
        base.OnFrameworkInitializationCompleted();
    }

    public static WindowIcon LoadIcon(string app) => new(AssetLoader.Open(new($"avares://AxoLot.UI/Icons/{app}.ico")));

    /// <summary>Affiche un autre écran de la même fenêtre. Sans effet si cet exe ne le contient pas.</summary>
    public static void Open(string page) => _shell?.Open(page);

    /// <summary>Barre latérale et écran courant. Réduite à ses icônes quand la fenêtre est étroite.</summary>
    private sealed class Shell : Grid
    {
        private const double Wide = 228, Narrow = 64;

        private readonly Dictionary<string, RadioButton> _entries = [];
        private readonly Dictionary<Page, Control> _views = [];
        private readonly ContentControl _content = new() { MaxWidth = 1440, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        private readonly List<Control> _labels = [];
        private readonly TextBlock _noticeText = AxoTheme.Text("", 13, weight: FontWeight.SemiBold);
        private readonly Border _noticeBar;

        public Shell(string title, IReadOnlyList<Page> pages)
        {
            ColumnDefinitions = new($"{Wide},*");
            var name = AxoTheme.Title(title, 19);
            var purpose = AxoTheme.Text(title switch { "AxoCare" => Strings.TaglineCare, "AxoPulse" => Strings.TaglinePulse, _ => Strings.TaglineKit }, 11, secondary: true);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, purpose } };
            _labels.Add(names);
            var brand = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 4, 0, 18),
                Children = { new Image { Source = new Bitmap(AssetLoader.Open(new($"avares://AxoLot.UI/Icons/{title}.ico"))), Width = 36, Height = 36 }, names },
            };

            var top = new StackPanel { Spacing = 2 };
            var bottom = new StackPanel { Spacing = 2 };
            foreach (var group in pages.Where(p => !p.AtBottom).GroupBy(p => p.Group))
            {
                if (group.Key is { } key)
                {
                    var heading = AxoTheme.Heading(key);
                    heading.Margin = new Thickness(14, 16, 0, 6);
                    _labels.Add(heading);
                    top.Children.Add(heading);
                }
                foreach (var page in group) top.Children.Add(Entry(page));
            }
            foreach (var page in pages.Where(p => p.AtBottom)) bottom.Children.Add(Entry(page));
            DockPanel.SetDock(brand, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            Children.Add(new Border
            {
                Background = AxoTheme.Brush("AxoBgTile"), BorderBrush = AxoTheme.Brush("AxoBorderSubtle"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(10, 12),
                Child = new DockPanel { Children = { brand, bottom, new ScrollViewer { Content = top } } },
            });
            _noticeBar = new Border { Background = AxoTheme.Brush("AxoBgElevated"), BorderBrush = AxoTheme.Brush("AxoStatusPartial"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 10), Child = _noticeText };
            DockPanel.SetDock(_noticeBar, Dock.Top);
            var main = new DockPanel { Children = { _noticeBar, _content } };
            SetColumn(main, 1);
            Children.Add(main);
            ShowNotice();
            SizeChanged += (_, e) =>
            {
                var wide = e.NewSize.Width >= 960;
                ColumnDefinitions[0].Width = new(wide ? Wide : Narrow);
                foreach (var label in _labels) label.IsVisible = wide;
            };
            Open(pages[0].Name);
        }

        public void ShowNotice()
        {
            _noticeBar.IsVisible = Notice is not null;
            _noticeText.Text = "⚠ " + Notice;
        }

        public void Open(string page)
        {
            if (!_entries.TryGetValue(page, out var entry)) return;
            entry.IsChecked = true;
            entry.Focus(); // le clavier suit l'écran affiché
        }

        private RadioButton Entry(Page page)
        {
            var label = new TextBlock { Text = page.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            _labels.Add(label);
            var entry = new RadioButton
            {
                GroupName = "ecrans",
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { AxoTheme.Icon(page.Icon), label } },
            };
            entry.Classes.Add("nav");
            AutomationProperties.SetName(entry, page.Name);
            ToolTip.SetTip(entry, page.Name);
            entry.IsCheckedChanged += (_, _) =>
            {
                if (entry.IsChecked != true) return;
                if (!_views.TryGetValue(page, out var view))
                {
                    _views[page] = view = page.CreateView();
                    view.Margin = new Thickness(28, 24, 28, 20);
                }
                _content.Content = view;
            };
            return _entries[page.Name] = entry;
        }
    }
}
