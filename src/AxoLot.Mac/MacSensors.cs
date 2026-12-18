using System.Net.NetworkInformation;
using System.Xml.Linq;
using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>
/// Capteurs que macOS donne sans droits particuliers, avec les noms de la version Windows.
/// ponytail: ni températures du processeur ni ventilateurs. Apple ne documente pas leur lecture, et elle change avec chaque modèle :
/// à ajouter quand un vrai Mac permettra de vérifier les valeurs.
/// </summary>
/// <param name="registry">Registre IOKit, ou une copie factice pour les tests.</param>
internal sealed class MacSensors(Func<string, string[], List<Dictionary<string, XElement>>>? registry = null, Func<double>? clock = null) : SensorCollector(clock)
{
    private readonly Func<string, string[], List<Dictionary<string, XElement>>> _registry = registry ?? Native.Registry;
    private static readonly string CpuName = Native.SysctlText("machdep.cpu.brand_string") ?? "CPU";
    private static readonly long Total = Native.SysctlNumber("hw.memsize") ?? 0, Cores = Native.SysctlNumber("hw.physicalcpu") ?? 0;

    public SensorFrame Read() => Read(Cpu, Memory, Gpus, Disks, Battery, Networks);

    internal SensorFrame Read(params Action[] parts)
    {
        _readings.Clear();
        // Un composant en défaut ne doit pas masquer les autres.
        foreach (var part in parts)
        {
            try { part(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NetworkInformationException or System.Xml.XmlException) { }
        }
        return new(DateTimeOffset.Now, [.. _readings], GpuPaused: false);
    }

    public static SystemFacts Facts() => new(Native.SysctlText("hw.model") is { } model ? "Apple " + model : null, CpuName, Environment.ProcessorCount, Total,
        $"macOS {Native.SysctlText("kern.osproductversion")}".Trim(), null);

    internal void Cpu()
    {
        void Add(string sensor, double? value) => this.Add("/cpu/0", CpuName, HardwareKind.Cpu, sensor, SensorUnit.Load, value);
        var ticks = Native.ProcessorTicks();
        if (ticks.Length == 0) return;
        var changes = ticks.Select((t, i) => Delta("cpu/" + i, [t[0] + (double)t[1] + t[3], t[2]])?.Change).ToList(); // activité, repos
        static double? Load(double busy, double idle) => busy + idle > 0 && busy >= 0 && idle >= 0 ? 100 * busy / (busy + idle) : null; // compteur reparti de zéro
        Add("CPU Total", changes.TrueForAll(c => c is not null) ? Load(changes.Sum(c => c![0]), changes.Sum(c => c![1])) : null);
        for (var i = 0; i < ticks.Length; i++)
            Add(ticks.Length == Cores * 2 ? $"CPU Core #{i / 2 + 1} Thread #{i % 2 + 1}" : $"CPU Core #{i + 1}", changes[i] is { } c ? Load(c[0], c[1]) : null);
    }

    internal void Memory()
    {
        if (Native.MemoryUsed() is not { } used || Total <= 0 || used > Total) return;
        void Add(string sensor, SensorUnit unit, double value) => this.Add("/ram/0", "Total Memory", HardwareKind.Memory, sensor, unit, value);
        Add("Memory", SensorUnit.Load, 100d * used / Total);
        Add("Memory Used", SensorUnit.Data, used / 1073741824d);
        Add("Memory Available", SensorUnit.Data, (Total - used) / 1073741824d);
    }

    /// <summary>Statistiques que chaque pilote graphique publie. Les lire ne réveille pas la carte.</summary>
    internal void Gpus()
    {
        var n = 0;
        foreach (var gpu in _registry("IOAccelerator", ["model", "PerformanceStatistics"]))
        {
            if (!gpu.TryGetValue("PerformanceStatistics", out var stats)) continue;
            var (id, name) = ($"/gpu/{n++}", gpu.GetValueOrDefault("model").Text() ?? "GPU");
            Add(id, name, HardwareKind.Gpu, "GPU Core", SensorUnit.Load, stats.Item("Device Utilization %").Number());
            if (stats.Item("In use system memory").Number() is { } bytes) Add(id, name, HardwareKind.Gpu, "GPU Memory Used", SensorUnit.SmallData, bytes / 1048576);
        }
    }

    internal void Disks()
    {
        var seen = new Dictionary<string, int>();
        // Une image disque ouverte (.dmg) se présente aussi comme un disque.
        var disks = _registry("IOBlockStorageDriver", ["Statistics", "Device Characteristics", "Protocol Characteristics"])
            .Where(d => d.ContainsKey("Statistics") && d.GetValueOrDefault("Protocol Characteristics").Item("Physical Interconnect").Text() != "Virtual Interface").ToList();
        var @internal = disks.Where(d => d.GetValueOrDefault("Protocol Characteristics").Item("Physical Interconnect Location").Text() == "Internal").ToList();
        foreach (var disk in disks)
        {
            var model = disk.GetValueOrDefault("Device Characteristics").Item("Product Name").Text() ?? "Disk";
            var rank = seen[model] = seen.GetValueOrDefault(model) + 1;
            var device = $"/disk/{model.Replace('/', '-')}{(rank > 1 ? "-" + rank : "")}";
            void Add(string sensor, SensorUnit unit, double? value) => this.Add(device, model, HardwareKind.Storage, sensor, unit, value);
            double Counter(string key) => disk["Statistics"].Item(key).Number() ?? 0;
            var d = Delta(device, [Counter("Bytes (Read)"), Counter("Bytes (Write)"), Counter("Operations (Read)"), Counter("Operations (Write)"), Counter("Total Time (Read)") + Counter("Total Time (Write)")]);
            if (d is { } x && x.Change.Any(c => c < 0)) d = null; // compteurs repartis de zéro
            double? Rate(int field) => d?.Change[field] / d?.Seconds;
            Add("Read Rate", SensorUnit.Throughput, Rate(0));
            Add("Write Rate", SensorUnit.Throughput, Rate(1));
            Add("Read Operations", SensorUnit.Operations, Rate(2));
            Add("Write Operations", SensorUnit.Operations, Rate(3));
            Add("Average Latency", SensorUnit.Milliseconds, d is not { Change: var c } ? null : c[2] + c[3] == 0 ? 0 : c[4] / 1e6 / (c[2] + c[3])); // nanosecondes
            // Le volume de démarrage n'est rattaché à son disque que sans doute possible.
            if (@internal.Count == 1 && ReferenceEquals(disk, @internal[0]) && new DriveInfo("/") is { TotalSize: > 0 } root)
                Add("Used Space", SensorUnit.Load, 100 * (1 - (double)root.TotalFreeSpace / root.TotalSize));
        }
    }

    internal void Battery()
    {
        foreach (var b in _registry("AppleSmartBattery", ["BatteryInstalled", "DeviceName", "CurrentCapacity", "MaxCapacity", "AppleRawMaxCapacity", "DesignCapacity", "Voltage", "Amperage", "CycleCount", "Temperature"]))
        {
            if (b.GetValueOrDefault("BatteryInstalled")?.Name.LocalName == "false") continue;
            void Add(string sensor, SensorUnit unit, double? value) => this.Add("/battery/0", "Battery", HardwareKind.Battery, sensor, unit, value);
            double? Value(string key) => b.GetValueOrDefault(key).Number();
            var (volts, design) = (Value("Voltage") / 1000, Value("DesignCapacity"));
            // Puce Apple : MaxCapacity vaut 100 et la vraie capacité est ailleurs. Intel : MaxCapacity est déjà en mAh.
            var full = Value("AppleRawMaxCapacity") ?? (Value("MaxCapacity") is > 100 and var m ? m : null);
            Add("Charge Level", SensorUnit.Level, 100 * Value("CurrentCapacity") / Value("MaxCapacity"));
            Add("Degradation Level", SensorUnit.Level, full > 0 && design > 0 ? Math.Max(0, 100 * (1 - full.Value / design.Value)) : null);
            Add("Voltage", SensorUnit.Voltage, volts);
            Add("Charge/Discharge Rate", SensorUnit.Power, Math.Abs(Value("Amperage") ?? double.NaN) / 1000 * volts);
            Add("Temperature", SensorUnit.Temperature, Value("Temperature") / 100); // centièmes de degré
            if (Value("CycleCount") is > 0 and var cycles) Add("Cycle Count", SensorUnit.Count, cycles);
        }
    }

    internal void Networks()
    {
        foreach (var card in NetworkInterface.GetAllNetworkInterfaces().Where(i => i.Name.StartsWith("en", StringComparison.Ordinal) && i.OperationalStatus == OperationalStatus.Up).OrderBy(i => i.Name, StringComparer.Ordinal))
        {
            var count = card.GetIPStatistics();
            if (count.BytesReceived == 0 && count.BytesSent == 0) continue; // ports Thunderbolt toujours « actifs »
            void Add(string sensor, SensorUnit unit, double? value) => this.Add("/net/" + card.Name, card.Name, HardwareKind.Network, sensor, unit, value);
            var d = Delta("net/" + card.Name, [count.BytesReceived, count.BytesSent]);
            Add("Download Speed", SensorUnit.Throughput, d?.Change[0] / d?.Seconds);
            Add("Upload Speed", SensorUnit.Throughput, d?.Change[1] / d?.Seconds);
            Add("Data Downloaded", SensorUnit.Data, count.BytesReceived / 1073741824d);
            Add("Data Uploaded", SensorUnit.Data, count.BytesSent / 1073741824d);
        }
    }
}
