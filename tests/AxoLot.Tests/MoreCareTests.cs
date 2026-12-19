using AxoLot.Core;
using AxoLot.Home;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Dossiers factices : jamais les données de l'utilisateur.</summary>
public sealed class MoreCareTests : IDisposable
{
    private readonly string _root = NativeFile.Resolve(Directory.CreateTempSubdirectory("axolot").FullName);
    private readonly string _zone;

    public MoreCareTests()
    {
        WindowsSafety.UseWindowsSqlite();
        _zone = Folder("zone");
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, true);
    }

    private string Folder(string path) => Directory.CreateDirectory(Path.Combine(_root, path)).FullName;

    private string Write(string path, int daysOld = 0)
    {
        var file = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, path);
        File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-daysOld));
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-daysOld));
        return file;
    }

    private static ActionRequest Request(ActionKind kind, string target) => new(kind, target, null, "", Risk.Low, "");

    [Fact]
    public void Dossiers_vides_retires_puis_remis()
    {
        Folder(@"zone\vide\a\b");
        Folder(@"zone\vide\c");
        Folder(@"zone\plein\vide2");
        Folder(@"zone\.git\refs");
        File.SetAttributes(Folder(@"zone\cache"), FileAttributes.Directory | FileAttributes.Hidden);
        Write(@"zone\plein\f.txt");
        var found = EmptyFolders.Find([_zone]);
        Assert.Equal([(Path.Combine(_zone, "plein", "vide2"), 0), (Path.Combine(_zone, "vide"), 3)], found.Select(f => (f.Path, f.Inside)));

        var engine = new SafetyEngine(Path.Combine(_root, "donnees"), [new EmptyFolderHandler([_zone])]);
        var plan = engine.Preview([Request(ActionKind.RemoveEmptyFolder, found[1].Path), Request(ActionKind.RemoveEmptyFolder, found[0].Path),
            Request(ActionKind.RemoveEmptyFolder, Path.Combine(_zone, "plein")), Request(ActionKind.RemoveEmptyFolder, _zone), Request(ActionKind.RemoveEmptyFolder, _root)]);
        Assert.Equal([false, false, true, true, true], plan.Items.Select(i => i.Refusal is not null));

        Write(@"zone\plein\vide2\arrive.txt"); // un fichier arrive entre l'aperçu et l'accord
        var results = engine.Execute(plan.Confirm());
        Assert.Equal(ActionState.Verified, results[0].State);
        Assert.NotEqual(ActionState.Verified, results[1].State);
        Assert.False(Directory.Exists(found[1].Path));
        Assert.True(File.Exists(Path.Combine(_zone, "plein", "vide2", "arrive.txt")));

        Assert.Equal(ActionState.Undone, engine.Undo([results[0].Id])[0].State);
        Assert.True(Directory.Exists(Path.Combine(_zone, "vide", "a", "b")) && Directory.Exists(Path.Combine(_zone, "vide", "c")));
    }

    [Fact]
    public void Telechargements_un_fichier_recent_garde_tout_le_dossier()
    {
        Write(@"zone\vieux.zip", 60);
        Write(@"zone\neuf.zip");
        Write(@"zone\projet\a.txt", 60);
        Write(@"zone\projet\b.txt");
        Write(@"zone\photos\a.jpg", 60);
        Assert.Equal(["photos", "vieux.zip"], OldDownloads.Find(_zone, DateTime.UtcNow.AddDays(-30)).Select(i => Path.GetFileName(i.Path)).Order());

        var engine = new SafetyEngine(Path.Combine(_root, "donnees"), [new QuarantineHandler([_zone], Path.Combine(_root, "donnees", "quarantine"), kind: ActionKind.QuarantineChosen)]);
        var plan = engine.Preview([Request(ActionKind.QuarantineChosen, Path.Combine(_zone, "vieux.zip")), Request(ActionKind.QuarantineChosen, Write("dehors.txt"))]);
        Assert.Equal([false, true], plan.Items.Select(i => i.Refusal is not null));
        var moved = Assert.Single(engine.Execute(plan.Confirm()), r => r.State == ActionState.Verified);
        Assert.True(moved.CanPurge && moved.CanUndo && !File.Exists(Path.Combine(_zone, "vieux.zip")));
        Assert.Equal(ActionState.Undone, engine.Undo([moved.Id])[0].State);
        Assert.True(File.Exists(Path.Combine(_zone, "vieux.zip")));
    }

    [Fact]
    public void Dossiers_personnalises_refusent_les_dossiers_trop_larges()
    {
        var drive = WindowsSafety.UserData[..2];
        string[] inside = [drive + @"\Windows"], containing = [drive + @"\Users\moi\Documents"];
        Assert.All(new[] { drive + @"\", drive + @"\Windows", drive + @"\Windows\Temp", drive + @"\Users", drive + @"\Users\moi\Documents", @"\\serveur\partage", "x" },
            p => Assert.NotNull(CustomFolders.Refusal(p, inside, containing)));
        Assert.All(new[] { drive + @"\Users\moi\Documents\Cache", drive + @"\Cache", drive + @"\Windows.vieux" }, p => Assert.Null(CustomFolders.Refusal(p, inside, containing)));
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.All(new[] { profile, Path.Combine(profile, "AppData"), Path.Combine(profile, @"AppData\Local"), WindowsSafety.UserData, Environment.SystemDirectory }, p => Assert.NotNull(CustomFolders.Refusal(p)));
    }

    [Fact]
    public void Clic_droit_n_ecrit_que_ses_deux_valeurs()
    {
        const string blocked = ContextMenus.Blocked + "|{596AB062-B4D2-4215-9F74-E9109B0A8153}";
        Assert.True(ContextMenus.IsTarget(blocked, "HKCU"));
        Assert.True(ContextMenus.IsTarget(@"HKLM\Software\Classes\Directory\Background\shell\git_gui|ProgrammaticAccessOnly", "HKLM"));
        Assert.All(new[]
        {
            ContextMenus.Blocked + "|x", @"HKLM" + blocked[4..], @"HKLM\Software\Classes\Directory\shell\a\command|ProgrammaticAccessOnly", @"HKLM\Software\Classes\exefile\shell\open|ProgrammaticAccessOnly",
            @"HKLM\Software\Classes\Directory\shell\git_gui|LegacyDisable", @"HKCU\Software\Classes\Directory\shell\a|ProgrammaticAccessOnly",
        }, t => Assert.False(ContextMenus.IsTarget(t, "HKLM"), t));
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + '\\';
        Assert.All(ContextMenus.Read(), e =>
        {
            Assert.All(e.Targets, t => Assert.True(ContextMenus.IsTarget(t, e.Admin ? "HKLM" : "HKCU"), t));
            Assert.False(e.File.StartsWith(windows, StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public void Applications_hors_liste_refusees()
    {
        var plan = new SafetyEngine(Path.Combine(_root, "donnees"), [new StoreAppHandler()]).Preview([Request(ActionKind.RemoveStoreApp, "Microsoft.WindowsStore_8wekyb3d8bbwe"), Request(ActionKind.RemoveStoreApp, "x'; calc")]);
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
        Assert.Equal(StoreApps.Known, StoreApps.Known.Distinct());
        Assert.All(StoreApps.Known, f => Assert.NotNull(Strings.ResourceManager.GetString("App_" + new StoreApp(f, "").Id)));
        Assert.NotEmpty(StoreApps.Packages("windows.immersivecontrolpanel_cw5n1h2txyewy")); // les Paramètres sont toujours là
    }

    [Fact]
    public void Pare_feu_classe_les_regles()
    {
        Assert.Equal(FirewallIssue.Open, FirewallRules.Judge(null, "*", "*"));
        Assert.Equal(FirewallIssue.None, FirewallRules.Judge(null, "80", "*"));
        Assert.Equal(FirewallIssue.Missing, FirewallRules.Judge(Path.Combine(_root, "parti.exe"), "*", "*"));
        Assert.Equal(FirewallIssue.Unsigned, FirewallRules.Judge(Write("maison.exe"), "*", "*"));
        Assert.Equal(FirewallIssue.None, FirewallRules.Judge(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "*", "*"));
        _ = FirewallRules.Read();
        Assert.All(Enum.GetNames<FirewallIssue>(), i => Assert.NotNull(Strings.ResourceManager.GetString($"Firewall{i}Text")));
    }

    [Fact]
    public void Espace_par_programme_ignore_les_dossiers_communs()
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.All(new[] { "", @"C:\", programs, @"\\serveur\app", Environment.SystemDirectory }, f => Assert.False(AppSpace.IsOwn(f), f));
        Assert.True(AppSpace.IsOwn(Path.Combine(programs, "Essai")));
    }

    [Fact]
    public void Evolution_de_l_espace_jamais_inventee()
    {
        var now = DateTimeOffset.Now;
        List<WearPoint> points = [new(now.AddDays(-31), 100), new(now.AddDays(-1), 60), new(now, 50)];
        Assert.Equal(-50, StorageLog.Change(points, 30));
        Assert.Null(StorageLog.Change(points, 7)); // aucun relevé à cette date
        Assert.Null(StorageLog.Change(points[..1], 30));
    }

    [Fact]
    public void Version_de_Windows_jamais_confondue_avec_un_correctif()
    {
        string[] none = [], upgrade = ["3689BDC8-B205-4AF4-8D4A-A63924C5E9D5"];
        Assert.Equal("25H2", WindowsUpgrade.Read("Windows 11, version 25H2", none));
        Assert.Equal("26H2", WindowsUpgrade.Read("Mise à niveau vers Windows 11 version 26H2 (x64)", upgrade));
        Assert.All(new[] { "2026-12 Cumulative Update for Windows 11, version 26H2 for x64-based Systems (KB5143579) (26300.10251)", "2026-12 Correctif de sécurité (KB5143579) (26100.10251)", "Windows 11, version 26H2 (KB1)" },
            title => Assert.Null(WindowsUpgrade.Read(title, none)));
        Assert.True(WindowsUpgrade.IsNewer("25H2", "24H2") && WindowsUpgrade.IsNewer("26H2", "25H2") && WindowsUpgrade.IsNewer("24H2", "22H2"));
        Assert.False(WindowsUpgrade.IsNewer("24H2", "24H2") || WindowsUpgrade.IsNewer("24H2", "25H2") || WindowsUpgrade.IsNewer("26H2", ""));
        var plan = WindowsSafety.PreviewAdmin([new(ActionKind.UpgradeWindows, "x", "99H2", "", Risk.High, ""), new(ActionKind.UpgradeWindows, Guid.NewGuid().ToString("D"), "20H1", "", Risk.High, "")]);
        Assert.All(plan.Items, i => Assert.NotNull(i.Refusal));
    }

    [Theory]
    [InlineData("hide:maps;recovery;;account", true)]
    [InlineData("hide:maps", false)]
    [InlineData("showonly:maps", true)]
    [InlineData("showonly:recovery", false)]
    [InlineData(null, false)]
    public void Page_des_Parametres_masquee(string? policy, bool hidden) => Assert.Equal(hidden, WindowsSupport.IsHidden(policy, "recovery"));
}
