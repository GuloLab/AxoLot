using System.Security.Principal;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

public sealed class SensorTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"));

    public SensorTests() => WindowsSafety.UseWindowsSqlite();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static Reading Temp(float? value, string name = "CPU Package") =>
        new("/cpu/" + name, "CPU", HardwareKind.Cpu, name, SensorUnit.Temperature, value);

    [Theory]
    [InlineData(HardwareKind.Cpu, SensorUnit.Power, 0f, false)]
    [InlineData(HardwareKind.Battery, SensorUnit.Power, 0f, true)]
    [InlineData(HardwareKind.Cpu, SensorUnit.Temperature, 0f, false)]
    [InlineData(HardwareKind.Cpu, SensorUnit.Temperature, 104f, true)]
    [InlineData(HardwareKind.Motherboard, SensorUnit.Temperature, 127f, false)]
    [InlineData(HardwareKind.Motherboard, SensorUnit.Fan, 0f, true)]
    [InlineData(HardwareKind.Network, SensorUnit.Load, float.NaN, false)]
    [InlineData(HardwareKind.Battery, SensorUnit.Level, -7.3f, false)]
    public void Valeurs_incoherentes_ecartees(HardwareKind kind, SensorUnit unit, float value, bool kept) =>
        Assert.Equal(kept ? value : null, Reading.Clean(kind, unit, value));

    [Fact]
    public void Reglages_relus_tels_qu_enregistres()
    {
        var path = Path.Combine(Path.GetTempPath(), "AxoLot.Tests", Guid.NewGuid().ToString("N"), "pulse.json");
        try
        {
            AxoLot.Pulse.PulseSettings.Update(path, s => (s.BlackBox, s.MinimizeToTray) = (true, false));
            // Vingt fenêtres changent chacune un capteur en même temps : aucun réglage ne doit se perdre.
            Parallel.For(0, 20, i => AxoLot.Pulse.PulseSettings.Update(path, s => s.Sensors["/cpu/" + i] = new(i - 2.5f, new(90, null, 30))));
            var read = AxoLot.Pulse.PulseSettings.Load(path);
            Assert.True(read is { BlackBox: true, MinimizeToTray: false });
            Assert.Equal(20, read.Sensors.Count);
            Assert.Equal(new(-2.5f, new(90, null, 30)), read.Sensors["/cpu/0"]);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); }
    }

    [Fact]
    public void Compteurs_de_disque_convertis_en_debits()
    {
        DiskCounters At(long read, long readTime, long idle, uint reads, long time) => new("Disque", "", read, 0, readTime, 0, idle, reads, 0, time);
        const long second = 10_000_000;
        var before = At(0, 0, 0, uint.MaxValue - 49, 0);
        // 100 lectures en 2 s malgré le retour à zéro du compteur de 32 bits, 5 ms chacune, disque occupé la moitié du temps.
        var rates = ExtraSensors.Rates(before, At(4_000_000, second / 2, second, 50, 2 * second));
        Assert.Equal((50, 2_000_000, 0, 50, 0, 5), rates!.Value);
        Assert.Null(ExtraSensors.Rates(before, before)); // aucun temps écoulé
        Assert.Null(ExtraSensors.Rates(At(10, 0, 0, 0, 0), At(0, 0, 0, 0, second))); // compteurs repartis de zéro
        Assert.Equal(0, ExtraSensors.Rates(At(0, 0, 0, 5, 0), At(0, 0, second, 5, second))!.Value.Latency);
    }

    [Fact]
    public void Chaque_grandeur_a_un_titre_et_chaque_nouveau_capteur_un_nom_francais()
    {
        Assert.All(Enum.GetValues<SensorUnit>(), unit => Assert.False(string.IsNullOrEmpty(AxoLot.Pulse.SensorText.Group(new Reading("", "", HardwareKind.Cpu, "x", unit, 1)))));
        Assert.All(["Read Operations", "Write Operations", "Average Latency", "PCIe Link Speed", "PCIe Link Width", "GPU Power Limit",
            "Limited By Power", "Limited By Temperature", "Limited By Hardware", "GPU Idle", "Thermal Zone #0"],
            name => Assert.NotEqual(name, AxoLot.Pulse.SensorText.Name(name)));
        Assert.Equal("Oui", AxoLot.Pulse.SensorText.Value(SensorUnit.Flag, 1));
    }

    [Fact]
    public void Puissance_impossible_pour_la_carte_ecartee()
    {
        // Relevé réel : le pilote NVIDIA annonce 593 W au réveil d'une puce limitée à 130 W.
        Assert.Null(Reading.Clean(HardwareKind.Gpu, SensorUnit.Power, 593.21f, 260));
        Assert.Equal(128f, Reading.Clean(HardwareKind.Gpu, SensorUnit.Power, 128f, 260));
    }

    [Fact]
    public void Statistiques_ignorent_les_trous_et_se_remettent_a_zero()
    {
        var s = new SensorStats();
        foreach (var v in new float?[] { 10, null, 30, 20 }) s.Add(v);
        Assert.Equal((20f, 10f, 30f, 20f), (s.Current, s.Min, s.Max, s.Average));
        s.Reset();
        Assert.Equal((20f, 20f, 20f), (s.Min, s.Max, s.Average));
        s.Add(null);
        Assert.Null(s.Current);
    }

    [Fact]
    public void Alerte_unique_apres_la_duree_puis_rearmee()
    {
        var rule = new AlertRule(90, null, 10);
        var t = new AlertTracker();
        int Count(int from, int to, float? value) =>
            Enumerable.Range(0, (to - from) / 2).Count(i => t.Update(Start.AddSeconds(from + i * 2), value, rule));

        Assert.Equal(0, Count(0, 8, 95)); // pic trop court
        Assert.Equal(0, Count(8, 12, 80));
        Assert.Equal(1, Count(12, 60, 95)); // une seule fois
        Assert.Equal(0, Count(60, 64, 80)); // retour trop bref pour réarmer
        Assert.Equal(0, Count(64, 90, 95));
        Assert.Equal(0, Count(90, 110, 80));
        Assert.Equal(1, Count(110, 130, 95));
    }

    [Fact]
    public void Alerte_ne_compte_pas_la_veille_ni_un_capteur_muet()
    {
        var rule = new AlertRule(null, 10, 60);
        var t = new AlertTracker();
        Assert.False(t.Update(Start, 5, rule));
        Assert.False(t.Update(Start.AddHours(8), 5, rule));
        Assert.False(t.Update(Start.AddHours(8).AddSeconds(2), null, rule));
        Assert.False(t.Update(Start.AddHours(8).AddSeconds(4), 5, rule));
    }

    [Fact]
    public void Historique_relu_agrege_et_exclusif()
    {
        using (var h = SensorHistory.TryOpen(_root)!)
        {
            Assert.Null(SensorHistory.TryOpen(_root));
            for (var i = 0; i < 90; i++)
                h.Add(Start.AddSeconds(i * 2), [Temp(i), Temp(50, "P-Core #1"), Temp(i % 2 == 0 ? null : 7, "Core Max")]);
            Assert.Equal(90, h.Read("/cpu/CPU Package", Start, Start.AddHours(1)).Count);
            Assert.Equal(45, h.Read("/cpu/Core Max", Start, Start.AddHours(1)).Count);
            Assert.Empty(h.Read("/cpu/P-Core #1", Start, Start.AddHours(1)));
        }
        using var again = SensorHistory.TryOpen(_root)!;
        var minutes = again.Read("/cpu/CPU Package", Start.AddDays(-30), Start.AddHours(1));
        Assert.Equal(3, minutes.Count);
        Assert.Equal(new(Start, 0, 14.5f, 29), minutes[0]);

        again.Add(Start.AddDays(2), [Temp(1)]); // au-delà de 24 h, seules les minutes restent
        Assert.Empty(again.Read("/cpu/CPU Package", Start, Start.AddHours(1)));
        Assert.Equal(3, again.Read("/cpu/CPU Package", Start.AddDays(-30), Start.AddHours(1)).Count);
    }

    [Fact]
    public void Export_csv_lisible_et_sans_formule()
    {
        using var h = SensorHistory.TryOpen(_root)!;
        h.Add(Start, [Temp(36.5f, "=1+1"), Temp(null)]);
        var text = new StringWriter();
        Assert.Equal(1, h.ExportCsv(text, Start, (_, name, _) => name));
        var lines = text.ToString().Split(Environment.NewLine);
        Assert.Equal("\"Date\";\"'=1+1\"", lines[0]);
        Assert.EndsWith(";36,5", lines[1]);
    }

    [Fact]
    public void Regroupement_conserve_les_extremes()
    {
        var points = Enumerable.Range(0, 1000).Select(i => i == 500 ? 99f : 1f)
            .Select((v, i) => new SeriesPoint(Start.AddSeconds(i), v, v, v)).ToList();
        var buckets = SeriesPoint.Bucket(points, Start, Start.AddSeconds(1000), 50);
        Assert.Equal(50, buckets.Count);
        Assert.Equal(99, buckets.Max(b => b.Max));
        Assert.True(buckets.SequenceEqual(buckets.OrderBy(b => b.Time)));
    }

    [Fact]
    public async Task Capteurs_reels_transmis_par_le_canal()
    {
        var pipe = Guid.NewGuid().ToString("N");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var server = ElevatedServer.ServeSensorsAsync(pipe, Environment.ProcessId, WindowsIdentity.GetCurrent().User!, stop.Token);
        await foreach (var frame in ElevatedClient.ReceiveSensorsAsync(pipe, Environment.ProcessId, stop.Token))
        {
            Assert.Contains(frame.Readings, r => r is { Kind: HardwareKind.Cpu, Unit: SensorUnit.Load, Value: not null });
            Assert.Contains(frame.Readings, r => r is { Kind: HardwareKind.Memory, Value: > 0 });
            Assert.Equal(frame.Readings.Length, frame.Readings.Select(r => r.Id).Distinct().Count());
            break;
        }
        // Client parti : le processus admin doit s'arrêter seul.
        await Assert.ThrowsAnyAsync<IOException>(() => server.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AxoPulse_refuse_le_processus_de_modification()
    {
        Assert.True(ElevatedServer.TryRun(["--elevated"], actions: false, sensors: true, out var code));
        Assert.Equal(1, code);
        Assert.False(ElevatedServer.TryRun([], actions: true, sensors: true, out _));
    }

    [Fact]
    public void Seul_PawnIO_est_installable() =>
        Assert.Throws<SafetyException>(() => new PackageHandler().Capture(new(ActionKind.InstallPackage, "Autre.Paquet", null, "", Risk.Low, "")));

    /// <summary>Un relevé limité en cours pendant le passage aux relevés complets ajoutait chaque disque une seconde fois.</summary>
    [Fact]
    public async Task Releve_limite_tardif_ne_duplique_pas_les_disques()
    {
        var late = new TaskCompletionSource();
        var applied = new TaskCompletionSource();
        static SensorFrame Frame(string device) => new(default, [new($"{device}/load/0", "Disque", HardwareKind.Storage, "Total Activity", SensorUnit.Load, 1)], false);
        async IAsyncEnumerable<SensorFrame> Limited([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancel)
        {
            yield return Frame("/disk/a");
            await late.Task;
            yield return Frame("/disk/a");
        }
        async IAsyncEnumerable<SensorFrame> Full([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancel)
        {
            yield return Frame("/nvme/0");
            late.SetResult();
            await applied.Task;
            yield return Frame("/nvme/0");
            throw new OperationCanceledException();
        }
        using var monitor = new AxoLot.Pulse.PulseMonitor(new(Path.Combine(Path.GetTempPath(), "axolot-aucun-reglage"), () => { }, () => throw new NotSupportedException(), Limited, new(Full, () => true, () => throw new NotSupportedException())));
        monitor.RunLimited();
        Assert.Equal("/disk/a/load/0", Assert.Single(monitor.Sensors).Reading.Id);
        var full = monitor.StartFullAsync();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        applied.SetResult();
        await full;
        Assert.Equal("/nvme/0/load/0", Assert.Single(monitor.Sensors).Reading.Id);
    }
}
