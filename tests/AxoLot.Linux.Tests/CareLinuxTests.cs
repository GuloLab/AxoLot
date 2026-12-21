using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using AxoLot.Core;
using AxoLot.Linux;
using Xunit;

namespace AxoLot.Linux.Tests;

/// <summary>Maintenance Linux sur des dossiers factices. Rien du système ni du compte n'est modifié.</summary>
public sealed class CareLinuxTests : IDisposable
{
    // Pas /tmp : souvent un autre volume, que la quarantaine refuse à raison.
    private readonly string _root = Directory.CreateDirectory(Path.Combine(LinuxFile.Resolve(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), ".axolot-essais", Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _data;

    public CareLinuxTests()
    {
        LinuxPulse.UseSqlite();
        _data = Path.Combine(_root, "data");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Create(string relative, string content = "contenu")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private SafetyEngine Engine() => new(_data, [new UnixQuarantine<LinuxFile>([Path.Combine(_root, "n/*/Cache")], Path.Combine(_data, "quarantine"))]);

    private static ActionRequest Clean(string path) => new(ActionKind.QuarantineFile, path, null, "essai", Risk.Low, "https://exemple.test");

    private static JournalEntry Run(SafetyEngine engine, ActionRequest request) => engine.Execute(engine.Preview([request]).Confirm())[0];

    [Fact]
    public void Regles_livrees_valides()
    {
        Assert.Equal(14, LinuxRules.All.Count);
        Assert.All(LinuxRules.Zones, z => Assert.StartsWith("/", z));
        foreach (var path in new[] { "%HOME%/Documents", "%CACHE%", "%CACHE%/*/x", "%CACHE%/../x", "/etc/x", "%CACHE%/a/*" })
            Assert.Throws<InvalidDataException>(() => LinuxRules.Parse(new MemoryStream(Encoding.UTF8.GetBytes(
                $$"""[{"id":"a","category":"Linux","paths":["{{path}}"],"exclude":[],"minAgeDays":0,"processes":[],"risk":"Low","selected":true,"source":"https://x","license":"y"}]"""))));
    }

    private const string App = "[Desktop Entry]\nType=Application\nName=Essai\nName[fr]=Essai français\nExec=env A=1 /usr/bin/sleep 5\nX-GNOME-Autostart-enabled=true\n\n[Desktop Action x]\nHidden=non\n";

    [Fact]
    public void Demarrage_desactive_sans_toucher_au_systeme_puis_annule()
    {
        var user = Path.Combine(_root, "config/autostart");
        var system = Path.Combine(_root, "xdg/autostart");
        var original = Create("xdg/autostart/systeme.desktop", App);
        Create("xdg/autostart/interne.desktop", App.Replace("Type=", "NoDisplay=true\nType="));
        Create("xdg/autostart/ailleurs.desktop", App.Replace("Type=", "OnlyShowIn=Inconnu;\nType="));
        var mine = Create("config/autostart/a-moi.desktop", App.Replace("Name=Essai", "Hidden=true\nName=Essai"));
        File.SetUnixFileMode(mine, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.CreateSymbolicLink(Path.Combine(user, "lien.desktop"), original);
        var autostart = new Autostart(user, [system]);
        var engine = new SafetyEngine(_data, [new AutostartHandler(autostart)]);

        var programs = autostart.Read();
        Assert.Equal(["a-moi.desktop", "lien.desktop", "systeme.desktop"], programs.Select(p => Path.GetFileName(p.StateTarget)).Order());
        Assert.All(programs, p => Assert.Equal("/usr/bin/sleep", p.File));
        Assert.All(programs, p => Assert.True(p.FileExists));

        var entries = new List<JournalEntry>();
        foreach (var program in programs)
        {
            entries.Add(Run(engine, Autostart.Toggle(program, "essai", "https://exemple.test")));
            Assert.Equal(ActionState.Verified, entries[^1].State);
            Assert.Equal(!program.Enabled, autostart.Read().Single(p => p.StateTarget == program.StateTarget).Enabled);
        }
        Assert.Equal(App, File.ReadAllText(original));
        Assert.Contains("[Desktop Action x]\nHidden=non", File.ReadAllText(Path.Combine(user, "systeme.desktop")));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(mine));

        Assert.All(engine.Undo(entries.Select(e => e.Id)), e => Assert.Equal(ActionState.Undone, e.State));
        Assert.False(File.Exists(Path.Combine(user, "systeme.desktop")));
        Assert.Equal(original, new FileInfo(Path.Combine(user, "lien.desktop")).LinkTarget);
        Assert.Equal(programs, autostart.Read());

        var foreign = engine.Preview([new(ActionKind.SetAutostart, "/etc/passwd", "off", "", Risk.Low, ""), new(ActionKind.SetAutostart, Path.Combine(user, "../x.desktop"), "off", "", Risk.Low, "")]);
        Assert.All(foreign.Items, i => Assert.NotNull(i.Refusal));
    }

    [Theory]
    [InlineData("bash=5.2.21-2ubuntu4", true)]
    [InlineData("libc6:i386=2.39-0ubuntu8.13 g++=4:13.2.0-7ubuntu1", true)]
    [InlineData("", false)]
    [InlineData("bash", false)]
    [InlineData("-o=1", false)]
    [InlineData("bash=1.0-", false)]
    [InlineData("bash=1.0\n", false)]
    [InlineData("bash=$(id)", false)]
    [InlineData("./paquet.deb=1", false)]
    [InlineData("bash=1 --allow-downgrades", false)]
    public void Paquets_stricts(string argument, bool accepted)
    {
        if (accepted) Assert.NotEmpty(LinuxUpgradeHandler.Parse(argument));
        else Assert.Throws<SafetyException>(() => LinuxUpgradeHandler.Parse(argument));
    }

    [Fact]
    public void Listes_et_avancement_des_outils()
    {
        var apt = PackageManager.ParseApt("""
            Inst snapd [2.76.3+ubuntu24.04] (2.78+ubuntu24.04 Ubuntu:24.04/noble-updates [amd64])
            Inst linux-image-6.8.0-90-generic (6.8.0-90.91 Ubuntu:24.04/noble-updates [amd64])
            Inst libssl3t64 [3.0.13-0ubuntu3.15] (3.0.13-0ubuntu3.18 Ubuntu:24.04/noble-updates, Ubuntu:24.04/noble-security [amd64]) []
            Conf snapd (2.78+ubuntu24.04 Ubuntu:24.04/noble-updates [amd64])
            """);
        Assert.Equal([new("libssl3t64", "libssl3t64", "3.0.13-0ubuntu3.15", "3.0.13-0ubuntu3.18"), new("snapd", "snapd", "2.76.3+ubuntu24.04", "2.78+ubuntu24.04")], apt);
        Assert.Equal([new("acl", "acl.x86_64", "", "2.4.0-1.fc44")], PackageManager.ParseDnf("""{"upgrades":[{"name":"acl","arch":"x86_64","evr":"0:2.4.0-1.fc44","repository":"updates"}]}"""));
        Assert.Empty(PackageManager.ParseDnf("{}"));
        Assert.Equal("NetworkManager-1:1.56.1-2.fc44.x86_64", LinuxUpgradeHandler.Nevra("NetworkManager.x86_64", "1:1.56.1-2.fc44"));
        Assert.All(["linux-image-generic", "nvidia-driver-580", "kernel-core", "linux-firmware", "mesa-vulkan-drivers"], n => Assert.True(PackageManager.IsDriver(n)));
        Assert.All(["bash", "linux-libc-dev", "kernel-srpm-macros", "firefox"], n => Assert.False(PackageManager.IsDriver(n)));

        Assert.Equal("D0 D18 D100 I0 I7", Follow("dlstatus:1:0.0000:Retrieving", "Get:1 http://x", "dlstatus:1:18.7574:Retrieving", "dlstatus:3:100.0000:x", "pmstatus:dpkg-exec:0.0000:Running", "pmstatus:libc6:i386:7.6923:x"));
        Assert.Equal("D D25 D100 I10 I100", Follow("Total size of inbound packages is 186 KiB. Need to download 186 KiB.", "[1/4] libacl 100% |", "[4/4] Total 100%", "Running transaction", "[ 1/10] Verify", "[10/10] Removing"));

        static string Follow(params string[] lines)
        {
            var seen = new List<string>();
            var progress = new PackageProgress((phase, percent) => seen.Add($"{phase.ToString()[0]}{percent}"));
            foreach (var line in lines) progress.Add(line);
            return string.Join(' ', seen);
        }
    }

    [Fact]
    public void Journaux_anciens_reconnus_a_leur_nom()
    {
        var limit = new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc);
        string Name(DateTime start) => $"system@0123456789abcdef0123456789abcdef-0000000000000001-{(start - DateTime.UnixEpoch).Ticks / 10:x16}.journal";
        Assert.True(LinuxToolHandler.IsOldArchive(Name(limit.AddDays(-1)), limit));
        Assert.False(LinuxToolHandler.IsOldArchive(Name(limit.AddDays(1)), limit));
        Assert.True(LinuxToolHandler.IsOldArchive("system@0006000000000000-3fbe057100331ab0.journal~", limit)); // juin 2023, arrêt brutal
        Assert.False(LinuxToolHandler.IsOldArchive("system@000662ecfd475051-3fbe057100331ab0.journal~", DateTime.UnixEpoch.AddTicks(0x000662ecfd475051 * 10)));
        Assert.False(LinuxToolHandler.IsOldArchive("system.journal", limit));
        Assert.False(LinuxToolHandler.IsOldArchive("user-1000.journal", limit));
    }

    /// <summary>Même protocole que le processus root, en mémoire : commandes typées seulement, état contrôlé à nouveau.</summary>
    [Fact]
    public async Task Canal_admin_refuse_tout_ce_qui_n_est_pas_une_commande()
    {
        var path = Create("n/P/Cache/a");
        var (up, down) = (new Pipe(), new Pipe());
        var server = LinuxElevatedServer.RunAsync(up.Reader.AsStream(), down.Writer.AsStream(), Engine);
        var (input, output) = (down.Reader.AsStream(), up.Writer.AsStream());
        Assert.Null((await ElevatedProtocol.ReadAsync<ElevatedReply>(input, TestContext.Current.CancellationToken)).Error);

        var stale = await LinuxElevatedClient.ExchangeAsync(input, output, new ExecuteCommand([new(Clean(path), "autre état")]));
        Assert.Equal(ActionState.Abandoned, stale.Entries!.Single().State);
        var tool = await LinuxElevatedClient.ExchangeAsync(input, output, new ExecuteCommand([new(new(ActionKind.RunTool, "rm", "-rf /", "", Risk.Low, ""), "")]));
        Assert.Equal(ActionState.Abandoned, tool.Entries!.Single().State);

        Assert.NotNull((await LinuxElevatedClient.ExchangeAsync(input, output, new SsdsCommand())).Ssds); // vide sans NVMe, jamais une erreur

        await output.WriteAsync(new byte[] { 8, 0, 0, 0 }.Concat("rm -rf /"u8.ToArray()).ToArray(), TestContext.Current.CancellationToken);
        Assert.NotNull((await ElevatedProtocol.ReadAsync<ElevatedReply>(input, TestContext.Current.CancellationToken)).Error);
        await server.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken); // pas de deuxième chance
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Outil_lu_jusqu_au_bout_meme_disque_plein_ou_sortie_gardee_ouverte()
    {
        var full = LinuxTool.Run("/usr/bin/seq", ["1", "100000"], "/dev/full");
        Assert.Equal(0, full.Code);
        Assert.EndsWith("\n100000\n", full.Output);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("ok\n", LinuxTool.Run("/bin/sh", ["-c", "sleep 20 & echo ok"]).Output);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(12));
    }

    [Fact]
    public void Dnf_depot_manquant_signale_et_reponse_illisible_refusee()
    {
        const string head = "Updating and loading repositories:\n Fedora 44 - x86_64 - Updates           100% |  43.5 KiB/s |  18.8 KiB |  00m00s\n";
        Assert.Null(PackageManager.MissingRepositories(head));
        Assert.Equal("axo faux", PackageManager.MissingRepositories(head + " axo faux                               ???% |   0.0   B/s |   0.0   B |  00m00s\n>>> Usable URL not found\n"));
        foreach (var json in new[] { "{", """{"upgrades":[{}]}""", """{"upgrades":3}""" }) Assert.Throws<SafetyException>(() => PackageManager.ParseDnf(json));
    }

    [Fact]
    public void Demarrage_annulable_apres_la_disparition_du_fichier_systeme()
    {
        var (user, system) = (Path.Combine(_root, "autostart-u"), Path.Combine(_root, "autostart-s"));
        Directory.CreateDirectory(system);
        File.WriteAllText(Path.Combine(system, "x.desktop"), App);
        var autostart = new Autostart(user, [system]);
        var engine = new SafetyEngine(_data, [new AutostartHandler(autostart)]);
        var entry = Run(engine, Autostart.Toggle(Assert.Single(autostart.Read()), "essai", "https://exemple.test"));
        Assert.Equal(ActionState.Verified, entry.State);
        File.Delete(Path.Combine(system, "x.desktop"));
        Assert.Equal(ActionState.Undone, Assert.Single(engine.Undo([entry.Id])).State);
        Assert.False(File.Exists(Path.Combine(user, "x.desktop")));
    }

    [Fact]
    public void Mise_a_jour_d_AxoLot_seulement_vers_une_version_plus_recente_du_paquet()
    {
        Assert.Equal("2.0.0-beta.7", LinuxSelfUpdate.FromPackage("2.0.0~beta.7", rpm: false));
        Assert.Equal("2.0.0-beta.7", LinuxSelfUpdate.FromPackage("2.0.0~beta.7-1", rpm: true));
        Assert.Equal("2.1.0", LinuxSelfUpdate.FromPackage("2.1.0-1", rpm: true));
        string? installed = "2.0.0-beta.6";
        var handler = new LinuxSelfUpdateHandler(_data, () => installed);
        ActionRequest To(string version, string? argument = null) => new(ActionKind.UpdateAxoLot, version, argument, "", Risk.Medium, "");
        Assert.Equal("2.0.0-beta.6", handler.Capture(To("2.0.0-beta.7")).Before);
        foreach (var request in new[] { To("2.0.0-beta.6"), To("2.0.0-beta.5"), To("2.0"), To("../x"), To("2.0.0-beta.7", "--x") }) Assert.Throws<SafetyException>(() => handler.Capture(request));
        var entry = new JournalEntry("a", "s", default, To("2.0.0-beta.7"), Reversibility.None, "2.0.0-beta.6", null, 0, ActionState.Prepared, null);
        foreach (var (version, state) in new[] { ("2.0.0-beta.6", ActualState.Before), ("2.0.0-beta.7", ActualState.After), (null, ActualState.Unknown) })
        {
            installed = version;
            Assert.Equal(state, handler.Inspect(entry));
        }
        installed = null;
        Assert.Throws<SafetyException>(() => handler.Capture(To("2.0.0-beta.7"))); // archive portable
    }
}
