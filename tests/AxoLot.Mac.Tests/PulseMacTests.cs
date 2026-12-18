using System.Xml.Linq;
using AxoLot.Core;
using Xunit;

namespace AxoLot.Mac.Tests;

public sealed class PulseMacTests
{
    private static XElement Plist(string xml) => Native.Plist($"<plist version=\"1.0\">{xml}</plist>")!;

    private static MacSensors Fake(Dictionary<string, XElement> entry, Func<double>? clock = null) => new((_, _) => [entry], clock);

    private static Dictionary<string, float?> Values(SensorFrame frame) => frame.Readings.ToDictionary(r => $"{r.Name}/{r.Unit}", r => r.Value);

    [Fact]
    public void Batterie_d_une_puce_Apple()
    {
        var sensors = Fake(new()
        {
            ["BatteryInstalled"] = Plist("<true/>"), ["CurrentCapacity"] = Plist("<integer>80</integer>"), ["MaxCapacity"] = Plist("<integer>100</integer>"),
            ["AppleRawMaxCapacity"] = Plist("<integer>4500</integer>"), ["DesignCapacity"] = Plist("<integer>5000</integer>"), ["Voltage"] = Plist("<integer>12000</integer>"),
            ["Amperage"] = Plist("<integer>18446744073709550616</integer>"), ["CycleCount"] = Plist("<integer>120</integer>"), ["Temperature"] = Plist("<integer>3012</integer>"),
        });
        var v = Values(sensors.Read(sensors.Battery));
        Assert.Equal((80f, 12f, 12f, 120f), (v["Charge Level/Level"], v["Voltage/Voltage"], v["Charge/Discharge Rate/Power"], v["Cycle Count/Count"])); // -1000 mA écrit sans signe
        Assert.Equal(10, v["Degradation Level/Level"]!.Value, 0.01f);
        Assert.Equal(30.12f, v["Temperature/Temperature"]!.Value, 0.01f);
    }

    [Fact]
    public void Batterie_absente_ou_incomplete_sans_valeur_inventee()
    {
        var none = Fake(new() { ["BatteryInstalled"] = Plist("<false/>") });
        Assert.Empty(none.Read(none.Battery).Readings);
        var partial = Fake([]);
        Assert.All(partial.Read(partial.Battery).Readings, r => Assert.Null(r.Value));
    }

    [Fact]
    public void Disque_et_carte_graphique()
    {
        static XElement Stats(long read, long operations, long time) => Plist($"<dict><key>Bytes (Read)</key><integer>{read}</integer><key>Operations (Read)</key><integer>{operations}</integer><key>Total Time (Read)</key><integer>{time}</integer></dict>");
        var time = 0d;
        var entry = new Dictionary<string, XElement>
        {
            ["Statistics"] = Stats(1000, 10, 0), ["Device Characteristics"] = Plist("<dict><key>Product Name</key><string>APPLE SSD</string></dict>"),
            ["model"] = Plist("<data>UmFkZW9uIFBybwA=</data>"), ["PerformanceStatistics"] = Plist("<dict><key>Device Utilization %</key><integer>42</integer></dict>"),
        };
        var sensors = Fake(entry, () => time);
        Assert.All(sensors.Read(sensors.Disks).Readings, r => Assert.Null(r.Value)); // premier relevé : aucun débit connu
        (time, entry["Statistics"]) = (2, Stats(5000, 14, 8_000_000));
        var v = Values(sensors.Read(sensors.Disks));
        Assert.Equal((2000f, 2f, 2f), (v["Read Rate/Throughput"], v["Read Operations/Operations"], v["Average Latency/Milliseconds"]));

        var gpu = Assert.Single(sensors.Read(sensors.Gpus).Readings);
        Assert.Equal(("Radeon Pro", 42f), (gpu.Hardware, gpu.Value));

        entry["Protocol Characteristics"] = Plist("<dict><key>Physical Interconnect</key><string>Virtual Interface</string></dict>");
        Assert.Empty(sensors.Read(sensors.Disks).Readings); // image .dmg
    }

    [Fact]
    public async Task Releves_reels()
    {
        var sensors = new MacSensors();
        sensors.Read();
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        var frame = sensors.Read();
        foreach (var r in frame.Readings) Console.WriteLine($"{r.Hardware} | {r.Name} | {r.Unit} | {r.Value}");
        var v = frame.Readings.ToLookup(r => r.Name, r => r.Value);
        Assert.InRange(v["CPU Total"].Single()!.Value, 0, 100);
        Assert.Equal(Environment.ProcessorCount, frame.Readings.Count(r => r.Name.StartsWith("CPU Core", StringComparison.Ordinal)));
        Assert.InRange(v["Memory"].Single()!.Value, 5, 100);
        Assert.NotNull(v["Read Rate"].First());
        Assert.NotNull(v["Download Speed"].First());
        var facts = MacSensors.Facts();
        Console.WriteLine(facts);
        Assert.StartsWith("macOS 1", facts.System.Replace("macOS 2", "macOS 1"), StringComparison.Ordinal);
        Assert.True(facts.Memory > 1 << 30);
    }

    [Fact]
    public void Historique_ecrit_avec_le_SQLite_de_macOS()
    {
        MacPulse.UseSqlite();
        Assert.EndsWith("/Library/Application Support/AxoLot", MacPulse.UserData, StringComparison.Ordinal);
        var folder = Directory.CreateTempSubdirectory("axolot-").FullName;
        try
        {
            using var log = new WearLog(folder);
            log.Record(DateTimeOffset.Now, "essai", 4);
            Assert.Equal(4, Assert.Single(log.Read("essai")).Value);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
