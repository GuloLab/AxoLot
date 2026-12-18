using AxoLot.UI;
using System.Text.Json;
using AxoLot.Core;
using AxoLot.Linux;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Arborescences /proc et /sys factices, d'après la documentation du noyau.</summary>
public sealed class LinuxTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "axolot-linux-" + Guid.NewGuid().ToString("N"));
    private double _time = 100;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void Put(string path, string text)
    {
        path = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }

    private void Put(string folder, params (string File, string Text)[] files)
    {
        foreach (var (file, text) in files) Put($"{folder}/{file}", text);
    }

    private Reading[] Two(Action between)
    {
        var sensors = new LinuxSensors(_root, () => _time);
        var first = sensors.Read();
        Assert.Equal(first.Readings.Length, first.Readings.Select(r => r.Id).Distinct().Count());
        _time += 2;
        between();
        return sensors.Read().Readings;
    }

    private static float? Value(Reading[] readings, HardwareKind kind, SensorUnit unit, string name) =>
        Assert.Single(readings, r => r.Kind == kind && r.Unit == unit && r.Name == name).Value;

    [Fact]
    public void Processeur_memoire_et_coeurs()
    {
        Put("proc/cpuinfo", "processor\t: 0\nmodel name\t: Intel(R) Core(TM) i7");
        Put("proc/meminfo", "MemTotal:       16777216 kB\nMemFree:  1 kB\nMemAvailable:    4194304 kB");
        Put("proc/stat", "cpu  100 0 100 800 0 0 0 0 0 0\ncpu0 50 0 50 400 0 0 0 0 0 0\ncpu1 50 0 50 400 0 0 0 0 0 0\nintr 5");
        // Numéros matériels avec un trou : 0 puis 4.
        Put("sys/devices/system/cpu/cpu0", ("topology/core_id", "0"), ("topology/physical_package_id", "0"), ("cpufreq/scaling_cur_freq", "3400000"));
        Put("sys/devices/system/cpu/cpu1", ("topology/core_id", "4"), ("topology/physical_package_id", "0"));
        Put("sys/class/hwmon/hwmon3", ("name", "coretemp"), ("temp1_label", "Package id 0"), ("temp1_input", "61000"),
            ("temp2_label", "Core 0"), ("temp2_input", "58000"), ("temp6_label", "Core 4"), ("temp6_input", "60000"));

        var r = Two(() => Put("proc/stat", "cpu  150 0 100 900 50 0 0 0 0 0\ncpu0 100 0 50 400 0 0 0 0 0 0\ncpu1 50 0 50 500 0 0 0 0 0 0"));
        Assert.Equal(25, Value(r, HardwareKind.Cpu, SensorUnit.Load, "CPU Total")); // l'attente du disque compte comme du repos
        Assert.Equal(100, Value(r, HardwareKind.Cpu, SensorUnit.Load, "CPU Core #1"));
        Assert.Equal(0, Value(r, HardwareKind.Cpu, SensorUnit.Load, "CPU Core #2"));
        Assert.Equal(3400, Value(r, HardwareKind.Cpu, SensorUnit.Clock, "CPU Core #1"));
        Assert.Equal(61, Value(r, HardwareKind.Cpu, SensorUnit.Temperature, "CPU Package"));
        Assert.Equal(60, Value(r, HardwareKind.Cpu, SensorUnit.Temperature, "CPU Core #2"));
        Assert.Equal(75, Value(r, HardwareKind.Memory, SensorUnit.Load, "Memory"));
        Assert.Equal(12, Value(r, HardwareKind.Memory, SensorUnit.Data, "Memory Used"));
        Assert.Single(r.Where(x => x.Kind == HardwareKind.Cpu).Select(x => x.Hardware).Distinct());
    }

    [Fact]
    public void Disque_reseau_et_batterie()
    {
        Put("sys/block/nvme0n1", ("size", "1000"), ("stat", "10 0 100 20 10 0 200 40 0 1000 60"), ("device/model", "Samsung SSD 990   "), ("device/device/current_link_speed", "16.0 GT/s PCIe"), ("device/device/current_link_width", "4"));
        Put("sys/block/nvme0n1/device/hwmon1", ("name", "nvme"), ("temp1_label", "Composite"), ("temp1_input", "41850"), ("temp2_label", "Sensor 1"), ("temp2_input", "45850"));
        Put("sys/class/hwmon/hwmon1", ("name", "nvme"), ("temp1_label", "Composite"), ("temp1_input", "41850"));
        Put("sys/block/loop0", ("size", "50"), ("stat", "1 0 1 1 1 0 1 1 0 1 1"));
        Put("sys/class/net/eth0", ("operstate", "up"), ("device/vendor", "0x8086"), ("statistics/rx_bytes", "1000"), ("statistics/tx_bytes", "0"));
        Put("sys/class/net/docker0", ("operstate", "up"), ("statistics/rx_bytes", "1"), ("statistics/tx_bytes", "1"));
        Put("sys/class/power_supply/BAT0", ("type", "Battery"), ("status", "Discharging"), ("capacity", "80"), ("charge_full", "5000000"), ("charge_full_design", "6000000"),
            ("charge_now", "4000000"), ("voltage_min_design", "11000000"), ("voltage_now", "12000000"), ("current_now", "1000000"), ("cycle_count", "0"));
        Put("sys/class/power_supply/hidpp_battery_0", ("type", "Battery"), ("scope", "Device"), ("capacity", "50"));

        var r = Two(() =>
        {
            Put("sys/block/nvme0n1/stat", "30 0 2100 60 30 0 4200 200 0 2000 260");
            Put("sys/class/net/eth0/statistics/rx_bytes", "5000");
        });
        Assert.Equal(50, Value(r, HardwareKind.Storage, SensorUnit.Load, "Total Activity"));
        Assert.Equal(512_000, Value(r, HardwareKind.Storage, SensorUnit.Throughput, "Read Rate"));
        Assert.Equal(1_024_000, Value(r, HardwareKind.Storage, SensorUnit.Throughput, "Write Rate"));
        Assert.Equal(10, Value(r, HardwareKind.Storage, SensorUnit.Operations, "Read Operations"));
        Assert.Equal(5, Value(r, HardwareKind.Storage, SensorUnit.Milliseconds, "Average Latency"));
        Assert.Equal(41.85f, Value(r, HardwareKind.Storage, SensorUnit.Temperature, "Composite Temperature")); // une seule fois
        Assert.Equal(45.85f, Value(r, HardwareKind.Storage, SensorUnit.Temperature, "Temperature #1"));
        Assert.Equal(16, Value(r, HardwareKind.Storage, SensorUnit.LinkSpeed, "PCIe Link Speed"));
        Assert.Equal(2000, Value(r, HardwareKind.Network, SensorUnit.Throughput, "Download Speed"));
        Assert.Equal(55_000, Value(r, HardwareKind.Battery, SensorUnit.Energy, "Fully-Charged Capacity"));
        Assert.Equal(12, Value(r, HardwareKind.Battery, SensorUnit.Power, "Charge/Discharge Rate"));
        Assert.DoesNotContain(r, x => x.Name == "Cycle Count");
    }

    [Fact]
    public void Carte_mere_et_carte_graphique_AMD()
    {
        Put("usr/share/misc/pci.ids", "1001  Autre\n\t73bf  Faux\n1002  Advanced Micro Devices\n\t73bf  Navi 21 [Radeon RX 6800]\n\t\t1002 0e3a  Sous-marque\n1003  Suivant");
        Put("sys/class/drm/card0/device", ("vendor", "0x1002"), ("device", "0x73bf"), ("gpu_busy_percent", "37"), ("mem_info_vram_used", "1073741824"), ("mem_info_vram_total", "17163091968"));
        Put("sys/class/drm/card0/device/hwmon/hwmon2", ("name", "amdgpu"), ("temp1_label", "edge"), ("temp1_input", "55000"), ("temp2_label", "junction"), ("temp2_input", "63000"),
            ("fan1_input", "1200"), ("power1_average", "95000000"), ("freq1_label", "sclk"), ("freq1_input", "2100000000"));
        Put("sys/class/drm/card0-HDMI-A-1/status", "connected");
        Put("sys/class/hwmon/hwmon4", ("name", "nct6798"), ("fan2_input", "850"), ("pwm2", "102"), ("fan3_input", "0"), ("in0_input", "1184"),
            ("temp1_label", "SYSTIN"), ("temp1_input", "35000"), ("temp2_input", "127000"), ("temp3_input", "40000"), ("temp3_fault", "1"));

        var r = new LinuxSensors(_root, () => _time).Read().Readings;
        Assert.Equal("AMD Radeon RX 6800", Assert.Single(r.Where(x => x.Kind == HardwareKind.Gpu).Select(x => x.Hardware).Distinct()));
        Assert.Equal(55, Value(r, HardwareKind.Gpu, SensorUnit.Temperature, "GPU Core"));
        Assert.Equal(37, Value(r, HardwareKind.Gpu, SensorUnit.Load, "GPU Core"));
        Assert.Equal(2100, Value(r, HardwareKind.Gpu, SensorUnit.Clock, "GPU Core"));
        Assert.Equal(95, Value(r, HardwareKind.Gpu, SensorUnit.Power, "GPU Package"));
        Assert.Equal(1024, Value(r, HardwareKind.Gpu, SensorUnit.SmallData, "GPU Memory Used"));
        Assert.Equal(850, Value(r, HardwareKind.Motherboard, SensorUnit.Fan, "Fan #2"));
        Assert.Equal(40, Value(r, HardwareKind.Motherboard, SensorUnit.Control, "Fan #2"));
        Assert.Equal(0, Value(r, HardwareKind.Motherboard, SensorUnit.Fan, "Fan #3")); // à l'arrêt
        Assert.Equal(1.184f, Value(r, HardwareKind.Motherboard, SensorUnit.Voltage, "Voltage #0"));
        Assert.Null(Value(r, HardwareKind.Motherboard, SensorUnit.Temperature, "Temperature #2")); // sonde débranchée
        Assert.Null(Value(r, HardwareKind.Motherboard, SensorUnit.Temperature, "Temperature #3")); // en défaut selon le noyau
    }

    [Fact]
    public void Carte_graphique_endormie_laissee_tranquille()
    {
        Put("sys/class/drm/card0/device", ("vendor", "0x1002"), ("device", "0x73bf"), ("gpu_busy_percent", "0"), ("power/runtime_status", "suspended"));
        Put("sys/class/drm/card0/device/hwmon/hwmon2", ("name", "amdgpu"), ("temp1_input", "55000"));
        var frame = new LinuxSensors(_root, () => _time).Read();
        Assert.True(frame.GpuPaused);
        Assert.Null(Value(frame.Readings, HardwareKind.Gpu, SensorUnit.Load, "GPU Core"));
        Assert.DoesNotContain(frame.Readings, x => x.Unit == SensorUnit.Temperature);
    }

    [Fact]
    public void Identite_du_PC()
    {
        Put("etc/os-release", "NAME=\"Debian\"\nPRETTY_NAME=\"Debian GNU/Linux 13 (trixie)\"");
        Put("proc/meminfo", "MemTotal: 1024 kB");
        Put("sys/class/dmi/id", ("sys_vendor", "LENOVO"), ("product_name", "82RG"), ("product_version", "Legion 5"), ("bios_version", "To be filled by O.E.M."));
        var facts = new LinuxSensors(_root).Facts();
        Assert.Equal(("LENOVO Legion 5", "Debian GNU/Linux 13 (trixie)", null, 1048576L), (facts.Model, facts.System, facts.Bios, facts.Memory));
    }

    [Fact]
    public void Aucun_capteur_ne_plante_rien() => Assert.Empty(new LinuxSensors(_root).Read().Readings);

    [Fact]
    public void Regles_et_entretiens_linux_expliques()
    {
        using var rules = JsonDocument.Parse(typeof(LinuxRules).Assembly.GetManifestResourceStream("cleaning.json")!);
        foreach (var rule in rules.RootElement.EnumerateArray())
            foreach (var key in new[] { "Rule_" + rule.GetProperty("id"), "RuleNote_" + rule.GetProperty("id"), "RuleCategory" + rule.GetProperty("category"), "CategoryNote" + rule.GetProperty("category") })
                Assert.NotNull(Strings.ResourceManager.GetString(key));
        foreach (var tool in new[] { LinuxTools.AptCache, LinuxTools.DnfCache, LinuxTools.Journal })
            Assert.All(new[] { "Space_", "SpaceNote_" }, prefix => Assert.NotNull(Strings.ResourceManager.GetString(prefix + tool)));
    }
}
