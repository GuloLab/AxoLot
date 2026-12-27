using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using AxoLot.Core;
using LibreHardwareMonitor.Hardware;

namespace AxoLot.Windows;

/// <summary>Lecture des capteurs par LibreHardwareMonitor. Ne règle jamais rien, ni ventilateur ni tension.</summary>
public static partial class SensorReader
{
    public const string PawnIoPackage = "namazso.PawnIO";
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public static bool IsPawnIoInstalled => PackageHandler.IsInstalled(PawnIoPackage);

    /// <summary>Relevés avec les droits du processus courant.</summary>
    public static async IAsyncEnumerable<SensorFrame> ReadLocalAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        var computer = new Computer
        {
            IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsMotherboardEnabled = true,
            IsControllerEnabled = true, IsStorageEnabled = true, IsBatteryEnabled = true, IsNetworkEnabled = true,
        };
        using var extra = new ExtraSensors();
        try
        {
            await Task.Run(computer.Open, CancellationToken.None);
            using var timer = new PeriodicTimer(Interval);
            do yield return await Task.Run(() => Read(computer, extra), CancellationToken.None);
            while (await timer.WaitForNextTickAsync(cancel));
        }
        finally
        {
            await Task.Run(computer.Close, CancellationToken.None);
        }
    }

    private static SensorFrame Read(Computer computer, ExtraSensors extra)
    {
        var readings = new List<Reading>();
        var seen = new HashSet<string>();
        var types = computer.Hardware.Select(h => h.HardwareType).ToHashSet();
        // Interroger une carte graphique dédiée la réveille : elle est laissée tranquille sur batterie, et dès qu'elle dort.
        // ponytail: une carte qui met plus de 2 s à s'endormir resterait éveillée par nos relevés ; à espacer si un tel PC se présente.
        HardwareType? dedicated = types.Contains(HardwareType.GpuNvidia) ? HardwareType.GpuNvidia : HardwareType.GpuAmd;
        var hasIntegrated = types.Contains(HardwareType.GpuIntel) || (dedicated == HardwareType.GpuNvidia && types.Contains(HardwareType.GpuAmd));
        if (!hasIntegrated || !types.Contains(dedicated.Value) || !(OnBattery() || ExtraSensors.IsGpuAsleep(dedicated == HardwareType.GpuNvidia ? "10DE" : "1002"))) dedicated = null;

        var networks = ActiveNetworks();
        foreach (var hardware in computer.Hardware)
        {
            if (hardware.HardwareType == HardwareType.Network
                && !networks.Any(n => hardware.Identifier.ToString().Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
            Collect(hardware, hardware.HardwareType == dedicated, readings, seen);
        }
        AddExtras(computer, extra, dedicated, readings);
        return new(DateTimeOffset.Now, [.. readings], dedicated is not null);
    }

    private static void AddExtras(Computer computer, ExtraSensors extra, HardwareType? paused, List<Reading> readings)
    {
        IHardware? First(HardwareType type) => computer.Hardware.FirstOrDefault(h => h.HardwareType == type);
        var board = First(HardwareType.Motherboard);
        var nvidia = paused == HardwareType.GpuNvidia ? null : First(HardwareType.GpuNvidia);
        var names = readings.Select(r => r.Id[..Math.Max(0, r.Id.LastIndexOf('/', Math.Max(0, r.Id.LastIndexOf('/') - 1)))] + "|" + r.Name).ToHashSet();
        try
        {
            readings.AddRange(extra.Read(
                (kind, name, rank) => computer.Hardware.Where(h => KindOf(h.HardwareType) == kind && h.Name.Trim() == name).ElementAtOrDefault(rank)?.Identifier.ToString(),
                (device, name) => names.Contains(device + "|" + name),
                board is null ? null : (board.Identifier.ToString(), board.Name.Trim()), nvidia?.Name.Trim(), nvidia?.Identifier.ToString()).ToList());
        }
        catch (Exception e) when (e is not OutOfMemoryException) { } // ces compléments ne doivent jamais priver des autres mesures
    }

    private static void Collect(IHardware hardware, bool paused, List<Reading> readings, HashSet<string> seen)
    {
        var failed = paused;
        if (!paused)
        {
            // Un composant en défaut ne doit pas masquer les autres.
            try { hardware.Update(); }
            catch (Exception e) when (e is not OutOfMemoryException) { failed = true; }
        }
        var kind = KindOf(hardware.HardwareType);
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.IsDefaultHidden || UnitOf(sensor.SensorType) is not { } unit || Constant().IsMatch(sensor.Name)) continue;
            // La bibliothèque donne parfois le même identifiant à deux capteurs, par exemple « GPU Bus » et « GPU Memory ».
            var id = sensor.Identifier.ToString();
            if (!seen.Add(id)) seen.Add(id += ":" + sensor.Name);
            readings.Add(new(id, hardware.Name.Trim(), kind, sensor.Name, unit,
                failed ? null : Reading.Clean(kind, unit, sensor.Name == "Degradation Level" && sensor.Value < 0 ? 0 : sensor.Value, // batterie au-dessus de sa capacité d'origine
                    hardware.HardwareType == HardwareType.GpuNvidia ? NvidiaMaxPower.Value : 2000)));
        }
        foreach (var child in hardware.SubHardware) Collect(child, paused, readings, seen);
    }

    /// <summary>Limites d'usine et valeurs dérivées : utiles au fabricant, pas au suivi.</summary>
    [GeneratedRegex("Distance to TjMax|Limit$|Resolution$|Threshold$|^(Warning|Critical) Temperature$")]
    private static partial Regex Constant();

    private static HashSet<string> ActiveNetworks() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                && !FilterDriver().IsMatch(n.Name))
            .Select(n => n.Id.Trim('{', '}'))];

    /// <summary>Windows présente chaque pilote filtre comme une carte, par exemple « Wi-Fi-QoS Packet Scheduler-0000 ».</summary>
    [GeneratedRegex(@"-\d{4}$")]
    private static partial Regex FilterDriver();

    private static HardwareKind KindOf(HardwareType type) => type switch
    {
        HardwareType.Cpu => HardwareKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => HardwareKind.Gpu,
        HardwareType.Memory => HardwareKind.Memory,
        HardwareType.Motherboard or HardwareType.SuperIO or HardwareType.EmbeddedController => HardwareKind.Motherboard,
        HardwareType.Storage => HardwareKind.Storage,
        HardwareType.Battery => HardwareKind.Battery,
        HardwareType.Network => HardwareKind.Network,
        HardwareType.Cooler => HardwareKind.Cooling,
        _ => HardwareKind.Other,
    };

    private static SensorUnit? UnitOf(SensorType type) => type switch
    {
        SensorType.Temperature => SensorUnit.Temperature,
        SensorType.Load => SensorUnit.Load,
        SensorType.Clock => SensorUnit.Clock,
        SensorType.Voltage => SensorUnit.Voltage,
        SensorType.Current => SensorUnit.Current,
        SensorType.Power => SensorUnit.Power,
        SensorType.Fan => SensorUnit.Fan,
        SensorType.Control => SensorUnit.Control,
        SensorType.Level => SensorUnit.Level,
        SensorType.Data => SensorUnit.Data,
        SensorType.SmallData => SensorUnit.SmallData,
        SensorType.Throughput => SensorUnit.Throughput,
        SensorType.Energy => SensorUnit.Energy,
        SensorType.Factor => SensorUnit.Count,
        _ => null,
    };

    /// <summary>
    /// Deux fois la plus haute limite de puissance annoncée par le pilote. Au réveil de la puce, il renvoie parfois
    /// une puissance absurde ; la marge laisse passer les vrais pics.
    /// ponytail: un seul plafond pour toutes les cartes NVIDIA, à séparer si un PC mélange des modèles très différents.
    /// </summary>
    private static readonly Lazy<float> NvidiaMaxPower = new(() =>
    {
        uint highest = 0;
        try
        {
            if (nvmlInit_v2() != 0) return 2000;
            for (uint i = 0; nvmlDeviceGetHandleByIndex_v2(i, out var device) == 0; i++)
                if (nvmlDeviceGetPowerManagementLimitConstraints(device, out _, out var max) == 0) highest = Math.Max(highest, max);
            _ = nvmlShutdown();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        return highest == 0 ? 2000 : highest / 1000f * 2;
    });

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlInit_v2();

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlShutdown();

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetPowerManagementLimitConstraints(nint device, out uint min, out uint max);

    private static bool OnBattery() => GetSystemPowerStatus(out var status) && status.AcLine == 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct PowerStatus
    {
        public byte AcLine, BatteryFlag, BatteryPercent, SystemFlag;
        public int BatteryLife, BatteryFullLife;
    }

    [DllImport("kernel32")]
    internal static extern bool GetSystemPowerStatus(out PowerStatus status);
}
