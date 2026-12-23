using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using AxoLot.Care;
using AxoLot.UI;
using Xunit;
using Xunit.Sdk;
using static AxoLot.Screens.Tests.TestApp;
using Page = AxoLot.UI.Page;

namespace AxoLot.Screens.Tests;

public sealed class ScreenTests(TestApp app) : IClassFixture<TestApp>
{
    private const double Narrowest = 720;

    public static TheoryData<string> Names => [.. Pages.Select(p => p.Name)];

    [Fact]
    public void There_are_35_screens() => Assert.Equal(35, Names.Count);

    [Theory, MemberData(nameof(Names))]
    public Task The_screen_opens(string page) => app.Run(() => Inspect(page));

    /// <summary>Sans ce test, un contrôle devenu aveugle laisserait passer un écran cassé.</summary>
    [Theory]
    [InlineData(Broken.Creation, typeof(InvalidOperationException))]
    [InlineData(Broken.Loading, typeof(InvalidOperationException))]
    [InlineData(Broken.Reading, typeof(NullException))]
    [InlineData(Broken.Endless, typeof(TimeoutException))]
    [InlineData(Broken.Nameless, typeof(AllException))]
    [InlineData(Broken.Wide, typeof(AllException))]
    public async Task A_broken_screen_is_noticed(string page, Type expected) =>
        Assert.IsType(expected, await Record.ExceptionAsync(() => app.Run(() => Inspect(page, seconds: 2))));

    private async Task Inspect(string page, double seconds = 60)
    {
        var view = await app.Open(page, seconds);
        Assert.Contains(All<TextBlock>(view), t => t.Text == page);
        Assert.Null(view.GetSelfAndVisualDescendants().OfType<ActionView>().Select(v => v.LoadError).FirstOrDefault(e => e is not null));
        await Capture(page);
        await Usable(view);
    }

    /// <summary>Chaque commande a un nom et reste visible en entier dans la plus petite fenêtre.</summary>
    private async Task Usable(Control view)
    {
        // Ce que l'utilisateur peut actionner, sans les pièces internes des contrôles.
        Control[] Commands() => [.. All<Control>(view).Where(c => c is Button or ComboBox or TextBox or ToggleSwitch && c.TemplatedParent is null)];
        Assert.All(Commands(), c => Assert.False(string.IsNullOrWhiteSpace(Name(c)), $"{c.GetType().Name} sans nom pour un lecteur d'écran"));
        var width = app.Window.Width;
        app.Window.Width = Narrowest;
        try
        {
            await app.Until(() => app.Window.ClientSize.Width == Narrowest, "la fenêtre ne se réduit pas");
            Assert.All(Commands(), c => Assert.InRange(c.TranslatePoint(new(c.Bounds.Width, 0), app.Window)!.Value.X, 0, Narrowest));
        }
        finally { app.Window.Width = width; }
    }

