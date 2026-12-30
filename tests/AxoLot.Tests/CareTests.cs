using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Nettoyage, démarrage et espace disque, sur des dossiers factices ou en lecture seule.</summary>
public sealed class CareTests : IDisposable
{
    private readonly string _root;

    public CareTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _root = NativeFile.Resolve(root);
    }

    public void Dispose()
    {
        foreach (var d in Directory.GetDirectories(_root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            if (Directory.Exists(d) && File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(d);
        Directory.Delete(_root, recursive: true);
    }

    private static CleaningRule Rule(int age = 0, params string[] exclude) =>
        new("essai", "Windows", [@"%LOCALAPPDATA%\x"], exclude, age, [], Risk.Low, true, "https://exemple.test", "Test");

    private string Create(string relative, int daysOld = 30, int? modifiedDaysAgo = null, string content = "contenu")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-daysOld));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-(modifiedDaysAgo ?? daysOld)));
        return path;
    }

    private string[] Scan(CleaningRule rule, string pattern) =>
        [.. CleaningScanner.Scan(rule, [Path.Combine(_root, pattern)], DateTime.UtcNow, TestContext.Current.CancellationToken).Select(f => Path.GetRelativePath(_root, f.Path)).Order()];

    private static CleaningRule[] Parse(string json) => CleaningRules.Parse(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    /// <summary>Profil factice de chaque application : le cache est pris, ses données jamais.</summary>
    [Theory]
    [InlineData("antigravity", @"Roaming\Antigravity IDE", @"Cache\Cache_Data\f_000001|Code Cache\js\index|GPUCache\data_0", @"User\settings.json|User\workspaceStorage\a\state.vscdb|Local Storage\leveldb\000003.log|CachedExtensionVSIXs\x.vsix")]
    [InlineData("claude-desktop", @"Roaming\Claude", @"Cache\Cache_Data\f_000001|Code Cache\wasm\index|GPUCache\data_1", @"claude_desktop_config.json|Local Storage\leveldb\000005.ldb|IndexedDB\https_claude.ai_0.indexeddb.leveldb\000003.log")]
    [InlineData("whatsapp", @"Local\Packages\5319275A.WhatsAppDesktop_cv1g1gvanyjgm\LocalCache\EBWebView", @"Default\Cache\Cache_Data\f_000002|Default\Code Cache\js\index", @"Default\IndexedDB\https_web.whatsapp.com_0.indexeddb.leveldb\000003.log|Default\Local Storage\leveldb\000003.log|Local State")]
    [InlineData("pip", @"Local\pip", @"Cache\http-v2\a\b\c|Cache\wheels\ab\x-1.0-py3-none-any.whl", @"pip.ini")]
    [InlineData("teams", @"Local\Packages\MSTeams_8wekyb3d8bbwe", @"LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_tfw\Cache\Cache_Data\f_000001|LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_tfw\Code Cache\js\index", @"LocalCache\Microsoft\MSTeams\app_settings.json|LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_tfw\IndexedDB\https_teams.microsoft.com_0.indexeddb.leveldb\000003.log|LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_tfw\Network\Cookies|LocalCache\Microsoft\MSTeams\Backgrounds\Uploads\fond.png")]
    [InlineData("npm", @"Local\npm-cache", @"_cacache\content-v2\sha512\ab\cd\ef|_cacache\index-v5\ab\cd\ef", @"_npx\ab\node_modules\outil\index.js|_logs\2026-12-01-debug-0.log")]
    [InlineData("nuget", @"Local\NuGet", @"v3-cache\ab$ps_api.nuget.org_v3_index.json\list_x.dat|v3-cache\ab\x.nupkg.dat", @"plugins-cache\a\b.dat|NuGet.Config")]
    [InlineData("go-build", @"Local\go-build", @"00\00ab-d|ff\ffab-a", @"fuzz\exemple.com\projet\FuzzLecture\abcdef")]
    public void Nouvelles_regles_ne_prennent_que_le_cache(string id, string app, string cache, string kept)
    {
        var rule = CleaningRules.All.Single(r => r.Id == id);
        foreach (var file in cache.Split('|').Concat(kept.Split('|'))) Create(Path.Combine(app, file));
        var paths = rule.Paths.Select(p => Path.Combine(_root, p.Replace("%APPDATA%", "Roaming").Replace("%LOCALAPPDATA%", "Local")));

        var found = CleaningScanner.Scan(rule, paths, DateTime.UtcNow, TestContext.Current.CancellationToken).Select(f => Path.GetRelativePath(Path.Combine(_root, app), f.Path)).Order();

        Assert.Equal(cache.Split('|').Order(), found);
        Assert.False(string.IsNullOrEmpty(rule.Source));
    }

    [Fact]
    public void Regles_livrees_valides_et_expliquees()
    {
        Assert.NotEmpty(CleaningRules.All);
        foreach (var rule in CleaningRules.All)
        {
            Assert.NotNull(Strings.ResourceManager.GetString("Rule_" + rule.Id));
            Assert.NotNull(Strings.ResourceManager.GetString("RuleNote_" + rule.Id));
            Assert.NotNull(Strings.ResourceManager.GetString("RuleCategory" + rule.Category));
        }
    }

    [Theory]
    [InlineData(@"%LOCALAPPDATA%\\A\\*\\Cache", true)]
    [InlineData(@"%LOCALAPPDATA%", false)]
    [InlineData(@"%LOCALAPPDATA%\\*\\Cache", false)]
    [InlineData(@"%LOCALAPPDATA%\\A\\*", false)]
    [InlineData(@"%LOCALAPPDATA%\\A\\Ca*he", false)]
    [InlineData(@"%LOCALAPPDATA%\\..\\A", false)]
    [InlineData(@"%USERPROFILE%\\Documents", false)]
    [InlineData(@"%NUGET%\\packages\\*\\*", false)]
    [InlineData(@"C:\\Windows", false)]
    public void Regle_trop_large_refusee(string path, bool accepted)
    {
        var json = $$"""[{"id":"a","category":"Windows","paths":["{{path}}"],"exclude":[],"minAgeDays":0,"processes":[],"risk":"Low","selected":true,"source":"https://x","license":"y"}]""";
        if (accepted) Assert.Single(Parse(json));
        else Assert.Throws<InvalidDataException>(() => Parse(json));
        Assert.ThrowsAny<Exception>(() => Parse(json.Replace("\"source\":\"https://x\",", "")));
        Assert.ThrowsAny<Exception>(() => Parse(json.Replace("https://x", "")));
    }

    [Fact]
    public void Analyse_garde_tout_dossier_contenant_un_fichier_recent()
    {
        Create(@"t\vieux.tmp");
        Create(@"t\ancien\a.dll");
        Create(@"t\actif\a.dll");
        Create(@"t\actif\sous\journal.txt", daysOld: 1);
        Create(@"t\extrait.exe", daysOld: 1, modifiedDaysAgo: 900); // sorti d'une archive hier
        Create(@"t\Godot\a.tmp");
        Assert.Equal([@"t\ancien\a.dll", @"t\vieux.tmp"], Scan(Rule(7, "Godot"), "t"));
        // Ce qui est gardé est compté, pour le dire à l'écran : les deux fichiers de « actif » et « extrait.exe ». Un dossier exclu n'est pas mesuré.
        var found = CleaningScanner.Scan(Rule(7, "Godot"), [Path.Combine(_root, "t")], DateTime.UtcNow, TestContext.Current.CancellationToken);
        Assert.Equal(3 * "contenu".Length, found.Recent);
        Assert.All(found, f => Assert.True(f.NewestUtc < DateTime.UtcNow.AddDays(-7)));
    }

    /// <summary>Un programme efface ses dossiers temporaires pendant l'analyse : elle continue sans eux.</summary>
    [Fact]
    public void Analyse_continue_quand_un_dossier_disparait()
    {
        Create(@"t\P\Cache\reste.tmp");
        using var stop = new CancellationTokenSource();
        var busy = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (var i in Enumerable.Range(0, 20)) Directory.CreateDirectory(Path.Combine(_root, "t", $"x{i}", "Cache"));
                foreach (var i in Enumerable.Range(0, 20)) Directory.Delete(Path.Combine(_root, "t", $"x{i}"), recursive: true);
            }
        });
        busy.Start();
        try
        {
            for (var i = 0; i < 300; i++)
            {
                Assert.Equal([@"t\P\Cache\reste.tmp"], Scan(Rule(), "t"));
                Assert.Equal([@"t\P\Cache\reste.tmp"], Scan(Rule(), @"t\*\Cache"));
                Assert.Equal([@"t\P\Cache"], Scan(Rule() with { Whole = true }, @"t\*\Cache"));
            }
        }
        finally { stop.Cancel(); busy.Join(); }
        Assert.Throws<DirectoryNotFoundException>(() => CleaningScanner.Files(Path.Combine(_root, "absent"))); // la quarantaine, elle, doit le savoir
    }

    [Fact]
    public void Analyse_respecte_le_motif_et_ne_suit_aucun_lien()
    {
        Create(@"n\P1\Cache\a");
        Create(@"n\P2\Cache\sous\b");
        Create(@"n\P1\Cookies");
        Create(@"n\Cache\c");
        Create(@"prive\secret");
        foreach (var link in new[] { @"n\P1\Cache\lien", @"n\P3" })
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(_root, link)}\" \"{Path.Combine(_root, "prive")}\"") { CreateNoWindow = true })!.WaitForExit();
        Assert.True(Directory.Exists(Path.Combine(_root, @"n\P3")));
        Assert.Equal([@"n\P1\Cache\a", @"n\P2\Cache\sous\b"], Scan(Rule(), @"n\*\Cache"));
    }

    [Fact]
    public void Nettoyage_de_masse_annule_a_l_identique()
    {
        for (var i = 0; i < 700; i++) Create($@"n\P{i % 3}\Cache\d{i % 20}\{i}.bin", content: "n" + i);
        var kept = Create(@"n\P1\Cookies");
        var before = Tree();
        WindowsSafety.UseWindowsSqlite();
        var data = Path.Combine(_root, "data");
        var engine = new SafetyEngine(data, [new QuarantineHandler([Path.Combine(_root, @"n\*\Cache")], Path.Combine(data, "quarantine"))]);
        var files = CleaningScanner.Scan(Rule(), [Path.Combine(_root, @"n\*\Cache")], DateTime.UtcNow, TestContext.Current.CancellationToken);
        var plan = engine.Preview(files.Select(f => f.Path).Append(kept).Select(Sandbox.Quarantine));
        Assert.Equal(kept, Assert.Single(plan.Items, i => i.Refusal is not null).Request.Target); // hors du motif

        var results = engine.Execute(plan.Confirm());
        Assert.Equal(700, results.Count(r => r.State == ActionState.Verified));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "n"), "*.bin", SearchOption.AllDirectories));
        foreach (var d in Directory.GetDirectories(Path.Combine(_root, "n"), "Cache", SearchOption.AllDirectories)) Directory.Delete(d, true); // l'application a tout recréé autrement

        var session = Assert.Single(engine.Journal.Sessions(10));
        Assert.Equal((701, 700), (session.Count, session.Undoable));
        var undone = engine.Undo(engine.Journal.InSession(session.Id).Where(e => e.CanUndo).Select(e => e.Id));
        Assert.All(undone, e => Assert.Equal(ActionState.Undone, e.State));
        Assert.Equal(before, Tree());

        string[] Tree() => [.. Directory.GetFiles(Path.Combine(_root, "n"), "*", SearchOption.AllDirectories).Order()
            .Select(f => $"{f}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}|{File.GetLastWriteTimeUtc(f):O}|{File.GetCreationTimeUtc(f):O}")];
    }

    [Fact]
    public void Fichier_utilise_ou_charge_laisse_en_place()
    {
        var open = Create(@"zone\ouvert.tmp");
        var library = Path.Combine(_root, @"zone\charge.dll");
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), library);
        var engine = Sandbox.Engine(_root);
        var module = NativeLibrary.Load(library);
        try
        {
            // Ouvert en partageant tout : un simple renommage serait accepté par Windows.
            using var use = new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var results = engine.Execute(engine.Preview([Sandbox.Quarantine(open), Sandbox.Quarantine(library)]).Confirm());
            Assert.All(results, r => Assert.Equal(ActionState.Failed, r.State));
            Assert.True(File.Exists(open) && File.Exists(library));
        }
        finally { NativeLibrary.Free(module); }
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\A\\a.exe\" -x", @"C:\Program Files\A\a.exe")]
    [InlineData(@"C:\Program Files\A\a.exe -x", @"C:\Program Files\A\a.exe")]
    [InlineData(@"C:\Program Files\A\a -x", @"C:\Program Files\A\a.exe")]
    [InlineData(@"C:\Absent dossier\b.exe /q", @"C:\Absent dossier\b.exe")]
    [InlineData("rundll32.exe truc.dll,Main", "rundll32.exe")]
    [InlineData("\"C:\\sans fin", null)]
    public void Programme_retrouve_dans_la_commande(string command, string? expected) =>
        Assert.Equal(expected, StartupPrograms.Executable(command, p => p == @"C:\Program Files\A\a.exe"));

    [Fact]
    public void Etat_du_demarrage_lu_comme_Windows()
    {
        Assert.True(StartupPrograms.IsEnabled(null));
        foreach (var on in new byte[] { 0, 2, 4, 6 }) Assert.True(StartupPrograms.IsEnabled(new byte[] { on, 0 }));
        foreach (var off in new byte[] { 1, 3, 7 }) Assert.False(StartupPrograms.IsEnabled(new byte[] { off, 0 }));
        var programs = StartupPrograms.Read(); // lecture réelle, sans modification
        Assert.All(programs, p => Assert.False(string.IsNullOrEmpty(p.Command)));
    }

    [Fact]
    public void Signatures_controlees_localement()
    {
        Assert.Equal(SignatureState.Valid, Signature.Check(Path.Combine(Environment.SystemDirectory, "notepad.exe"))); // catalogue
        Assert.Equal(SignatureState.Valid, Signature.Check(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")));
        Assert.Equal(SignatureState.Missing, Signature.Check(typeof(CareTests).Assembly.Location));

        var altered = Path.Combine(_root, "modifie.exe");
        var bytes = File.ReadAllBytes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(altered, bytes);
        Assert.Equal(SignatureState.Invalid, Signature.Check(altered));
    }

    [Fact]
    public void Espace_disque_additionne_par_dossier()
    {
        Create(@"d\a\1", content: new string('x', 1000));
        Create(@"d\a\b\2", content: new string('x', 500));
        Create(@"d\3", content: new string('x', 10));
        var report = DiskUsage.Measure(Path.Combine(_root, "d"), null, TestContext.Current.CancellationToken);
        Assert.Equal((1510L, 3, 10L), (report.Root.Size, report.Root.Files, report.Root.OwnSize));
        Assert.Equal(("a", 1500L), (report.Root.Folders[0].Name, report.Root.Folders[0].Size));
        Assert.Equal([1000L, 500L, 10L], report.Largest.Select(f => f.Size));
    }
}
