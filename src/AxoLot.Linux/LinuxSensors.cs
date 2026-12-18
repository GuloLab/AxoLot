using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>
/// Capteurs donnés par le noyau, en lecture seule. Les noms suivent ceux de la version Windows, pour partager écrans, alertes et traductions.
/// Sources : https://docs.kernel.org/hwmon/sysfs-interface.html (températures, ventilateurs, tensions),
/// https://docs.kernel.org/filesystems/proc.html (/proc/stat, /proc/meminfo), https://docs.kernel.org/block/stat.html,
/// https://docs.kernel.org/power/power_supply_class.html, https://docs.kernel.org/gpu/amdgpu/thermal.html,
/// https://docs.kernel.org/power/powercap/powercap.html.
/// </summary>
/// <param name="root">« / », ou une copie factice pour les tests.</param>
/// <param name="clock">Secondes écoulées.</param>
internal sealed partial class LinuxSensors(string root = "/", Func<double>? clock = null)
{
    private static readonly HashSet<string> CpuChips = ["coretemp", "k10temp", "zenpower", "cpu_thermal"];
    private static readonly HashSet<string> ReadElsewhere = [.. CpuChips, "nvme", "drivetemp", "amdgpu", "radeon", "nouveau"];

    private readonly Func<double> _clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    private readonly Dictionary<string, (double Time, double[] Values)> _previous = [];
    private readonly Dictionary<string, string> _gpuNames = [];
    private readonly List<Reading> _readings = [];
    private string? _cpuName;
    private bool _gpuPaused;

    public SensorFrame Read()
    {
        _readings.Clear();
        _gpuPaused = false;
        // Un composant en défaut ne doit pas masquer les autres.
        foreach (var part in new Action[] { Cpu, Memory, Gpus, Disks, Batteries, Networks, OtherChips })
        {
            try { part(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException) { }
        }
        return new(DateTimeOffset.Now, [.. _readings], _gpuPaused);
    }

    public SystemFacts Facts()
    {
        static string? Real(string? text) => text is null or "" || Placeholder().IsMatch(text) ? null : text;
        var maker = Real(Text("sys/class/dmi/id/sys_vendor"));
        // Lenovo écrit le nom commercial dans product_version, les autres marques dans product_name.
        var model = Real(Text(maker == "LENOVO" ? "sys/class/dmi/id/product_version" : "sys/class/dmi/id/product_name"));
        var system = Lines("etc/os-release").FirstOrDefault(l => l.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))?[12..].Trim('"', '\'') ?? "Linux";
        return new(maker is null && model is null ? null : $"{maker} {model}".Trim(), CpuName(), Environment.ProcessorCount,
            MemoryInfo().GetValueOrDefault("MemTotal") * 1024, system, Real(Text("sys/class/dmi/id/bios_version")));
    }

    /// <summary>Textes laissés par un fabricant qui n'a pas rempli la fiche du PC.</summary>
    [GeneratedRegex(@"O\.E\.M\.|^Default string$|^System (Product Name|manufacturer|Version)$|^None$", RegexOptions.IgnoreCase)]
    private static partial Regex Placeholder();

    private string? CpuName() => _cpuName ??= Lines("proc/cpuinfo").FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[^1].Trim();

    // --- Processeur

