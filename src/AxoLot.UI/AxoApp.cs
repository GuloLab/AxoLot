using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using AxoLot.Core;

namespace AxoLot.UI;

/// <summary>Un écran de la barre latérale, créé à sa première visite.</summary>
/// <param name="Menu">Menu déroulant qui contient l'écran, ou null en tête de barre.</param>
public sealed record Page(string Name, string Icon, PageMenu? Menu, Func<Control> CreateView);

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
        Resources.MergedDictionaries.Add(new AxoBrandTokens());
        var accent = (Color)this.FindResource(title switch { "AxoCare" => "AxoCareMintColor", "AxoPulse" => "AxoPulseCyanColor", _ => "AxoBrandCoralColor" })!;
        Resources["AxoAccent"] = new SolidColorBrush(accent);
        Resources["AxoAccentSoft"] = new SolidColorBrush(accent, 0.11);
        var fluent = new FluentTheme();
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = accent, RegionColor = Color.Parse("#090C12"), ChromeMediumLow = (Color)this.FindResource("AxoBgElevatedColor")! }; // fond des menus et listes déroulantes
        Styles.Add(fluent);
        Styles.Add(new AxoStyles());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = notice?.Invoke() ?? new Window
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
            if (notice is null && (window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary)?.WorkingArea is { Width: > 0, Height: > 0 } area)
            {
                var size = Fit(area.Size.ToSize(window.DesktopScaling));
                (window.MinWidth, window.MinHeight) = (Math.Min(window.MinWidth, size.Width), Math.Min(window.MinHeight, size.Height));
                (window.Width, window.Height) = (size.Width, size.Height);
            }
            ReleaseMemory(window);
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Taille d'ouverture : 1240 × 820, ou moins si l'écran est plus petit. Sinon les boutons du bas passent sous la barre des tâches.</summary>
    /// <param name="area">Place disponible, barre des tâches retirée. Il faut en ôter 16 × 48 pour les bords et la barre de titre.</param>
    public static Size Fit(Size area) => new(Math.Clamp(area.Width - 16, 320, 1240), Math.Clamp(area.Height - 48, 320, 820));

    /// <summary>Rend à l'ordinateur la mémoire de la construction des écrans, après l'ouverture puis à chaque réduction. Mesuré : environ 15 Mo.</summary>
    private static void ReleaseMemory(Window window)
    {
        static void Collect() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        window.Opened += (_, _) => DispatcherTimer.RunOnce(Collect, TimeSpan.FromSeconds(10), DispatcherPriority.Background);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && window.WindowState == WindowState.Minimized) DispatcherTimer.RunOnce(Collect, TimeSpan.FromSeconds(1), DispatcherPriority.Background);
        };
    }

    public static WindowIcon LoadIcon(string app) => new(AssetLoader.Open(new($"avares://AxoLot.UI/Icons/{app}.ico")));

    /// <summary>Logo net : la taille de l'icône dessinée pour cet écran. Réduire la grande image hacherait les bords.</summary>
    private static Image Logo(string app, int size)
    {
        var image = new Image { Width = size, Height = size };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.MediumQuality);
        image.AttachedToVisualTree += (_, _) => image.Source = LoadFrame(app, size * (TopLevel.GetTopLevel(image)?.RenderScaling ?? 1));
        return image;
    }

    /// <summary>Plus petite image du fichier .ico au moins aussi grande que « pixels », sinon la plus grande. Toutes sont des PNG.</summary>
    internal static Bitmap LoadFrame(string app, double pixels)
    {
        using var stream = AssetLoader.Open(new($"avares://AxoLot.UI/Icons/{app}.ico"));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var file = memory.ToArray();
        // En-tête de 6 octets, puis 16 octets par image : largeur (0 pour 256), taille à +8, position à +12.
        var frames = Enumerable.Range(0, BitConverter.ToUInt16(file, 4)).Select(i => 6 + (16 * i))
            .Select(at => (Width: file[at] == 0 ? 256 : file[at], Length: BitConverter.ToInt32(file, at + 8), Start: BitConverter.ToInt32(file, at + 12))).OrderBy(f => f.Width).ToList();
        var frame = frames.Find(f => f.Width >= pixels) is { Width: > 0 } fit ? fit : frames[^1];
        return new(new MemoryStream(file, frame.Start, frame.Length));
    }

    /// <summary>Affiche un autre écran de la même fenêtre. Sans effet si cet exe ne le contient pas.</summary>
    public static void Open(string page) => _shell?.Open(page);

    /// <summary>Barre latérale et écran courant. Réduite à ses icônes quand la fenêtre est étroite.</summary>
    private sealed class Shell : Grid
    {
        private const double Wide = 276, Narrow = 64;

        private readonly Dictionary<string, RadioButton> _entries = [];
        private readonly Dictionary<Page, Control> _views = [];
        private readonly ContentControl _content = new() { MaxWidth = 1440, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        private readonly List<Control> _labels = [], _tipped = [];
        private readonly List<(PageMenu Menu, ToggleButton Button, Control Entries, ContentControl Arrow)> _menus = [];
        private PageMenu? _open, _current;
        private bool _wide = true;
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
                Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(2, 4, 0, 18),
                Children = { Logo(title, 40), names },
            };

            var search = SearchButton();
            search.Click += (_, _) => PageSearch.Show(search, pages, Open);
            AttachedToVisualTree += (_, _) => TopLevel.GetTopLevel(this)!.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key != Key.K || e.KeyModifiers != (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)) return;
                e.Handled = true;
                PageSearch.Show(search, pages, Open);
            });

            var top = new StackPanel { Spacing = 2 };
            var bottom = new StackPanel { Spacing = 2 };
            foreach (var page in pages.Where(p => p.Menu is null)) top.Children.Add(Entry(page));
            string? above = null;
            foreach (var menu in Menus.All)
            {
                var inside = pages.Where(p => p.Menu == menu).ToList();
                if (inside.Count == 0) continue;
                if (menu.Heading is { } text && text != above)
                {
                    var heading = AxoTheme.Heading(above = text);
                    heading.Margin = new Thickness(14, 16, 0, 6);
                    _labels.Add(heading);
                    top.Children.Add(heading);
                }
                (menu == Menus.Settings ? bottom : top).Children.Add(inside.Count == 1 ? Entry(inside[0]) : Dropdown(menu, inside));
            }
            DockPanel.SetDock(brand, Dock.Top);
            DockPanel.SetDock(search, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            Children.Add(new Border
            {
                Background = AxoTheme.Brush("AxoBgTile"), BorderBrush = AxoTheme.Brush("AxoBorderSubtle"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(10, 12),
                Child = new DockPanel { Children = { brand, search, bottom, new ScrollViewer { Content = top } } },
            });
            _noticeBar = new Border { Background = AxoTheme.Brush("AxoBgElevated"), BorderBrush = AxoTheme.Brush("AxoStatusPartial"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 10), Child = _noticeText };
            DockPanel.SetDock(_noticeBar, Dock.Top);
            var updateBar = new Border { IsVisible = false, Background = AxoTheme.Brush("AxoBgElevated"), BorderBrush = AxoTheme.Brush("AxoAccent"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(28, 10) };
            DockPanel.SetDock(updateBar, Dock.Top);
            AttachedToVisualTree += (_, _) => LookForUpdate(updateBar);
            var main = new DockPanel { Children = { _noticeBar, updateBar, _content } };
            SetColumn(main, 1);
            Children.Add(main);
            ShowNotice();
            SizeChanged += (_, e) =>
            {
                _wide = e.NewSize.Width >= 960;
                ColumnDefinitions[0].Width = new(_wide ? Wide : Narrow);
                foreach (var label in _labels) label.IsVisible = _wide;
                foreach (var tipped in _tipped) ToolTip.SetServiceEnabled(tipped, !_wide);
                Arrange();
            };
            Open(pages[0].Name);
        }

        /// <summary>Sans effet tant que l'utilisateur n'a pas activé la vérification dans « À propos ». Le bandeau ne fait qu'ouvrir cet écran.</summary>
        private async void LookForUpdate(Border bar)
        {
            if (await UpdateCheck.Shared.AtOpeningAsync(AboutView.Version, DateOnly.FromDateTime(DateTime.Today)) is not { } version) return;
            AboutView.Found = version;
            var see = new Button { Content = Strings.UpdateSee, Classes = { "accent" } };
            var later = new Button { Content = Strings.UpdateLater };
            see.Click += (_, _) => { bar.IsVisible = false; Open(Strings.AboutTab); };
            later.Click += (_, _) => bar.IsVisible = false;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 0, 0, 0), Children = { see, later } };
            DockPanel.SetDock(buttons, Dock.Right);
            var text = AxoTheme.Text(string.Format(Strings.ReleaseFound, version), 13, weight: FontWeight.SemiBold);
            text.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
            bar.Child = new DockPanel { Children = { buttons, text } };
            bar.IsVisible = true;
        }

        private Button SearchButton()
        {
            var label = AxoTheme.Text(Strings.SystemSearch, 14, secondary: true);
            var keys = AxoTheme.Badge(OperatingSystem.IsMacOS() ? "⌘K" : "Ctrl+K");
            _labels.AddRange([label, keys]);
            DockPanel.SetDock(keys, Dock.Right);
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(11, 6), Margin = new Thickness(0, 0, 0, 12),
                Content = new DockPanel { Children = { keys, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { AxoTheme.Icon(Icons.Search, 18, AxoTheme.Brush("AxoTextSecondary")), label } } } },
            };
            AutomationProperties.SetName(button, Strings.SearchHint);
            Tip(button, Strings.SystemSearch);
            return button;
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
            _open = _current ?? _open;
            Arrange();
            // Le clavier suit l'écran affiché, ou le menu qui le contient quand la barre est réduite à ses icônes.
            Control target = _wide || _current is null ? entry : _menus.Find(m => m.Menu == _current).Button ?? (Control)entry;
            target.Focus();
        }

        /// <summary>Un seul menu ouvert à la fois. Barre étroite : tous fermés, leurs écrans s'ouvrent dans un menu volant.</summary>
        private void Arrange()
        {
            foreach (var (menu, button, entries, arrow) in _menus)
            {
                var open = _wide && menu == _open;
                (button.IsChecked, entries.IsVisible) = (open, open);
                arrow.Content = AxoTheme.Icon(open ? Icons.Down : Icons.Right, 14);
                button.Classes.Set("current", menu == _current);
            }
        }

        /// <summary>Barre large, le nom est déjà écrit : l'infobulle ne ferait que couvrir l'entrée suivante, et sous macOS elle prend son clic.</summary>
        private void Tip(Control control, string name)
        {
            ToolTip.SetTip(control, name);
            ToolTip.SetServiceEnabled(control, !_wide);
            _tipped.Add(control);
        }

        private StackPanel Dropdown(PageMenu menu, List<Page> pages)
        {
            var label = new TextBlock { Text = menu.Name, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            var arrow = new ContentControl { VerticalAlignment = VerticalAlignment.Center };
            _labels.AddRange([label, arrow]);
            DockPanel.SetDock(arrow, Dock.Right);
            var button = new ToggleButton
            {
                Classes = { "nav" },
                Content = new DockPanel { Children = { arrow, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { AxoTheme.Icon(menu.Icon), label } } } },
            };
            AutomationProperties.SetName(button, menu.Name);
            Tip(button, menu.Name);
            button.Click += (_, _) =>
            {
                if (_wide) _open = _open == menu ? null : menu;
                else
                {
                    var flyout = new MenuFlyout { Placement = PlacementMode.RightEdgeAlignedTop };
                    foreach (var page in pages)
                    {
                        var item = new MenuItem { Header = page.Name, Icon = AxoTheme.Icon(page.Icon, 16) };
                        item.Click += (_, _) => Open(page.Name);
                        flyout.Items.Add(item);
                    }
                    flyout.ShowAt(button);
                }
                Arrange();
            };
            var list = new StackPanel { Spacing = 2 };
            foreach (var page in pages)
            {
                var entry = Entry(page);
                entry.Classes.Add("sub");
                list.Children.Add(entry);
            }
            var entries = new Border { Margin = new Thickness(22, 2, 0, 6), Padding = new Thickness(6, 0, 0, 0), BorderBrush = AxoTheme.Brush("AxoBorderSubtle"), BorderThickness = new Thickness(1, 0, 0, 0), Child = list };
            _menus.Add((menu, button, entries, arrow));
            return new() { Children = { button, entries } };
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
            Tip(entry, page.Name);
            entry.IsCheckedChanged += (_, _) =>
            {
                if (entry.IsChecked != true) return;
                if (!_views.TryGetValue(page, out var view))
                {
                    _views[page] = view = page.CreateView();
                    view.Margin = new Thickness(28, 24, 28, 20);
                }
                _content.Content = view;
                _current = _menus.Exists(m => m.Menu == page.Menu) ? page.Menu : null;
                Arrange();
            };
            return _entries[page.Name] = entry;
        }
    }
}

/// <summary>Couleurs de la charte. Chargées par leur classe : Native AOT retire ce qui n'est demandé que par une adresse.</summary>
public sealed partial class AxoBrandTokens : ResourceDictionary
{
    public AxoBrandTokens() => AvaloniaXamlLoader.Load(this);
}

public sealed partial class AxoStyles : Styles
{
    public AxoStyles() => AvaloniaXamlLoader.Load(this);
}
