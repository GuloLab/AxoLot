using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

public class HomeTests
{
    private const long Go = 1L << 30;

    [Theory]
    [InlineData(4, CheckState.Important)]
    [InlineData(5, CheckState.Warning)]
    [InlineData(9, CheckState.Warning)]
    [InlineData(10, CheckState.Ok)]
    public void Disque_signale_selon_la_place_libre(int free, CheckState expected)
    {
        var check = Checks.Disk("C:", free * Go, 100 * Go);
        Assert.Equal(expected, check.State);
        Assert.Contains($"{free} Go", check.Proof);
    }

    [Theory]
    [InlineData(26100, "Professional", "2026-10-13", CheckState.Advice)] // dernier jour inclus
    [InlineData(26100, "Professional", "2026-10-14", CheckState.Important)]
    [InlineData(26100, "Enterprise", "2026-12-17", CheckState.Ok)]
    [InlineData(26300, "Core", "2026-12-17", CheckState.Ok)]
    [InlineData(19045, "Core", "2026-12-17", CheckState.Warning)] // mises à jour étendues possibles
    [InlineData(19045, "Core", "2027-10-13", CheckState.Important)]
    [InlineData(26100, "EnterpriseS", "2026-12-17", CheckState.Unavailable)]
    [InlineData(26100, "ServerStandard", "2026-12-17", CheckState.Unavailable)]
    [InlineData(99999, "Core", "2026-12-17", CheckState.Unavailable)]
    public void Support_de_Windows_selon_version_et_edition(int build, string edition, string today, CheckState expected) =>
        Assert.Equal(expected, WindowsHome.Support(WindowsSupport.For(build, edition), DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)).State);

    [Fact]
    public void Demarrage_ignore_les_programmes_desactives()
    {
        static StartupProgram Program(string name, SignatureState signature, bool enabled, bool exists = true) =>
            new(name, name, $@"C:\{name}.exe", exists, null, signature, enabled, false, "");
        Assert.Equal(CheckState.Ok, Assert.Single(Checks.Startup([Program("a", SignatureState.Valid, true), Program("b", SignatureState.Invalid, false)])).State);
        Assert.Equal([CheckState.Important, CheckState.Advice],
            Checks.Startup([Program("c", SignatureState.Invalid, true), Program("d", SignatureState.Unknown, true, exists: false)]).Select(c => c.State));
    }

    [Fact]
    public void Journal_signale_coupure_conflit_et_quarantaine_ancienne()
    {
        var now = DateTimeOffset.Now;
        JournalEntry Entry(ActionState state, int days) => new(Guid.NewGuid().ToString(), "s", now.AddDays(-days),
            new(ActionKind.QuarantineFile, "x", null, "", Risk.Low, ""), Reversibility.Full, "", null, Go, state, null);
        Assert.Equal(CheckState.Ok, Assert.Single(Checks.History([], now)).State);
        Assert.Equal(CheckState.Ok, Assert.Single(Checks.History([Entry(ActionState.Verified, 6)], now)).State);
        Assert.Equal([CheckState.Warning, CheckState.Warning, CheckState.Advice],
            Checks.History([Entry(ActionState.Prepared, 0), Entry(ActionState.Conflict, 0), Entry(ActionState.Verified, 8)], now).Select(c => c.State));
    }

    [Fact]
    public void Alertes_materielles_signalees_seulement_si_elles_se_repetent()
    {
        var now = DateTimeOffset.Now;
        PcEvent E(EventKind kind, string title, double value, double days, string detail = "corrected") =>
            new(now.AddDays(-days), kind, Guid.NewGuid().ToString(), title, detail, "", Value: value);
        CheckState[] States(params PcEvent[] events) => [.. Checks.Hardware(events, now).Select(c => c.State)];

        Assert.Equal([CheckState.Ok], States());
        Assert.Equal([CheckState.Ok], States(E(EventKind.Hardware, "SSD", 5, 1), E(EventKind.Hardware, "Carte", 5, 1))); // deux composants
        Assert.Equal([CheckState.Ok], States(E(EventKind.Hardware, "SSD", 5, 1), E(EventKind.Hardware, "SSD", 5, 8))); // trop ancien
        Assert.Equal([CheckState.Advice], States(E(EventKind.Hardware, "SSD", 5, 1), E(EventKind.Hardware, "SSD", 5, 2)));
        Assert.Equal([CheckState.Warning], States(E(EventKind.Hardware, "Processeur", 1, 1, "error")));
        Assert.Equal([CheckState.Ok], States(E(EventKind.Disk, "Clé USB", 1, 1, "error"))); // souvent retirée trop tôt
        // Dix erreurs de disque non corrigées : jamais annoncées comme corrigées.
        Assert.Equal(CareText.Format(Strings.CheckHardwareErrorProof, 10, FactText.When(E(EventKind.Disk, "", 1, 1))),
            Assert.Single(Checks.Hardware([E(EventKind.Disk, "SSD", 10, 1, "error")], now)).Proof);
        Assert.Equal([CheckState.Ok], States(E(EventKind.Heat, "CPU|Package", 100, 1, "2"), E(EventKind.Heat, "CPU|Package", 100, 2, "2")));
        Assert.Equal([CheckState.Advice], States([.. Enumerable.Range(1, 3).Select(i => E(EventKind.Heat, "CPU|Package", 100, i, "2"))]));
    }

    [Fact]
    public void Capteur_absent_jamais_presente_comme_bon()
    {
        Assert.Equal(CheckState.Unavailable, Assert.Single(Checks.Sensors([], AlertRule.Default, false, false)).State);

        var cpu = new SensorState(new("/cpu/0/temperature/0", "CPU", HardwareKind.Cpu, "CPU Package", SensorUnit.Temperature, 60));
        var gpu = new SensorState(new("/gpu/0/temperature/0", "GPU", HardwareKind.Gpu, "GPU Core", SensorUnit.Temperature, 90));
        var disk = new SensorState(new("/nvme/0/temperature/0", "SSD", HardwareKind.Storage, "Composite Temperature", SensorUnit.Temperature, null));
        // 60 °C : bon. 90 °C depuis un instant : à surveiller, l'alerte demande une minute. Disque muet : non vérifié.
        Assert.Equal([CheckState.Ok, CheckState.Warning, CheckState.Unavailable],
            Checks.Sensors([cpu, gpu, disk], AlertRule.Default, true, false).Select(c => c.State));
    }

    [Fact]
    public void Controles_reels_s_executent_sans_droits_admin()
    {
        foreach (var (name, run) in Checks.All)
            Assert.All(run(), c => Assert.False(string.IsNullOrWhiteSpace(c.Title) || string.IsNullOrWhiteSpace(c.Proof), name));
    }
}