    private void Cpu()
    {
        var name = CpuName() ?? "CPU";
        void Add(string sensor, SensorUnit unit, double? value) => this.Add("/cpu/0", name, HardwareKind.Cpu, sensor, unit, value);

        // ponytail: un PC à plusieurs processeurs est présenté comme un seul ; à séparer par physical_package_id si un tel PC se présente.
        var threads = new SortedDictionary<int, (int Package, int Core)>();
        foreach (var folder in Folders("sys/devices/system/cpu").Where(f => CpuFolder().IsMatch(f)))
            if (Number($"sys/devices/system/cpu/{folder}/topology/core_id") is { } core)
                threads[int.Parse(folder[3..], CultureInfo.InvariantCulture)] = ((int)(Number($"sys/devices/system/cpu/{folder}/topology/physical_package_id") ?? 0), (int)core);
        var cores = threads.Values.Distinct().Order().ToList();

        var ranks = new Dictionary<(int, int), int>();
        foreach (var line in Lines("proc/stat").TakeWhile(l => l.StartsWith("cpu", StringComparison.Ordinal)))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var times = parts[1..9].Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray(); // user nice system idle iowait irq softirq steal
            double? load = Delta("stat/" + parts[0], [times.Sum(), times[3] + times[4]]) is { } d && d.Change[0] > 0 ? Math.Clamp(100 * (1 - d.Change[1] / d.Change[0]), 0, 100) : null;
            if (parts[0] == "cpu")
            {
                Add("CPU Total", SensorUnit.Load, load);
                continue;
            }
            var index = int.Parse(parts[0][3..], CultureInfo.InvariantCulture);
            if (!threads.TryGetValue(index, out var core)) continue;
            var rank = ranks[core] = ranks.GetValueOrDefault(core) + 1;
            var number = cores.IndexOf(core) + 1;
            Add(cores.Count == threads.Count ? $"CPU Core #{number}" : $"CPU Core #{number} Thread #{rank}", SensorUnit.Load, load);
            if (rank == 1 && Number($"sys/devices/system/cpu/cpu{index}/cpufreq/scaling_cur_freq") is { } khz) Add($"CPU Core #{number}", SensorUnit.Clock, khz / 1000);
        }

        foreach (var chip in Chips("sys/class/hwmon").Where(c => CpuChips.Contains(c.Name)))
            foreach (var t in Inputs(chip.Path, "temp"))
                Add(CpuTemperature(chip.Name, t.Index, t.Label, cores), SensorUnit.Temperature, t.Value / 1000);

