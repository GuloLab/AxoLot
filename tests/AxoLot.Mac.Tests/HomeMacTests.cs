using System.Xml.Linq;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.UI;
using Xunit;

namespace AxoLot.Mac.Tests;

/// <summary>Accueil et chronologie macOS, sur des extraits relevés sur un Mac, puis sur le système lui-même.</summary>
public sealed class HomeMacTests
{
    private static XElement Plist(string xml) => Native.Plist($"<plist version=\"1.0\">{xml}</plist>")!;
    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Historique_d_installation_et_applications()
    {
        static string Item(string date, string name, string version, string by) =>
            $"<dict><key>date</key><date>{date}</date><key>displayName</key><string>{name}</string><key>displayVersion</key><string>{version}</string><key>processName</key><string>{by}</string></dict>";
        var history = MacEvents.History(Plist("<array>" + Item("2026-12-14T04:24:40Z", "macOS 15.8.3", "15.8.3", "softwareupdated") + Item("2026-12-14T04:25:08Z", "Safari", "27.2", "softwareupdated")
            + Item("2026-12-15T03:00:00Z", "Essai", "1.2", "Installer") + "<dict><key>displayName</key><string>sans date</string></dict></array>"));
        Assert.Equal([("macOS 15.8.3", true), ("Safari", true), ("Essai", false)], history.Select(i => (i.Name, i.System)));
        Assert.Equal(At("2026-12-14T04:24:40Z"), history[0].Time);

        var root = Directory.CreateTempSubdirectory("axolot-").FullName;
        try
        {
            foreach (var (name, version) in new[] { ("Essai", "1.2"), ("Copie", "3.0"), ("Safari", "27.2") })
            {
                Directory.CreateDirectory($"{root}/{name}.app/Contents");
                File.WriteAllText($"{root}/{name}.app/Contents/Info.plist", $"<plist version=\"1.0\"><dict><key>CFBundleShortVersionString</key><string>{version}</string></dict></plist>");
            }
            Directory.CreateDirectory(root + "/Vide.app");
            // Essai prend la date de l'historique, la copie n'en a pas, Safari est déjà suivi par les mises à jour.
            Assert.Equal([("Copie", "3.0", null), ("Essai", "1.2", (DateTimeOffset?)At("2026-12-15T03:00:00Z"))],
                MacEvents.Programs([root], history).OrderBy(p => p.Name).Select(p => (p.Name, p.Version, p.Time)));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static PcEvent? Report(string file, string text) => MacEvents.Report(file, new StringReader(text));

    private const string Panic = """
        {"bug_type":"210","timestamp":"2026-12-19 11:00:30.00 +0100","os_version":"macOS 15.8.3","incident_id":"P1"}
        {"date":"2026-12-19 11:00:29.10 +0100","panicString":"panic(cpu 2 caller 0xfffffe00): \"essai\" @test.c:1\nDebugger message: panic\nKernel Extensions in backtrace:\n   com.apple.driver.AppleUSB(1.2)[AA]@0x1->0x2\n      dependency: com.apple.iokit.IOPCIFamily(2.9)[BB]@0x3->0x4\n   com.editeur.pilote(3.1)[CC]@0x5->0x6\n\nProcess name: kernel_task\n   com.autre.pilote(1)[DD]"}
        """;

    [Fact]
    public void Rapports_de_diagnostic()
    {
        var crash = Report("Essai-2026-12-19-105128.ips", """
            {"app_name":"Essai","timestamp":"2026-12-19 10:51:28.00 +0000","app_version":"1.2","bug_type":"309","incident_id":"A1"}
            {"captureTime" : "2026-12-19 10:51:27.3738 +0000","exception" : {"type":"EXC_CRASH","signal":"SIGABRT"}}
            """)!;
        Assert.Equal((EventKind.AppCrash, "A1", "Essai", "1.2", "SIGABRT"), (crash.Kind, crash.Key, crash.Title, crash.Detail, crash.Subject));
        Assert.Equal(At("2026-12-19T10:51:27.3738Z"), crash.Time);
        Assert.Null(Report("ExcUserFault_lsd.ips", "{\"bug_type\":\"385\",\"timestamp\":\"2026-12-19 10:51:28.00 +0000\"}\n{}"));

        var panic = Report("panic-full.ips", Panic)!;
        Assert.Equal((EventKind.Crash, "panic(cpu 2 caller 0xfffffe00): \"essai\" @test.c:1", "com.editeur.pilote"), (panic.Kind, panic.Detail, panic.Crash!.Driver));

        var hang = Report("Essai_2026.hang", "Date/Time:        2026-12-15 05:02:16.657 +0000\nEnd time:         x\nCommand:          Essai\n")!;
        Assert.Equal((EventKind.AppHang, "Essai", At("2026-12-15T05:02:16.657Z")), (hang.Kind, hang.Title, hang.Time));
        var gpu = Report("Kernel_2026.gpuRestart", "Mon Dec  7 19:49:49 2026\n\nEvent:               GPU Reset\nDate/Time:           Mon Dec  7 19:49:49 2026\nApplication:         \nPath:                /System/com.apple.WebKit.GPU\n")!;
        Assert.Equal((EventKind.Display, "com.apple.WebKit.GPU", new DateTime(2026, 12, 7, 19, 49, 49)), (gpu.Kind, gpu.Detail, gpu.Time.LocalDateTime));
    }

    [Fact]
    public void Coupure_sans_arret_note_et_arret_du_noyau()
    {
        static MacEvents.Session S(short type, int hour) => new(type, At("2026-12-19T00:00:00Z").AddHours(hour));
        // Démarrage, arrêt, démarrage, session, démarrage sans arrêt, démarrage sans arrêt. Relus du plus récent au plus ancien, comme par macOS.
        MacEvents.Session[] sessions = [S(2, 10), S(2, 8), S(7, 5), S(2, 4), S(11, 3), S(2, 1)];
        var crashes = MacEvents.Crashes(sessions, [Report("panic-full.ips", Panic)!], At("2026-12-18T00:00:00Z"));
        Assert.Equal([(5, 8, false), (8, 10, true)], crashes.Select(c => (c.Time.Hour, c.Crash!.BootedAt.Hour, c.Crash.Dump is not null)));
        Assert.Empty(MacEvents.Crashes(sessions, [], At("2026-12-20T00:00:00Z")));

        var story = CrashStory.Explain(crashes[1], [], _ => false);
        Assert.Equal((CrashFamily.Panic, Confidence.Medium, "com.editeur.pilote"), (story.Family, story.Confidence, story.Driver));
        Assert.Equal(CrashFamily.Power, CrashStory.Explain(crashes[0], [], _ => false).Family);
        Assert.Single(MacEvents.Crashes([S(2, 1)], [Report("panic-full.ips", Panic)!], default)); // démarrages effacés
    }

    [Fact]
    public void Constats_propres_a_macOS()
    {
        Assert.Equal(["macOS Sequoia 15.8.4", "Safari"], MacSystem.Updates("Software Update Tool\n\nSoftware Update found the following new or updated software:\n* Label: macOS Sequoia 15.8.4-24H326\n"
            + "\tTitle: macOS Sequoia 15.8.4, Version: 15.8.4, Size: 3000KiB, Recommended: YES, Action: restart, \n* Label: Safari27.3-1\n\tTitle: Safari, Version: 27.3, Size: 1KiB\n"));
        Assert.Empty(MacSystem.Updates("Software Update Tool\n\nNo new software available.\n"));
        Assert.Equal((0, 1), (MacSystem.Backups(Plist("<dict/>")), MacSystem.Backups(Plist("<dict><key>Destinations</key><array><dict><key>Name</key><string>Disque</string></dict></array></dict>"))));
        Assert.Null(MacSystem.Answer((0, "System Integrity Protection status: unknown (Custom Configuration).", ""), "status: enabled", "status: disabled"));
        Assert.Equal((CheckState.Ok, CheckState.Important, CheckState.Unavailable), (MacHome.Disk("Verified").State, MacHome.Disk("Failing").State, MacHome.Disk("Not Supported").State));

        static Dictionary<string, XElement> Battery(string raw, int max) => new() { ["DesignCapacity"] = Plist("<integer>5000</integer>"), ["MaxCapacity"] = Plist($"<integer>{max}</integer>"), ["AppleRawMaxCapacity"] = Plist(raw) };
        Assert.Equal([4500L, 4200L], MacSystem.Batteries([Battery("<integer>4500</integer>", 100), Battery("<false/>", 4200), Battery("<false/>", 100)]).Select(b => b.Full)); // la dernière ne dit rien
    }

    /// <summary>Sur le Mac lui-même : chaque source répond, et la liste va au journal de l'essai.</summary>
    [Fact]
    public void Sources_reelles()
    {
        var unread = new List<string>();
        var events = MacEvents.Read(DateTimeOffset.Now.AddYears(-1), unread);
        foreach (var e in events.OrderBy(e => e.Time)) Console.WriteLine($"{e.Time:u} {e.Kind} « {e.Title} » {e.Detail} [{e.Subject}] {e.Proof}");
        Assert.Empty(unread);
        Assert.Contains(events, e => e.Kind == EventKind.Update && e.Title.StartsWith("macOS", StringComparison.Ordinal));
        var programs = MacEvents.Programs();
        Console.WriteLine(string.Join(", ", programs.Select(p => $"{p.Name} {p.Version} {p.Time:d}")));
        Assert.NotEmpty(programs);
        foreach (var d in MacSystem.Drives()) Console.WriteLine($"{d.Name} {d.TotalFreeSpace} / {d.TotalSize}");
        Assert.Single(MacSystem.Drives());
        foreach (var (name, run) in MacHome.Platform.Checks)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var c in run()) Console.WriteLine($"{name} ({watch.ElapsedMilliseconds} ms) : {c.State} {c.Title} | {c.Proof}");
        }
    }
}
