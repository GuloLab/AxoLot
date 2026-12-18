using System.Text;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

public sealed class EventTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));

    public EventTests() => WindowsSafety.UseWindowsSqlite();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static InstalledItem App(string version, DateTimeOffset? time = null) => new("HKCU|app", $"App {version}", "App", version, "Éditeur", time ?? Now, false);

    private static PcEvent Crash(uint code, string? driver = null, bool button = false) => new(Now, EventKind.Crash, "c", "", "", "Kernel-Power 41",
        Crash: new(code, [1, 2, 3, 4], Now.AddMinutes(2), PowerButton: button, Driver: driver));

    private static PcEvent Fact(EventKind kind, DateTimeOffset time, string subject = "") => new(time, kind, kind + subject, subject, "", "", Subject: subject);

    private static string Xml(string provider, int id, DateTimeOffset time, string data) =>
        $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='{provider}'/><EventID Qualifiers='0'>{id}</EventID><Level>2</Level>"
        + $"<TimeCreated SystemTime='{time.UtcDateTime:O}'/><EventRecordID>{id}</EventRecordID><Channel>System</Channel></System><EventData>{data}</EventData></Event>";

    private static List<PcEvent> Translate(params string[] xml) => EventCollector.Translate([.. xml.Select(x => LogEntry.Parse(x)!)], _ => "", _ => null);

    [Fact]
    public void Compares_inventories_and_never_doubles_a_fact()
    {
        using var store = new EventStore(Path.Combine(_root, "events.db"));
        store.Collect([Fact(EventKind.Update, Now)], [App("1.0", Now.AddDays(-30))], Now);
        store.Collect([Fact(EventKind.Update, Now)], [App("1.0", Now.AddDays(-30))], Now.AddHours(1));
        Assert.Equal(2, store.Read(DateTimeOffset.UnixEpoch).Count);

        store.Collect([], [App("2.0", Now.AddDays(1))], Now.AddDays(2));
        var updated = Assert.Single(store.Read(DateTimeOffset.UnixEpoch), e => e.Kind == EventKind.ProgramUpdated);
        Assert.Equal(("1.0 > 2.0", Now.AddDays(1)), (updated.Detail, updated.Time));

        // Panne : la date la plus tardive reste. Pilote : la première.
        store.Add([Fact(EventKind.Crash, Now), Fact(EventKind.Driver, Now)]);
        store.Add([Fact(EventKind.Crash, Now.AddMinutes(-9)), Fact(EventKind.Driver, Now.AddMinutes(9))]);
        Assert.All(store.Read(DateTimeOffset.UnixEpoch).Where(e => e.Kind is EventKind.Crash or EventKind.Driver), e => Assert.Equal(Now, e.Time));

        store.Collect([], [], Now.AddDays(3)); // lecture ratée : aucun programme ne « disparaît »
        Assert.DoesNotContain(store.Read(DateTimeOffset.UnixEpoch), e => e.Kind == EventKind.ProgramRemoved);

        store.Collect([], [], Now.AddDays(9), complete: false); // journal illisible : la suite repart de la dernière collecte complète
        Assert.Equal(Now.AddDays(3).ToUnixTimeMilliseconds(), store.LastCollect!.Value.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void Merges_the_three_traces_of_one_crash()
    {
        // SYSTEMTIME local puis UTC : 17 décembre 2026, 11:58:30 UTC.
        ushort[] local = [2026, 12, 4, 17, 12, 58, 30, 0], utc = [2026, 12, 4, 17, 11, 58, 30, 0];
        var binary = Convert.ToHexString([.. local.Concat(utc).SelectMany(BitConverter.GetBytes)]);
        var crash = Assert.Single(Translate(
            Xml("Microsoft-Windows-Kernel-Power", 41, Now, "<Data Name='BugcheckCode'>209</Data><Data Name='BugcheckParameter1'>0x10</Data><Data Name='PowerButtonTimestamp'>0</Data>"),
            Xml("EventLog", 6008, Now.AddSeconds(5), $"<Data>12:58:30</Data><Data>17/12/2026</Data><Binary>{binary}</Binary>"),
            Xml("Microsoft-Windows-WER-SystemErrorReporting", 1001, Now.AddSeconds(40), "<Data Name='param1'>0x000000d1 (0x1, 0x2, 0x3, 0xfffff80000001234)</Data><Data Name='param2'>C:\\Windows\\Minidump\\x.dmp</Data>")));
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 11, 58, 30, TimeSpan.Zero), crash.Time);
        Assert.Equal(0xD1u, crash.Crash!.Code);
        Assert.Equal([1, 2, 3, 0xfffff80000001234], crash.Crash.Parameters);
        Assert.Equal(Now, crash.Crash.BootedAt);
    }

    [Fact]
    public void Ignores_noise_and_counts_repeated_hardware_errors()
    {
        var whea = Xml("Microsoft-Windows-WHEA-Logger", 17, Now, "<Data Name='PrimaryDeviceName'>PCI\\X</Data>");
        var events = Translate(whea, whea, whea,
            Xml("Microsoft-Windows-WindowsUpdateClient", 19, Now, "<Data Name='updateTitle'>Defender – 2267602 Ko</Data>"),
            Xml("Microsoft-Windows-WindowsUpdateClient", 19, Now, "<Data Name='updateTitle'>9NBLGGH4NNS1-Microsoft.App</Data>"),
            Xml("Microsoft-Windows-WindowsUpdateClient", 20, Now, "<Data Name='errorCode'>-2147009278</Data><Data Name='updateTitle'>Cumul KB5000001</Data>"),
            Xml("MsiInstaller", 1033, Now, "<Data>Raté</Data><Data>1</Data><Data>1033</Data><Data>1633</Data>"));
        Assert.Equal(2, events.Count);
        Assert.Equal(3, events.Single(e => e.Kind == EventKind.Hardware).Value);
        Assert.Equal("0x80073D02", events.Single(e => e.Kind == EventKind.UpdateFailed).Detail);
    }

    [Fact]
    public void Confidence_rises_only_with_direct_evidence()
    {
        CrashStory Explain(PcEvent crash, params PcEvent[] events) => CrashStory.Explain(crash, events, name => name == "ntoskrnl.exe");
        var change = Fact(EventKind.Driver, Now.AddDays(-1), "x.sys");

        Assert.Equal((CrashFamily.Power, Confidence.Low), (Explain(Crash(0), change).Family, Explain(Crash(0), change).Confidence)); // proximité seule : rien ne monte
        Assert.Single(Explain(Crash(0), change).Nearby);
        Assert.Equal(Confidence.Medium, Explain(Crash(0), Fact(EventKind.Heat, Now.AddMinutes(-5))).Confidence);
        Assert.Equal(Confidence.Medium, Explain(Crash(0xD1)).Confidence);
        Assert.Equal(("x.sys", Confidence.High), (Explain(Crash(0xD1, "x.sys")).Driver, Explain(Crash(0xD1, "x.sys")).Confidence));
        Assert.Null(Explain(Crash(0xD1, "ntoskrnl.exe")).Driver);
        Assert.Equal(Confidence.High, Explain(Crash(0x124), Fact(EventKind.Hardware, Now.AddMinutes(3))).Confidence);
        Assert.Equal(CrashFamily.PowerButton, Explain(Crash(0, button: true)).Family);
        Assert.Empty(Explain(Crash(0), Fact(EventKind.Update, Now.AddDays(-8)), Fact(EventKind.Update, Now.AddHours(1), "après"), Fact(EventKind.Update, Now.AddMinutes(3), "démarrage")).Nearby);
    }

    [Fact]
    public void Every_code_and_kind_has_its_texts()
    {
        foreach (var code in StopCode.All.Values) Assert.NotNull(Strings.ResourceManager.GetString($"Stop_{code.Code:X}"));
        foreach (var family in Enum.GetNames<CrashFamily>())
        {
            Assert.NotNull(Strings.ResourceManager.GetString("Cause" + family));
            Assert.NotNull(Strings.ResourceManager.GetString("Advice" + family));
        }
        foreach (var kind in Enum.GetValues<EventKind>().Where(k => k <= EventKind.UpdateFailed)) Assert.NotNull(Strings.ResourceManager.GetString("Fact" + kind));
        foreach (var state in Enum.GetNames<CheckState>()) Assert.NotNull(Strings.ResourceManager.GetString("Report" + state));
    }

    /// <summary>Vidage fabriqué selon le format : en-tête, zone de tri, un pilote et son nom.</summary>
    private static byte[] Dump(uint code, ulong address)
    {
        var data = new byte[0x3000];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(data, 0);
        void U32(int at, uint v) => BitConverter.GetBytes(v).CopyTo(data, at);
        void U64(int at, ulong v) => BitConverter.GetBytes(v).CopyTo(data, at);
        U32(0x38, code);
        U64(0x58, address);
        U32(0xF98, 4);
        U64(0xFA8, (ulong)Now.ToFileTime());
        U32(0x2030, 0x2400);
        U32(0x2034, 2);
        U32(0x2400, 0x2700);
        U64(0x2400 + 0x38, 0xFFFF700000000000);
        U32(0x2400 + 0x48, 0x1000);
        const int second = 0x2400 + 0x90; // taille relevée sur de vrais rapports
        U32(second, 0x2600);
        U64(second + 0x38, 0xFFFF800000000000);
        U32(second + 0x48, 0x1000);
        U32(0x2600, 11);
        Encoding.Unicode.GetBytes("MyFault.sys").CopyTo(data, 0x2604);
        return data;
    }

    [Fact]
    public void Names_the_driver_holding_the_faulting_address_and_survives_damage()
    {
        var found = CrashDumps.Parse(Dump(0xD1, 0xFFFF800000000FFF))!.Value;
        Assert.Equal(("myfault.sys", Now), (found.Info.Driver, found.Time.ToUniversalTime()));
        Assert.Null(CrashDumps.Parse(Dump(0xD1, 0xFFFF800000001000))!.Value.Info.Driver); // juste après la fin du pilote
        Assert.Null(CrashDumps.Parse(Dump(0x124, 0xFFFF800000000FFF))!.Value.Info.Driver); // ce code ne donne pas d'adresse
        Assert.Null(CrashDumps.Parse([1, 2, 3]));
        var random = new Random(1);
        for (var i = 0; i < 2000; i++)
        {
            var broken = Dump(0xD1, 0xFFFF800000000010);
            for (var k = 0; k < 20; k++) broken[random.Next(0x2000, broken.Length)] = (byte)random.Next(256);
            _ = CrashDumps.Parse(broken); // ne doit jamais lever d'erreur
        }
    }

    [Fact]
    public void Ties_a_report_to_its_crash()
    {
        var dump = new PcEvent(Now.AddSeconds(20), EventKind.Dump, "d", "x.dmp", "", "x.dmp", Crash: new(0xD1, [1, 2, 3, 4], Now, Driver: "x.sys"));
        var joined = Assert.Single(CrashStory.Tidy([Crash(0), dump]));
        Assert.Equal(("x.sys", 0xD1u, Now.AddSeconds(20), Now.AddMinutes(2)), (joined.Crash!.Driver, joined.Crash.Code, joined.Time, joined.Crash.BootedAt));
        Assert.Equal(EventKind.Crash, Assert.Single(CrashStory.Tidy([dump])).Kind);
        Assert.Equal(2, CrashStory.Tidy([Crash(0x1A), dump]).Count); // codes différents : deux pannes
    }

    [Fact]
    public void Black_box_keeps_the_last_minutes_only_after_a_brutal_stop()
    {
        var copy = Path.Combine(_root, "copie");
        Directory.CreateDirectory(copy);
        static Reading Cpu(float v) => new("/cpu/t", "CPU", HardwareKind.Cpu, "CPU Package", SensorUnit.Temperature, v);
        using (var history = SensorHistory.TryOpen(_root)!)
        {
            history.BlackBox = true;
            for (var i = 0; i < 600; i++) history.Add(Now.AddSeconds(i * 2), [Cpu(i)]);
            // La coupure : les fichiers tels qu'ils sont sur le disque, sans fermeture.
            foreach (var file in Directory.GetFiles(_root, "pulse.db*"))
            {
                using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var target = File.Create(Path.Combine(copy, Path.GetFileName(file)));
                source.CopyTo(target);
            }
        }
        // Un jour plus tard, les relevés bruts sont effacés. Ceux de la boîte noire restent.
        using (var reopened = SensorHistory.TryOpen(copy)!) reopened.Add(Now.AddDays(2), [Cpu(1)]);
        var last = SensorArchive.LastTime(copy, Now.AddDays(1))!.Value;
        Assert.InRange(last, Now.AddSeconds(1198 - 6), Now.AddSeconds(1198)); // au plus ~5 s perdues
        var series = Assert.Single(SensorArchive.LastMinutes(copy, last, (_, _) => true));
        Assert.InRange(series.Points[^1].Time - series.Points[0].Time, TimeSpan.FromMinutes(9.9), TimeSpan.FromMinutes(10));

        // Fermeture normale : rien à garder.
        using (var clean = SensorHistory.TryOpen(_root)!) clean.Add(Now.AddDays(2), [Cpu(1)]);
        Assert.Null(SensorArchive.LastTime(_root, Now.AddDays(1)));
    }

    [Fact]
    public void Compares_only_what_was_measured_on_both_sides()
    {
        PcEvent Boot(int day, double ms) => new(Now.AddDays(day), EventKind.Boot, $"{day}", "", "", "", Value: ms);
        var boots = BeforeAfter.Compare([Boot(-2, 30000), Boot(-1, 20000), Boot(1, 15000), Boot(40, 1)], Now, TimeSpan.FromDays(7));
        Assert.Equal(new(25000, 15000, 2, 1), boots);
        Assert.Null(BeforeAfter.Compare([Boot(1, 1)], Now, TimeSpan.FromDays(7)).Before);

        static SeriesPoint P(int minute, float v) => new(Now.AddMinutes(minute), v, v, v);
        var minutes = Enumerable.Range(-60, 120).ToList();
        var result = BeforeAfter.Temperatures(minutes.Select(m => P(m, m < 0 ? 50 : 45)), minutes.Select(m => P(m, m is >= 0 and < 5 ? 90 : 5)), Now, TimeSpan.FromDays(1));
        Assert.Equal([(0, 10), (60, 101)], result.Select(r => r.Load));
        Assert.Equal(new(50, 45, 60, 55), result[0].Result);
        Assert.Null(result[1].Result.After); // cinq minutes ne suffisent pas
    }

    [Fact]
    public void Report_hides_the_person_and_escapes_everything()
    {
        var mask = HealthReport.Masker("PAUL-PC", @"C:\Users\paul.d", "max", "paul.d");
        var html = HealthReport.Build([new("T", "", [("<script>x</script>", @"C:\Users\paul.d\a.exe sur PAUL-PC, max maximum, a.b@exemple.fr, S-1-5-21-1-2-3-1001, 192.168.1.20, 10.0.26100.1, C:\Users\autre\b.exe")])], Now, mask);
        foreach (var secret in new[] { "paul", "PAUL", "a.b@", "S-1-5", "192.168", "autre", "<script>" }) Assert.DoesNotContain(secret, html, StringComparison.Ordinal);
        Assert.Contains("[utilisateur] maximum", html, StringComparison.Ordinal);
        Assert.Contains("10.0.26100.1", html, StringComparison.Ordinal);
        Assert.DoesNotContain("http:", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Groups_overheating_into_episodes()
    {
        static SeriesPoint P(int minute, float v) => new(Now.AddMinutes(minute), v, v, v + 1);
        var series = new ArchiveSeries("id", "CPU", "CPU Package", SensorUnit.Temperature, [P(0, 96), P(1, 98), P(2, 80), P(3, 97), P(30, 99)]);
        var episodes = Facts.Episodes(series, AlertRule.Default(series.Unit, series.Name)!).ToList();
        Assert.Equal([("4", 99d), ("1", 100d)], episodes.Select(e => (e.Detail, e.Value!.Value)));
    }
}
