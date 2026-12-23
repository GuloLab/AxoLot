using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Maintenance avancée : refus, lectures et textes. Les vraies modifications sont essayées en VM.</summary>
public sealed class AdvancedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));

    public AdvancedTests()
    {
        WindowsSafety.UseWindowsSqlite();
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static ActionRequest Request(ActionKind kind, string target, string? argument = null) => new(kind, target, argument, "Essai", Risk.Low, "Test");

    private static InstalledProgram Program(string name, string? publisher = null, string key = "HKCU|x", string? folder = null) =>
        new(key, name, "1.0", publisher, 0, null, folder, "x.exe");

    [Fact]
    public void Winget_lit_le_tableau_sans_deviner()
    {
        const string table = """
            Nom            ID            Version        Disponible
            ----------------------------------------------------------
            Logitech G HUB Logitech.GHUB 2026.8.1032158 2026.8.1032159
            Outil au nom très lon… Editeur.OutilAuNomTr… 1.0 2.0
            Vieux outil    Vieux.Outil   < 1.2.0        1.3.0
            3 mises à niveau disponibles.

            Les packages suivants ont une mise à niveau, mais exigent un ciblage explicite :
            Nom     ID              Version Disponible
            ------------------------------------------
            Discord Discord.Discord 1.0.9   1.0.10
            """;
        var updates = Winget.Parse(table.ReplaceLineEndings("\r\n"), out var unreadable);
        Assert.Equal([new("Logitech G HUB", "Logitech.GHUB", "2026.8.1032158", "2026.8.1032159"), new("Vieux outil", "Vieux.Outil", "< 1.2.0", "1.3.0"),
            new("Discord", "Discord.Discord", "1.0.9", "1.0.10")], updates);
        Assert.Equal(1, unreadable);
        Assert.Empty(Winget.Parse("Aucune mise à niveau disponible.", out _));
        Assert.Equal("1.0.9", Winget.InstalledVersion(table, "discord.discord"));
        Assert.Null(Winget.InstalledVersion(table, "Discord"));
    }

    [Theory]
    [InlineData("--all", "1.0")]
    [InlineData("Editeur.Outil", "1.0 --force")]
    [InlineData("Editeur.Outil --override x", "1.0")]
    [InlineData("SansPoint", "1.0")]
    [InlineData("Editeur.Outil", null)]
    public void Mise_a_jour_refuse_toute_option_cachee(string id, string? version) =>
        Assert.Throws<SafetyException>(() => new UpgradeHandler().Capture(Request(ActionKind.UpgradePackage, id, version)));

    [Theory]
    [InlineData("cmd.exe")]
    [InlineData("3")]
    [InlineData("SystemFiles /x")]
    [InlineData("ComponentCleanup /ResetBase")]
    [InlineData("WindowsTemp")]
    [InlineData("DiskScan")]
    [InlineData("DiskScan c:")]
    [InlineData("DiskScan C:\\")]
    [InlineData("DiskFix C: /r")]
    [InlineData("DiskScan ?:")]
    public void Outil_hors_liste_refuse(string target) =>
        Assert.Throws<SafetyException>(() => new ToolHandler(_root).Capture(Request(ActionKind.RunTool, target)));

    [Fact]
    public void Outil_coupe_avant_la_fin_reste_a_verifier()
    {
        var handler = new ToolHandler(_root);
        var request = Request(ActionKind.RunTool, "SystemFiles");
        var entry = new JournalEntry("a", "s", DateTimeOffset.Now, request, handler.Reversibility, "", null, 0, ActionState.Prepared, null);
        entry = entry with { Backup = handler.Prepare("a", request) };
        Assert.Equal(ActualState.Before, handler.Inspect(entry));
        File.WriteAllText(entry.Backup!, "Vérification 12 %");
        Assert.Equal(ActualState.Unknown, handler.Inspect(entry));
        File.WriteAllText(entry.Backup!, "Fin.\r\nAxoLot: OK\r\n");
        Assert.Equal(ActualState.After, handler.Inspect(entry));
    }

    /// <summary>Sortie de la documentation de Microsoft, puis une région qui écrit les nombres autrement.</summary>
    [Fact]
    public void Magasin_de_composants_mesure_sans_rien_inventer()
    {
        const string report = "Component Store (WinSxS) information:\r\n\r\nWindows Explorer Reported Size of Component Store : 4.98 GB\r\n\r\nActual Size of Component Store : 4.88 GB\r\n\r\n"
            + "    Shared with Windows : 4.38 GB\r\n    Backups and Disabled Features : 506.90 MB\r\n    Cache and Temporary Data : 279.52 KB\r\n\r\nDate of Last Cleanup : 2021-06-24 23:32:22\r\n\r\n"
            + "Number of Reclaimable Packages : 0\r\nComponent Store Cleanup Recommended : No\r\n\r\nThe operation completed successfully.\r\n";
        var expected = (long)(506.90 * 1024 * 1024) + (long)(279.52 * 1024);
        Assert.Equal((expected, false), (WindowsSpace.Components(report).Size, WindowsSpace.Components(report).Worth));
        Assert.Equal((expected, true), (WindowsSpace.Components(report.Replace("6.90", "6,90").Replace("9.52", "9,52").Replace(": No", ": Yes")).Size, WindowsSpace.Components(report.Replace(": No", ": Yes")).Worth));
        Assert.Equal(1L << 30, WindowsSpace.Components("    Backups and Disabled Features : 1,024.00 MB\r\n    Cache and Temporary Data : 0 bytes\r\n").Size);
        // Relevé dans une VM Windows 10 après un nettoyage : deux espaces devant « 0 bytes ».
        Assert.Equal((long)(2.44 * (1L << 30)), WindowsSpace.Components("    Backups and Disabled Features : 2.44 GB\r\n    Cache and Temporary Data :  0 bytes\r\n").Size);
        Assert.Equal((null, false), (WindowsSpace.Components("Erreur : 87").Size, WindowsSpace.Components("Erreur : 87").Worth));
    }

    [Fact]
    public void Dossier_temporaire_de_Windows_garde_ce_qui_a_moins_de_sept_jours()
    {
        WindowsSafety.UseWindowsSqlite();
        var root = NativeFile.Resolve(_root);
        var temp = Path.Combine(root, "temp");
        void Make(string name, int days)
        {
            var path = Path.Combine(temp, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, name);
            File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-days));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-days));
        }
        Make("vieux.log", 8);
        Make("recent.log", 6);
        Make(@"installation\vieux.cab", 30);
        Make(@"installation\recent.txt", 1);
        Make("change.log", 9);
        var engine = new SafetyEngine(Path.Combine(root, "admin"), [new QuarantineHandler([temp], Path.Combine(root, "admin", "quarantine"))]);
        var facts = WindowsSpace.Read(engine, temp);
        Assert.Equal(["change.log", "vieux.log"], facts.Files.Select(f => Path.GetFileName(f.Path)).Order());
        File.AppendAllText(Path.Combine(temp, "change.log"), "un service écrit encore"); // après la mesure
        var plan = WindowsSpace.Quarantine(facts, "Essai");
        var results = engine.Execute(engine.Preview(plan.Items.Select(i => i.Request)).Expecting([.. plan.Items.Select(i => i.Snapshot!.Before)]).Confirm());
        Assert.Equal([ActionState.Verified], results.Where(r => r.Request.Target.EndsWith("vieux.log", StringComparison.Ordinal)).Select(r => r.State));
        Assert.Equal(["change.log", "recent.log", "recent.txt", "vieux.cab"], Directory.GetFiles(temp, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Taches_de_Windows_et_autres_planifications_refusees()
    {
        var plan = WindowsSafety.PreviewAdmin(new[] { @"\Microsoft\Windows\Defrag\ScheduledDefrag", @"\microsoft\windows\x", "sans barre", @"\a\..\Microsoft\x", "/Microsoft/x" }
            .Select(t => Request(ActionKind.SetTaskEnabled, t, "false")));
        Assert.All(plan.Items, i => Assert.Contains("jamais modifiée", i.Refusal));
        Assert.Throws<SafetyException>(() => new ScanScheduleHandler().Capture(Request(ActionKind.SetScanSchedule, @"\Autre", "Daily")));
        Assert.Throws<SafetyException>(() => new ScanScheduleHandler().Capture(Request(ActionKind.SetScanSchedule, ScanScheduleHandler.Target, "Hourly")));
    }

    [Fact]
    public void Confidentialite_ne_donne_acces_qu_a_ses_propres_valeurs()
    {
        const string system = @"HKLM\Software\Policies\Microsoft\Windows\System|";
        var plan = WindowsSafety.PreviewAdmin([Request(ActionKind.SetRegistryValue, system + "EnableSmartScreen"), Request(ActionKind.SetRegistryValue, system + @"x|EnableActivityFeed"),
            Request(ActionKind.SetRegistryValue, @"HKLM\Software\Policies\Microsoft\Windows Defender|DisableAntiSpyware")]);
        Assert.All(plan.Items, i => Assert.Contains("non autorisée", i.Refusal));
        Assert.All(PrivacySetting.All.Concat(PrivacySetting.Hardening), s =>
        {
            Assert.StartsWith("https://learn.microsoft.com/", s.Source, StringComparison.Ordinal);
            Assert.Single(s.Values.Select(v => v.Target[..4]).Distinct()); // jamais admin et utilisateur mélangés
            Assert.All(s.Values, v => Assert.False(v.IsPrivate(v.Normal)));
        });
        // Un réglage plus strict compte comme protégé : l'interrupteur ne doit jamais l'affaiblir.
        Assert.True(PrivacySetting.All.Single(s => s.Id == "Diagnostics").Values[0].IsPrivate(0));
    }

    [Fact]
    public void Simulation_bloque_action_annulation_et_purge()
    {
        var zone = Directory.CreateDirectory(Path.Combine(_root, "zone")).FullName;
        var file = Path.Combine(zone, "a.txt");
        File.WriteAllText(file, "a");
        var simulated = true;
        var engine = new SafetyEngine(Path.Combine(_root, "data"), [new QuarantineHandler([zone], Path.Combine(_root, "data", "quarantine"))]) { Simulated = () => simulated };
        var plan = engine.Preview([Request(ActionKind.QuarantineFile, file)]);
        Assert.Null(plan.Items[0].Refusal); // l'aperçu reste complet
        Assert.Contains("1 action ", Assert.Throws<SafetyException>(() => engine.Execute(plan.Confirm())).Message);
        Assert.True(File.Exists(file));
        Assert.Empty(engine.Journal.Recent(10));

        simulated = false;
        var entry = engine.Execute(plan.Confirm()).Single();
        simulated = true;
        Assert.Throws<SafetyException>(() => engine.Undo([entry.Id]));
        Assert.Throws<SafetyException>(() => engine.Purge([entry.Id]));
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(entry.Backup));
    }

    [Theory]
    [InlineData("7-Zip 24.08 (x64)", "7-Zip")]
    [InlineData("Notepad++ (64-bit x64)", "Notepad++")]
    [InlineData("Python 3.12.4 (64-bit)", "Python")]
    [InlineData("Mozilla Firefox (x64 fr)", "Mozilla Firefox")]
    [InlineData("Inno Setup version 7.1.1", "Inno Setup")]
    [InlineData("Office 2021", "Office 2021")]
    public void Nom_de_programme_sans_version(string full, string expected) => Assert.Equal(expected, InstalledPrograms.ShortName(full));

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\unins000.exe\" /x", @"C:\Program Files\App\unins000.exe", "/x")]
    [InlineData(@"C:\Program Files\App\unins000.exe /x y", @"C:\Program Files\App\unins000.exe", "/x y")]
    [InlineData("msiexec.exe /X{A}", "msiexec.exe", "/X{A}")]
    public void Commande_de_desinstallation_decoupee(string command, string file, string arguments) =>
        Assert.Equal((file, arguments), UninstallHandler.Split(command, p => p == @"C:\Program Files\App\unins000.exe"));

    [Fact]
    public void Restes_seulement_sous_le_nom_exact()
    {
        foreach (var folder in new[] { "MonApp", "MonAppPro", @"Editeur\MonApp", @"Autre\MonApp", @"Microsoft\MonApp", "Microsoft" })
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_root, folder)).FullName, "f.txt"), "x");
        string[] Find(InstalledProgram p, params InstalledProgram[] others) =>
            [.. Leftovers.Find(p, others, [_root]).Select(f => Path.GetRelativePath(_root, f.Path)).Order()];

        Assert.Equal([@"Editeur\MonApp", "MonApp"], Find(Program("MonApp 2.1.0", "Editeur SARL")));
        Assert.Empty(Find(Program("MonApp 2.1.0", "Editeur"), Program("MonApp (x64)", key: "HKCU|y"))); // une autre édition s'en sert encore
        Assert.Empty(Find(Program("Microsoft", "Microsoft")));
        Assert.False(Leftovers.IsAllowed(@"C:\Windows\Temp"));
        Assert.False(Leftovers.IsAllowed(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Packages"));
        Assert.False(Leftovers.IsAllowed(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\a\b\c"));
    }

    [Fact]
    public void Lectures_du_PC_sans_droits()
    {
        Assert.Equal(9, SecurityStatus.Read().Count);
        Assert.Contains(Inventory.Services(), s => s is { Name: "RpcSs", Locked: true, IsWindows: true, Start: ServiceStart.Automatic });
        Assert.DoesNotContain(ScheduledTasks.Read(), t => t.Path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(InstalledPrograms.Read());
        _ = Inventory.Problems();
    }

    [Fact]
    public void Chaque_element_a_ses_textes()
    {
        var keys = PrivacySetting.All.Concat(PrivacySetting.Hardening).SelectMany(s => new[] { $"Privacy{s.Id}", $"Privacy{s.Id}Text" })
            .Concat(Enum.GetNames<RepairTool>().SelectMany(t => new[] { $"Tool{t}", $"Tool{t}Text" }))
            .Concat(SecurityStatus.Read().SelectMany(s => new[] { $"Security{s.Id}", $"Security{s.Id}Good", $"Security{s.Id}Bad" }))
            .Concat(Enum.GetNames<ServiceStart>().Select(s => "Start" + s));
        Assert.All(keys, k => Assert.False(string.IsNullOrEmpty(Strings.ResourceManager.GetString(k)), k));
    }

    [Fact]
    public void Accueil_classe_la_securite_sans_la_surestimer()
    {
        var checks = WindowsHome.Security([new("Antivirus", SecurityState.Bad), new("Firewall", SecurityState.Unknown), new("Encryption", SecurityState.Bad, "C:"), new("Uac", SecurityState.Good)]).ToList();
        Assert.Equal([CheckState.Important, CheckState.Unavailable, CheckState.Advice, CheckState.Ok], checks.Select(c => c.State));
        var found = ScheduledScan.Find([("a", () => checks), ("b", () => throw new InvalidOperationException())]);
        Assert.Equal([CheckState.Important, CheckState.Advice], found.Select(c => c.State));
    }

    [Fact]
    public void Rapport_lisible_quel_que_soit_l_outil()
    {
        Assert.Equal(["Version : 1", "[== 100.0% ==]", "Terminé"],
            ToolHandler.Condense(["", "Version : 1", "", "[=  5.0%  ]", "", "[== 100.0% ==]", "Terminé "]));
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        foreach (var (written, fallback) in new[] { (65001, 850), (850, 850), (1252, 1252) })
            Assert.Equal("déjà réparé", ToolHandler.Decode(System.Text.Encoding.Latin1.GetString(System.Text.Encoding.GetEncoding(written).GetBytes("déjà réparé")), System.Text.Encoding.GetEncoding(fallback)));
    }

    [Fact]
    public void Version_retenue_par_une_strategie_signalee_avec_la_fin_de_support()
    {
        Assert.Equal("24H2", WindowsSupport.Pinned(1, "24H2"));
        Assert.Equal("24H2", WindowsSupport.Pinned("24H2", null));
        Assert.All(new object?[] { null, 0, 1, "1" }, v => Assert.Null(WindowsSupport.Pinned(v, v is 0 ? "24H2" : null)));

        var windows = WindowsSupport.For(26100, "Professional");
        DateOnly after = new(2026, 12, 17), before = new(2026, 1, 1);
        Assert.Contains("TargetReleaseVersion", WindowsHome.Support(windows, after, "24H2").Proof);
        Assert.DoesNotContain("TargetReleaseVersion", WindowsHome.Support(windows, after).Proof);
        Assert.DoesNotContain("TargetReleaseVersion", WindowsHome.Support(windows, before, "24H2").Proof);
        Assert.Equal([SecurityState.Bad, SecurityState.Good], new[] { after, before }.Select(d => SecurityStatus.Support(windows, d).Item1));
    }
}