        // Compteur d'énergie d'Intel et d'AMD. Le noyau le réserve à root : la puissance est alors « non disponible ».
        if (Directory.Exists(At("sys/class/powercap/intel-rapl:0")))
        {
            double? watts = Number("sys/class/powercap/intel-rapl:0/energy_uj") is { } microjoules && Delta("rapl", [microjoules]) is { } d && d.Change[0] >= 0
                ? d.Change[0] / d.Seconds / 1e6 : null;
            Add("CPU Package", SensorUnit.Power, watts);
        }
    }

    private static string CpuTemperature(string chip, int index, string? label, List<(int Package, int Core)> cores)
    {
        if (label is null) return chip == "cpu_thermal" ? "CPU Package" : $"Temperature #{index}";
        if (label == "Tctl") return "Core (Tctl/Tdie)";
        if (label.StartsWith("Package id", StringComparison.Ordinal)) return "CPU Package";
        // « Core 8 » est un numéro matériel, avec des trous : AxoLot numérote les cœurs à la suite.
        return label.StartsWith("Core ", StringComparison.Ordinal) && int.TryParse(label[5..], out var id) && cores.FindIndex(c => c.Core == id) is >= 0 and var i
            ? $"CPU Core #{i + 1}" : label;
    }

    [GeneratedRegex(@"^cpu\d+$")]
    private static partial Regex CpuFolder();

    // --- Mémoire

    private Dictionary<string, long> MemoryInfo() => Lines("proc/meminfo").Select(l => l.Split([':', ' '], StringSplitOptions.RemoveEmptyEntries))
        .Where(p => p.Length >= 2).DistinctBy(p => p[0]).ToDictionary(p => p[0], p => long.Parse(p[1], CultureInfo.InvariantCulture));

    private void Memory()
    {
        var info = MemoryInfo(); // en Kio
        if (!info.TryGetValue("MemTotal", out var total) || !info.TryGetValue("MemAvailable", out var free) || total <= 0) return;
        void Add(string sensor, SensorUnit unit, double value) => this.Add("/ram/0", "Total Memory", HardwareKind.Memory, sensor, unit, value);
        Add("Memory", SensorUnit.Load, 100d * (total - free) / total);
        Add("Memory Used", SensorUnit.Data, (total - free) / 1048576d);
        Add("Memory Available", SensorUnit.Data, free / 1048576d);
    }

    // --- Cartes graphiques

    private void Gpus()
    {
        var cards = Folders("sys/class/drm").Where(f => CardFolder().IsMatch(f)).Select(f => $"sys/class/drm/{f}").Where(c => Text($"{c}/device/vendor") is not null).ToList();
        var nvidiaPaused = false;
        foreach (var card in cards)
        {
            // Interroger une carte graphique dédiée la réveille : sur batterie, un portable perdrait de l'autonomie.
            var paused = Text($"{card}/device/power/runtime_status") == "suspended" || (cards.Count > 1 && Text($"{card}/device/boot_vga") == "0" && OnBattery());
            _gpuPaused |= paused;
            switch (Text($"{card}/device/vendor"))
            {
                case "0x10de":
                    nvidiaPaused |= paused;
                    break;
                case "0x1002":
                    Amd(card + "/device", paused);
                    break;
                case "0x8086" when (Number($"{card}/gt_act_freq_mhz") ?? Number($"{card}/gt_cur_freq_mhz")) is { } megahertz:
                    Add("/gpu/" + Bus(card + "/device"), GpuName(card + "/device", "Intel"), HardwareKind.Gpu, "GPU Core", SensorUnit.Clock, megahertz);
                    break;
            }
        }
        if (root == "/" && !nvidiaPaused) _readings.AddRange(Nvidia.Read());
    }

    [GeneratedRegex(@"^card\d+$")]
    private static partial Regex CardFolder();

    private string Bus(string device) => Lines($"{device}/uevent").FirstOrDefault(l => l.StartsWith("PCI_SLOT_NAME=", StringComparison.Ordinal))?[14..] ?? "0";

    private void Amd(string device, bool paused)
    {
        var (id, name) = ("/gpu/" + Bus(device), GpuName(device, "AMD"));
        void Add(string sensor, SensorUnit unit, double? value) => this.Add(id, name, HardwareKind.Gpu, sensor, unit, value);
        double? Value(string file) => paused ? null : Number($"{device}/{file}");

        Add("GPU Core", SensorUnit.Load, Value("gpu_busy_percent"));
        Add("GPU Memory Used", SensorUnit.SmallData, Value("mem_info_vram_used") / 1048576);
        Add("GPU Memory Total", SensorUnit.SmallData, Value("mem_info_vram_total") / 1048576);
        if (paused || Chips($"{device}/hwmon").FirstOrDefault().Path is not { } chip) return;
        foreach (var t in Inputs(chip, "temp"))
            Add(t.Label switch { "edge" or null => "GPU Core", "junction" => "GPU Hot Spot", "mem" => "GPU Memory", var other => other }, SensorUnit.Temperature, t.Value / 1000);
        foreach (var f in Inputs(chip, "freq"))
            Add(f.Label switch { "sclk" => "GPU Core", "mclk" => "GPU Memory", var other => other ?? $"Clock #{f.Index}" }, SensorUnit.Clock, f.Value / 1e6);
        foreach (var v in Inputs(chip, "in"))
            Add(v.Label == "vddgfx" ? "GPU Core" : v.Label ?? $"Voltage #{v.Index}", SensorUnit.Voltage, v.Value / 1000);
        foreach (var f in Inputs(chip, "fan")) Add("GPU Fan", SensorUnit.Fan, f.Value);
        if ((Number($"{chip}/power1_average") ?? Number($"{chip}/power1_input")) is { } microwatts) Add("GPU Package", SensorUnit.Power, microwatts / 1e6);
    }

    /// <summary>Nom tiré de la liste publique pci.ids, installée avec la plupart des distributions.</summary>
    private string GpuName(string device, string brand)
    {
        if (_gpuNames.TryGetValue(device, out var known)) return known;
        var (vendor, model) = (Text($"{device}/vendor")?[2..] ?? "", Text($"{device}/device")?[2..] ?? "");
        var found = new[] { "usr/share/hwdata/pci.ids", "usr/share/misc/pci.ids" }.Select(Find).FirstOrDefault(n => n is not null);
        // « Navi 21 [Radeon RX 6800] » : le nom commercial est entre crochets.
        var commercial = found is not null && found.IndexOf('[') is >= 0 and var start ? found[(start + 1)..].TrimEnd(']') : found;
        return _gpuNames[device] = $"{brand} {commercial ?? model}".Trim();

        string? Find(string file) => Lines(file).SkipWhile(l => !l.StartsWith(vendor + " ", StringComparison.OrdinalIgnoreCase)).Skip(1)
            .TakeWhile(l => l.StartsWith('\t')).FirstOrDefault(l => l.StartsWith($"\t{model} ", StringComparison.OrdinalIgnoreCase))?[(model.Length + 1)..].Trim();
    }

    // --- Disques

    private void Disks()
    {
        var seen = new Dictionary<string, int>();
        var volumes = Volumes();
        foreach (var disk in Folders("sys/block").Order(StringComparer.Ordinal))
        {
            var path = $"sys/block/{disk}";
            // Disques réels seulement : ni loop, ni zram, ni lecteur optique, ni volumes LVM ou RAID, dont les disques sont déjà là.
            if (!Directory.Exists(At($"{path}/device")) || disk.StartsWith("sr", StringComparison.Ordinal) || Text($"{path}/hidden") == "1" || Number($"{path}/size") is null or 0) continue;
            var model = Text($"{path}/device/model") is { Length: > 0 } m ? m : disk;
            var rank = seen[model] = seen.GetValueOrDefault(model) + 1;
            // ponytail: deux disques du même modèle sont distingués par leur ordre ; par numéro de série s'il s'avère instable.
            var device = $"/disk/{model.Replace('/', '-')}{(rank > 1 ? "-" + rank : "")}";
            void Add(string sensor, SensorUnit unit, double? value) => this.Add(device, model, HardwareKind.Storage, sensor, unit, value);

            // Champs de block/stat : 0 lectures, 2 secteurs lus, 3 ms de lecture, 4 écritures, 6 secteurs écrits, 7 ms d'écriture, 9 ms d'activité.
            // Un secteur y vaut toujours 512 octets.
            if (Text($"{path}/stat")?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray() is { Length: >= 10 } s)
            {
                var d = Delta("disk/" + disk, [s[0], s[2], s[3], s[4], s[6], s[7], s[9]]);
                if (d is { } x && x.Change.Any(c => c < 0)) d = null; // compteurs repartis de zéro
                double? Rate(int field) => d?.Change[field] / d?.Seconds;
                Add("Total Activity", SensorUnit.Load, Rate(6) is { } busy ? Math.Min(busy / 10, 100) : null);
                Add("Read Rate", SensorUnit.Throughput, Rate(1) * 512);
                Add("Write Rate", SensorUnit.Throughput, Rate(4) * 512);
                Add("Read Operations", SensorUnit.Operations, Rate(0));
                Add("Write Operations", SensorUnit.Operations, Rate(3));
                Add("Average Latency", SensorUnit.Milliseconds, d is not { Change: var c } ? null : c[0] + c[3] == 0 ? 0 : (c[2] + c[5]) / (c[0] + c[3]));
            }
            foreach (var chip in Chips($"{path}/device").Concat(Chips($"{path}/device/hwmon")).Where(c => c.Name is "nvme" or "drivetemp"))
                foreach (var t in Inputs(chip.Path, "temp"))
                    Add(t.Label == "Composite" ? "Composite Temperature" : t.Label is null ? "Temperature" : $"Temperature #{Math.Max(1, t.Index - 1)}", SensorUnit.Temperature, t.Value / 1000);
            var mounted = volumes.Where(v => v.Key.StartsWith("/dev/" + disk, StringComparison.Ordinal)).Select(v => v.Value).ToList();
            if (mounted.Count > 0) Add("Used Space", SensorUnit.Load, 100 * (1 - mounted.Sum(v => (double)v.Free) / mounted.Sum(v => (double)v.Total)));
            if (double.TryParse(Text($"{path}/device/device/current_link_speed")?.Split(' ')[0], CultureInfo.InvariantCulture, out var transfers))
            {
                Add("PCIe Link Speed", SensorUnit.LinkSpeed, transfers);
                Add("PCIe Link Width", SensorUnit.Count, Number($"{path}/device/device/current_link_width"));
            }
        }
    }

    /// <summary>Volumes montés. ponytail: un volume chiffré (LUKS) ou LVM n'est pas rattaché à son disque, dont l'espace n'est alors pas affiché.</summary>
    private Dictionary<string, (long Total, long Free)> Volumes()
    {
        var result = new Dictionary<string, (long, long)>();
        if (root != "/") return result;
        foreach (var parts in Lines("proc/self/mounts").Select(l => l.Split(' ')).Where(p => p.Length > 1 && p[0].StartsWith("/dev/", StringComparison.Ordinal)))
        {
            if (result.ContainsKey(parts[0])) continue;
            try
            {
                var drive = new DriveInfo(parts[1].Replace("\\040", " "));
                if (drive.TotalSize > 0) result[parts[0]] = (drive.TotalSize, drive.TotalFreeSpace);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return result;
    }

    // --- Batterie

    private bool OnBattery()
    {
        var supplies = Folders("sys/class/power_supply").Select(f => $"sys/class/power_supply/{f}").ToList();
        return supplies.Any(s => IsBattery(s) && Text($"{s}/status") == "Discharging") && !supplies.Any(s => Text($"{s}/type") is "Mains" or "USB" && Text($"{s}/online") == "1");
    }

    /// <summary>« Device » désigne la pile d'une souris ou d'un casque.</summary>
    private bool IsBattery(string supply) => Text($"{supply}/type") == "Battery" && Text($"{supply}/scope") != "Device" && Text($"{supply}/present") != "0";

    private void Batteries()
    {
        foreach (var folder in Folders("sys/class/power_supply").Order(StringComparer.Ordinal))
        {
            var path = $"sys/class/power_supply/{folder}";
            if (!IsBattery(path)) continue;
            var name = $"{Text($"{path}/manufacturer")} {Text($"{path}/model_name")}".Trim() is { Length: > 0 } n ? n : folder;
            void Add(string sensor, SensorUnit unit, double? value) => this.Add("/battery/" + folder, name, HardwareKind.Battery, sensor, unit, value);

            // Le noyau donne des microwattheures, ou des microampèreheures à convertir par la tension nominale.
            var nominal = Number($"{path}/voltage_min_design");
            double? Energy(string field) => Number($"{path}/energy_{field}") / 1000 ?? Number($"{path}/charge_{field}") * nominal / 1e9;
            var volts = Number($"{path}/voltage_now") / 1e6;
            var watts = Number($"{path}/power_now") / 1e6 ?? Number($"{path}/current_now") / 1e6 * volts;
            Add("Charge Level", SensorUnit.Level, Number($"{path}/capacity"));
            Add("Fully-Charged Capacity", SensorUnit.Energy, Positive(Energy("full")));
            Add("Designed Capacity", SensorUnit.Energy, Positive(Energy("full_design")));
            Add("Remaining Capacity", SensorUnit.Energy, Energy("now"));
            Add("Voltage", SensorUnit.Voltage, volts);
            Add("Charge/Discharge Rate", SensorUnit.Power, watts is { } w ? Math.Abs(w) : null);
            if (Positive(Number($"{path}/cycle_count")) is { } cycles) Add("Cycle Count", SensorUnit.Count, cycles); // 0 : non suivi par la batterie
        }
    }

    private static double? Positive(double? value) => value > 0 ? value : null;

    // --- Réseau

    private void Networks()
    {
        foreach (var name in Folders("sys/class/net").Order(StringComparer.Ordinal))
        {
            var path = $"sys/class/net/{name}";
            if (!Directory.Exists(At($"{path}/device")) || Text($"{path}/operstate") != "up") continue;
            if (Number($"{path}/statistics/rx_bytes") is not { } received || Number($"{path}/statistics/tx_bytes") is not { } sent) continue;
            void Add(string sensor, SensorUnit unit, double? value) => this.Add("/net/" + name, name, HardwareKind.Network, sensor, unit, value);
            var d = Delta("net/" + name, [received, sent]);
            Add("Download Speed", SensorUnit.Throughput, d?.Change[0] / d?.Seconds);
            Add("Upload Speed", SensorUnit.Throughput, d?.Change[1] / d?.Seconds);
            Add("Data Downloaded", SensorUnit.Data, received / 1073741824);
            Add("Data Uploaded", SensorUnit.Data, sent / 1073741824);
        }
    }

    // --- Carte mère, barrettes et autres puces

    private void OtherChips()
    {
        var ranks = new Dictionary<string, int>();
        var supplies = Folders("sys/class/power_supply").ToHashSet();
        foreach (var (path, chip) in Chips("sys/class/hwmon"))
        {
            if (ReadElsewhere.Contains(chip) || supplies.Contains(chip)) continue;
            // Le numéro hwmonN change d'un démarrage à l'autre : l'identifiant suit le nom de la puce.
            var rank = ranks[chip] = ranks.GetValueOrDefault(chip) + 1;
            var memory = chip is "jc42" or "spd5118";
            var name = memory ? $"DIMM #{rank}" : rank > 1 ? $"{chip} #{rank}" : chip;
            void Add(string sensor, SensorUnit unit, double? value) => this.Add($"/chip/{chip}-{rank}", name, memory ? HardwareKind.Memory : HardwareKind.Motherboard, sensor, unit, value);
            foreach (var t in Inputs(path, "temp")) Add(t.Label ?? (memory ? "Temperature" : $"Temperature #{t.Index}"), SensorUnit.Temperature, t.Value / 1000);
            foreach (var v in Inputs(path, "in")) Add(v.Label ?? $"Voltage #{v.Index}", SensorUnit.Voltage, v.Value / 1000);
            foreach (var c in Inputs(path, "curr")) Add(c.Label ?? $"Current #{c.Index}", SensorUnit.Current, c.Value / 1000);
            foreach (var p in Inputs(path, "power")) Add(p.Label ?? $"Power #{p.Index}", SensorUnit.Power, p.Value / 1e6);
            foreach (var f in Inputs(path, "fan"))
            {
                Add(f.Label ?? $"Fan #{f.Index}", SensorUnit.Fan, f.Value);
                if (Number($"{path}/pwm{f.Index}") is { } pwm) Add(f.Label ?? $"Fan #{f.Index}", SensorUnit.Control, pwm / 255 * 100);
            }
        }
    }

    // --- Accès aux fichiers

    private IEnumerable<(string Path, string Name)> Chips(string folder) => Folders(folder).Where(f => ChipFolder().IsMatch(f))
        .OrderBy(f => f.Length).ThenBy(f => f, StringComparer.Ordinal).Select(f => ($"{folder}/{f}", Text($"{folder}/{f}/name") ?? "")).Where(c => c.Item2.Length > 0);

    [GeneratedRegex(@"^hwmon\d+$")]
    private static partial Regex ChipFolder();

    /// <summary>Entrées « temp1_input », « fan2_input »… avec leur étiquette. Une sonde que le noyau déclare en défaut n'a pas de valeur.</summary>
    private IEnumerable<(int Index, string? Label, double? Value)> Inputs(string chip, string type) =>
        Directory.EnumerateFiles(At(chip), type + "*_input").Select(f => Path.GetFileName(f)[type.Length..^6])
            .Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var i) ? i : -1).Where(i => i >= 0).Order().ToList()
            .Select(i => (i, Text($"{chip}/{type}{i}_label") is { Length: > 0 } label ? label : null,
                Text($"{chip}/{type}{i}_fault") == "1" ? null : Number($"{chip}/{type}{i}_input")));

    private void Add(string device, string hardware, HardwareKind kind, string sensor, SensorUnit unit, double? value)
    {
        var first = $"{device}/{unit}/{sensor.Replace(' ', '-').Replace('/', '-')}".ToLowerInvariant();
        var id = first;
        for (var n = 2; _readings.Exists(r => r.Id == id); n++) id = $"{first}:{n}"; // deux sondes au même nom restent distinctes
        _readings.Add(new(id, hardware, kind, sensor, unit, Reading.Clean(kind, unit, (float?)value)));
    }

    /// <returns>Écart depuis le relevé précédent, ou null au premier.</returns>
    private (double Seconds, double[] Change)? Delta(string key, double[] values)
    {
        var now = _clock();
        var known = _previous.TryGetValue(key, out var before);
        _previous[key] = (now, values);
        return known && now > before.Time ? (now - before.Time, [.. values.Zip(before.Values, (a, b) => a - b)]) : null;
    }

    private string At(string path) => Path.Combine(root, path);

    private IEnumerable<string> Folders(string path) => Directory.Exists(At(path)) ? Directory.EnumerateDirectories(At(path)).Select(p => Path.GetFileName(p)) : [];

    private string? Text(string path)
    {
        // Un fichier de /sys peut exister et refuser la lecture, par exemple quand l'appareil dort.
        try { return File.Exists(At(path)) ? File.ReadAllText(At(path)).Trim() : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private double? Number(string path) => double.TryParse(Text(path), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    private string[] Lines(string path)
    {
        try { return File.Exists(At(path)) ? File.ReadAllLines(At(path)) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
}