    /// <summary>Pour les relire à l'œil. Elles montrent le contenu de ce PC : à ne pas publier.</summary>
    private async Task Capture(string name)
    {
        if (Environment.GetEnvironmentVariable("AXOLOT_CAPTURES") is not { } folder) return;
        await app.Until(() => true, "");
        app.Window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name.Replace('/', '-') + ".png"), PngBitmapEncoderOptions.Default);
    }

    private async Task<Control> Scan()
    {
        app.Files.Fill();
        var view = await app.Open(Strings.CleanTab);
        await app.Click(Find<Button>(view, Strings.CleanRescan));
        await app.Ready(view);
        return view;
    }

    private static CheckBox Box(Control view, string name) => All<CheckBox>(view).First(b => Name(b).Contains(name, StringComparison.Ordinal));

    /// <summary>Ouvre le détail d'une source.</summary>
    private async Task<ListBox> Details(Control view, string name)
    {
        await app.Click(All<ToggleButton>(view).First(t => t is not CheckBox && Name(t).Contains(name, StringComparison.Ordinal)));
        return Assert.Single(All<ListBox>(view), l => l.Classes.Contains("check"));
    }

    [Fact]
    public Task Boxes_follow_the_mouse_and_the_keyboard() => app.Run(async () =>
    {
        var view = await Scan();
        Assert.Equal((true, false, false), (Box(view, "npm").IsChecked, Box(view, "Brave").IsChecked, Box(view, Strings.DownTab).IsChecked));
        var list = await Details(view, "npm");
        Assert.Equal(60, list.Selection.Count);

        All<ListBoxItem>(list)[2].Focus(NavigationMethod.Tab);
        await app.Press(PhysicalKey.Space);
        Assert.Equal((59, null), (list.Selection.Count, Box(view, "npm").IsChecked));
        await app.Press(PhysicalKey.ArrowDown); // une flèche qui cocherait ferait supprimer un fichier sans le vouloir
        await app.Press(PhysicalKey.PageDown);
        Assert.Equal(59, list.Selection.Count);

        await app.Click(Box(view, "npm"));
        Assert.Equal(60, list.Selection.Count);
        await app.Click(Box(view, Strings.CleanSafeTitle));
        Assert.Equal((0, false), (list.Selection.Count, Box(view, "npm").IsChecked));
    });

    [Fact]
    public Task Caches_are_freed_and_personal_files_go_through_the_quarantine() => app.Run(async () =>
    {
        var (files, view) = (app.Files, await Scan());
        await app.Click(Box(view, Strings.DownTab));
        var free = Strings.CleanFree.Split(' ')[0];

        await app.Click(Find<Button>(view, free));
        await app.Answer(Strings.Cancel);
        await app.Ready(view);
        Assert.Equal((60, 3, 0), (files.Count("npm"), files.Count("telechargements"), files.Kept));

        using (File.Open(files.At(@"edge\f_1"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await app.Click(Find<Button>(view, free));
            var question = await app.Answer(Strings.QuarPurge);
            Assert.Contains("C’est définitif", question);
            Assert.Contains("Mettre 3 éléments en quarantaine", question);
            await app.Ready(view);
        }
        Assert.Equal((0, 1, 1), (files.Count("npm"), files.Count("edge"), files.Count("brave"))); // libéré, utilisé, programme ouvert
        Assert.Equal([files.At(@"windows-temp\actif\gros.bin")], Directory.GetFiles(files.At("windows-temp"), "*", SearchOption.AllDirectories));
        Assert.Equal((0, 3), (files.Count("telechargements"), files.Kept));

        view = await app.Open(Strings.QuarTab);
        var list = await Details(view, Strings.QuarChosen);
        await app.Click(All<ListBoxItem>(list)[0]);
        await app.Click(Find<Button>(view, Strings.QuarRestore));
        await app.Answer(Strings.QuarRestore);
        await app.Ready(view);
        Assert.Equal((true, 1, 2), (File.Exists(files.At(@"telechargements\installateur.msi")), files.Count("telechargements"), files.Kept));

        await app.Click(Box(view, Strings.QuarRecent));
        await app.Click(Find<Button>(view, Strings.QuarPurge));
        await app.Answer(Strings.QuarPurge);
        await app.Ready(view);
        Assert.Equal((1, 0), (files.Count("telechargements"), files.Kept));

        Assert.NotEmpty(All<Button>(await app.Open(Strings.History)));
    });

    [Fact]
    public Task Packages_are_never_checked_in_advance_and_go_whole_to_the_quarantine() => app.Run(async () =>
    {
        var (files, view, name) = (app.Files, await Scan(), CareText.Get("Rule_nuget-packages"));
        Assert.False(Box(view, name).IsChecked);
        await app.Click(Box(view, Strings.CleanSafeTitle)); // seuls les paquets restent
        await app.Click(Box(view, name));
        Assert.False(Find<Button>(view, Strings.CleanFreeNone).IsEnabled); // jamais supprimés sans quarantaine

        using (File.Open(files.At(@"nuget-packages\beta\2.0.0\lib\b.dll"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            await app.Click(Find<Button>(view, Strings.CleanRun));
            Assert.Contains("Mettre 2 éléments en quarantaine", await app.Answer(Strings.CleanRun));
            await app.Ready(view);
        }
        Assert.Equal((0, 3, 3), (files.Count(@"nuget-packages\alpha"), files.Count(@"nuget-packages\beta"), files.Kept)); // un paquet utilisé reste entier

        view = await app.Open(Strings.QuarTab);
        await app.Click(Box(view, Strings.QuarRecent));
        await app.Click(Find<Button>(view, Strings.QuarRestore));
        await app.Answer(Strings.QuarRestore);
        await app.Ready(view);
        Assert.Equal((3, 0), (files.Count(@"nuget-packages\alpha"), files.Kept));
    });

    [Fact]
    public Task Only_large_personal_files_can_be_checked_on_the_disk_screen() => app.Run(async () =>
    {
        var files = app.Files;
        files.Fill();
        var view = await app.Open(Sandbox.Disk);
        await app.Click(Find<Button>(view, Strings.CleanScan));
        await app.Until(() => Find<Button>(view, Strings.CleanScan).IsEnabled, "l'analyse ne finit pas");
        await app.Click(Find<RadioButton>(view, Strings.DiskLargest));
        Assert.Equal(["film.mkv", "a.bin", "b.bin", "c.bin"], All<CheckBox>(view).Select(b => Path.GetFileName(Name(b))).OrderBy(n => n.Length == 5).ThenBy(n => n));
        Assert.All(All<CheckBox>(view), b => Assert.False(b.IsChecked));
        Assert.Contains(All<TextBlock>(view), t => t.Text?.EndsWith("niveau.pak", StringComparison.Ordinal) == true); // montré, sans case

        await app.Click(Box(view, "film.mkv"));
        await app.Click(Find<Button>(view, "Mettre 1 fichier en quarantaine"));
        await app.Answer(Strings.Cancel);
        await app.Ready(view);
        Assert.Equal((6, 0), (files.Count("disque"), files.Kept));

        await app.Click(Box(view, "a.bin"));
        using (File.Open(files.At(@"disque\perso\copies\a.bin"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await app.Click(Find<Button>(view, "Mettre 2 fichiers en quarantaine"));
            Assert.Contains("• film.mkv", await app.Answer(Strings.CleanRun));
            await app.Ready(view);
        }
        Assert.Equal((false, 5, 1), (File.Exists(files.At(@"disque\perso\film.mkv")), files.Count("disque"), files.Kept)); // a.bin, utilisé, reste
        Assert.Equal(3, All<CheckBox>(view).Length);
        await Capture(Sandbox.Disk);
        await Usable(view);
        await RestoreAll(Strings.QuarChosen);
        Assert.Equal((6, 0), (files.Count("disque"), files.Kept));
    });

    [Fact]
    public Task Keeping_the_oldest_copy_checks_the_others_only_on_a_click() => app.Run(async () =>
    {
        var files = app.Files;
        files.Fill();
        var view = await app.Open(Sandbox.Copies);
        await app.Click(Find<Button>(view, Strings.CleanScan));
        await app.Until(() => Find<Button>(view, Strings.CleanScan).IsEnabled, "l'analyse ne finit pas");
        bool?[] Boxes() => [.. All<CheckBox>(view).Select(b => b.IsChecked)];
        Assert.Equal([false, false, false], Boxes());

        await app.Click(Find<Button>(view, Strings.DupOldest));
        Assert.Equal([true, false, true], Boxes()); // b.bin est arrivé le premier
        Assert.False(Box(view, "b.bin").IsEnabled); // la dernière copie ne peut pas partir
        await Capture(Sandbox.Copies);
        await Usable(view);
        await app.Click(Find<Button>(view, Strings.DupClear));
        Assert.Equal([false, false, false], Boxes());

        await app.Click(Find<Button>(view, Strings.DupOldest));
        await app.Click(Find<Button>(view, "Mettre 2 copies en quarantaine"));
        await app.Answer(Strings.CleanRun);
        await app.Ready(view);
        Assert.Equal((true, 1, 2), (File.Exists(files.At(@"disque\perso\copies\b.bin")), files.Count(@"disque\perso\copies"), files.Kept));
        await RestoreAll(Strings.DupTab);
        Assert.Equal((3, 0), (files.Count(@"disque\perso\copies"), files.Kept));
    });

    private async Task RestoreAll(string source)
    {
        var view = await app.Open(Strings.QuarTab);
        await app.Click(Box(view, source));
        await app.Click(Find<Button>(view, Strings.QuarRestore));
        await app.Answer(Strings.QuarRestore);
        await app.Ready(view);
    }

    [Fact]
    public Task Windows_space_is_measured_then_freed_on_agreement() => app.Run(async () =>
    {
        var files = app.Files;
        files.Fill();
        var view = await app.Open(Strings.WinSpaceTab);
        Button Do(string text, string tool) => Find<Button>(view, $"{text}{Strings.Colon}{CareText.Get("Tool" + tool)}");
        Assert.All(new[] { Do(Strings.CleanRun, "WindowsTemp"), Do(Strings.RepairRun, "DeliveryCache"), Do(Strings.RepairRun, "ComponentCleanup") }, b => Assert.False(b.IsEnabled));

        await app.Click(Find<Button>(view, Strings.OldWindowsMeasure));
        await app.Ready(view);
        Assert.False(Do(Strings.RepairRun, "DeliveryCache").IsEnabled); // non disponible : rien à lancer
        Assert.Contains(All<TextBlock>(view), t => t.Text == Strings.Unavailable);

        await app.Click(Do(Strings.RepairRun, "ComponentCleanup"));
        await app.Answer(Strings.Cancel);
        await app.Ready(view);
        Assert.Empty(files.Tools);
        await app.Click(Do(Strings.RepairRun, "ComponentCleanup"));
        var question = await app.Answer(Strings.Confirm);
        Assert.Contains("Suppression définitive", question);
        Assert.Contains(CareText.Get("ReversibilityNone"), question);
        await app.Ready(view);
        Assert.Equal(["ComponentCleanup"], files.Tools);
        Assert.False(Do(Strings.RepairRun, "ComponentCleanup").IsEnabled);
        Assert.Contains(All<TextBlock>(view), t => t.Text?.Contains(CareText.Format(Strings.WinSpaceResult, CareText.Size(3L << 30), CareText.Size(1L << 30))) == true);

        await app.Click(Do(Strings.CleanRun, "WindowsTemp"));
        await app.Answer(Strings.Confirm);
        await app.Ready(view);
        Assert.Equal((1, true, 2), (files.Count("temp-admin"), File.Exists(files.At(@"temp-admin\recent.log")), files.KeptByAdmin));

        view = await app.Open(Strings.QuarTab);
        await app.Click(Box(view, CareText.Get("ToolWindowsTemp")));
        await app.Click(Find<Button>(view, Strings.QuarRestore));
        await app.Answer(Strings.QuarRestore);
        await app.Ready(view);
        Assert.Equal((3, 0), (files.Count("temp-admin"), files.KeptByAdmin));
    });
}

/// <summary>Écrans cassés exprès, ajoutés à ceux d'AxoLot dans la fenêtre d'essai.</summary>
internal sealed class Broken(string name, Func<Task> load, params Control[] actions) : ActionView(name, "", actions)
{
    public const string Creation = "Cassé à la création", Loading = "Cassé au chargement", Reading = "Lecture impossible", Endless = "Sans fin", Nameless = "Bouton sans nom", Wide = "Bouton coupé";

    public static Page[] Pages =>
    [
        New(Creation, () => throw new InvalidOperationException()),
        New(Loading, () => new Broken(Loading, () => throw new InvalidOperationException())),
        New(Reading, () => new Broken(Reading, () => throw new IOException("Illisible"))),
        New(Endless, () => new Broken(Endless, () => new TaskCompletionSource().Task)),
        New(Nameless, () => new Broken(Nameless, () => Task.CompletedTask, new Button { Content = AxoTheme.Icon(Icons.Trash) })),
        New(Wide, () => new Broken(Wide, () => Task.CompletedTask, new Button { Content = "Trop large", Width = 900 })),
    ];

    private static Page New(string name, Func<Control> create) => new(name, Icons.Warning, Menus.System, create);

    protected override Task LoadAsync() => load();
}
