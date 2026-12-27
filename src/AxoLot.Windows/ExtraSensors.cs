using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <param name="Pnp">Identifiant du périphérique, pour lire le lien PCIe de son contrôleur.</param>
internal sealed record DiskCounters(string Model, string Pnp, long BytesRead, long BytesWritten, long ReadTime, long WriteTime, long IdleTime, uint Reads, uint Writes, long Time);

/// <summary>
/// Mesures absentes de LibreHardwareMonitor mais présentes dans HWMonitor : activité fine des disques, lien PCIe,
/// limites de la carte NVIDIA, zones thermiques. Uniquement des interfaces documentées de Windows et NVIDIA, en lecture, sans droits admin.
/// </summary>
internal sealed class ExtraSensors : IDisposable
{
    private readonly Dictionary<string, DiskCounters> _previous = [];
    private List<string> _disks = [];
    private int _reads;
    private nint _query, _zones;

    /// <param name="deviceOf">Préfixe d'identifiant du n-ième composant de ce nom, s'il est déjà lu par la bibliothèque.</param>
    /// <param name="has">Capteur déjà fourni : il n'est pas ajouté une seconde fois.</param>
    public IEnumerable<Reading> Read(Func<HardwareKind, string, int, string?> deviceOf, Func<string, string, bool> has, (string Id, string Name)? board, string? nvidia, string? nvidiaId)
    {
        foreach (var reading in Disks(deviceOf, has)) yield return reading;
        if (nvidia is not null && nvidiaId is not null) foreach (var reading in Nvidia(nvidiaId, nvidia)) yield return reading;
        if (board is { } b)
        {
            var i = 0;
            foreach (var celsius in Zones())
                yield return Make(b.Id, b.Name, HardwareKind.Motherboard, "acpi", $"Thermal Zone #{i++}", SensorUnit.Temperature, celsius);
        }
    }

    public void Dispose()
    {
        if (_query != 0) _ = PdhCloseQuery(_query);
        _query = 0;
    }

    private static Reading Make(string device, string hardware, HardwareKind kind, string group, string name, SensorUnit unit, double? value) =>
        new($"{device}/{group}/{name.Replace(' ', '-').ToLowerInvariant()}", hardware, kind, name, unit, Reading.Clean(kind, unit, (float?)value));

    private IEnumerable<Reading> Disks(Func<HardwareKind, string, int, string?> deviceOf, Func<string, string, bool> has)
    {
        // Un disque branché en cours de route est trouvé au plus tard 30 s après.
        if (_reads++ % 15 == 0) _disks = Interfaces(new("53f56307-b6bf-11d0-94f2-00a0c91efb8b")); // GUID_DEVINTERFACE_DISK
        var seen = new Dictionary<string, int>();
        foreach (var path in _disks)
        {
            if (Counters(path) is not { } now) continue;
            var rank = seen[now.Model] = seen.GetValueOrDefault(now.Model) + 1;
            // ponytail: deux disques du même modèle sont associés par leur ordre ; à relier par numéro de série si l'ordre s'avère différent.
            var device = deviceOf(HardwareKind.Storage, now.Model, rank - 1) ?? $"/disk/{now.Model}{(rank > 1 ? "-" + rank : "")}";
            Reading Disk(string name, SensorUnit unit, double? value) => Make(device, now.Model, HardwareKind.Storage, "windows", name, unit, value);

            var rates = _previous.TryGetValue(path, out var before) ? Rates(before, now) : null;
            _previous[path] = now;
            if (!has(device, "Total Activity"))
            {
                yield return Disk("Total Activity", SensorUnit.Load, rates?.Activity);
                yield return Disk("Read Rate", SensorUnit.Throughput, rates?.ReadBytes);
                yield return Disk("Write Rate", SensorUnit.Throughput, rates?.WriteBytes);
            }
            yield return Disk("Read Operations", SensorUnit.Operations, rates?.Reads);
            yield return Disk("Write Operations", SensorUnit.Operations, rates?.Writes);
            yield return Disk("Average Latency", SensorUnit.Milliseconds, rates?.Latency);
            if (Link(now.Pnp) is var (speed, width))
            {
                yield return Disk("PCIe Link Speed", SensorUnit.LinkSpeed, speed);
                yield return Disk("PCIe Link Width", SensorUnit.Count, width);
            }
        }
    }

    /// <returns>null si l'intervalle est nul ou si les compteurs sont repartis de zéro. Sans opération, la latence est 0, comme dans HWMonitor.</returns>
    internal static (double Activity, double ReadBytes, double WriteBytes, double Reads, double Writes, double Latency)? Rates(DiskCounters a, DiskCounters b)
    {
        var elapsed = (double)(b.Time - a.Time); // unités de 100 ns
        if (elapsed <= 0 || b.BytesRead < a.BytesRead || b.BytesWritten < a.BytesWritten) return null;
        var seconds = elapsed / 10_000_000;
        // Compteurs de 32 bits : la soustraction sans signe reste juste quand ils reviennent à zéro.
        double reads = unchecked(b.Reads - a.Reads), writes = unchecked(b.Writes - a.Writes);
        return (Math.Clamp(100 - (b.IdleTime - a.IdleTime) / elapsed * 100, 0, 100), (b.BytesRead - a.BytesRead) / seconds, (b.BytesWritten - a.BytesWritten) / seconds,
            reads / seconds, writes / seconds, reads + writes == 0 ? 0 : (b.ReadTime - a.ReadTime + b.WriteTime - a.WriteTime) / (reads + writes) / 10_000);
    }

    /// <summary>Génération PCIe vers débit d'une ligne, en GT/s.</summary>
    internal static double? Speed(uint generation) => generation switch { 1 => 2.5, 2 => 5, 3 => 8, 4 => 16, 5 => 32, 6 => 64, _ => null };

    private static DiskCounters? Counters(string path)
    {
        // Accès 0 : lire des informations, sans aucun droit sur le contenu du disque.
        using var disk = CreateFileW(path, 0, 3, 0, 3, 0, 0);
        if (disk.IsInvalid) return null;
        var data = new byte[1024];
        if (!DeviceIoControl(disk, 0x2D1400, new byte[12], 12, data, data.Length, out _, 0)) return null; // IOCTL_STORAGE_QUERY_PROPERTY
        string Text(int at)
        {
            var offset = BitConverter.ToInt32(data, at);
            if (offset <= 0 || offset >= data.Length) return "";
            var end = Array.IndexOf(data, (byte)0, offset);
            return Encoding.ASCII.GetString(data, offset, (end < 0 ? data.Length : end) - offset).Trim();
        }
        var (vendor, product) = (Text(12), Text(16));
        var model = vendor.Length == 0 || vendor == "NVMe" ? product : $"{vendor} {product}";
        if (model.Length == 0) return null;
        var perf = new byte[88];
        if (!DeviceIoControl(disk, 0x70020, null, 0, perf, perf.Length, out _, 0)) return null; // IOCTL_DISK_PERFORMANCE
        long L(int at) => BitConverter.ToInt64(perf, at);
        return new(model, path, L(0), L(8), L(16), L(24), L(32), BitConverter.ToUInt32(perf, 40), BitConverter.ToUInt32(perf, 44), L(56));
    }

    private static List<string> Interfaces(Guid type)
    {
        if (CM_Get_Device_Interface_List_SizeW(out var size, ref type, null, 0) != 0) return [];
        var list = new char[size];
        return CM_Get_Device_Interface_ListW(ref type, null, list, size, 0) != 0 ? [] : [.. new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries)];
    }

    private static uint? Node(string path)
    {
        var instance = new Key(new("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256); // DEVPKEY_Device_InstanceId
        var name = new byte[800];
        var size = name.Length;
        return CM_Get_Device_Interface_PropertyW(path, ref instance, out _, name, ref size, 0) == 0
            && CM_Locate_DevNodeW(out var node, Encoding.Unicode.GetString(name, 0, size).TrimEnd('\0'), 0) == 0 ? node : null;
    }

    /// <summary>
    /// Carte graphique endormie d'après Windows, sans la réveiller : https://learn.microsoft.com/windows-hardware/drivers/install/devpkey-device-powerdata
    /// État inconnu : faux, la carte est alors lue comme avant.
    /// </summary>
    /// <param name="vendor">Fabricant PCI : « 10DE » pour NVIDIA, « 1002 » pour AMD.</param>
    internal static bool IsGpuAsleep(string vendor)
    {
        var cards = Interfaces(new("5b45201d-f2f2-4f3b-85bb-30ff1f953599")).FindAll(p => p.Contains("VEN_" + vendor, StringComparison.OrdinalIgnoreCase)); // GUID_DEVINTERFACE_DISPLAY_ADAPTER
        return cards.Count > 0 && cards.TrueForAll(path =>
        {
            var power = new Key(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 32); // DEVPKEY_Device_PowerData
            var data = new byte[256];
            var size = data.Length;
            // CM_POWER_DATA : taille, puis état le plus récent. 4 : PowerDeviceD3.
            return Node(path) is { } node && CM_Get_DevNode_PropertyW(node, ref power, out _, data, ref size, 0) == 0 && BitConverter.ToInt32(data, 4) == 4;
        });
    }

    /// <summary>Lien actuel du contrôleur NVMe. null pour un disque SATA, USB ou virtuel.</summary>
    private static (double Speed, uint Width)? Link(string path)
    {
        if (Node(path) is not { } node || CM_Get_Parent(out var parent, node, 0) != 0) return null;
        return Number(parent, 9) is { } generation && Speed(generation) is { } speed && Number(parent, 10) is { } width ? (speed, width) : null;

        // DEVPKEY_PciDevice_CurrentLinkSpeed et CurrentLinkWidth
        static uint? Number(uint node, uint id)
        {
            var key = new Key(new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), id);
            var value = new byte[4];
            var length = 4;
            return CM_Get_DevNode_PropertyW(node, ref key, out _, value, ref length, 0) == 0 ? BitConverter.ToUInt32(value) : null;
        }
    }

    // ponytail: première carte NVIDIA seulement ; à relier par bus PCI si un PC en a plusieurs.
    private static IEnumerable<Reading> Nvidia(string id, string name)
    {
        if (!Nvml.Value || Try(() => (nvmlDeviceGetHandleByIndex_v2(0, out var d), d)) is not { } gpu) yield break;
        Reading Gpu(string sensor, SensorUnit unit, double? value) => Make(id, name, HardwareKind.Gpu, "nvml", sensor, unit, value);

        if (Try(() => (nvmlDeviceGetEnforcedPowerLimit(gpu, out var mw), mw)) is { } limit) yield return Gpu("GPU Power Limit", SensorUnit.Power, limit / 1000d);
        if (Try(() => (nvmlDeviceGetCurrPcieLinkGeneration(gpu, out var g), g)) is { } generation) yield return Gpu("PCIe Link Speed", SensorUnit.LinkSpeed, Speed(generation));
        if (Try(() => (nvmlDeviceGetCurrPcieLinkWidth(gpu, out var w), w)) is { } width) yield return Gpu("PCIe Link Width", SensorUnit.Count, width);
        if (Try(() => (nvmlDeviceGetCurrentClocksThrottleReasons(gpu, out var r), r)) is not { } reasons) yield break;
        // Masques de nvml.h : nvmlClocksThrottleReason*
        yield return Gpu("Limited By Power", SensorUnit.Flag, (reasons & (0x4 | 0x80)) != 0 ? 1 : 0);
        yield return Gpu("Limited By Temperature", SensorUnit.Flag, (reasons & (0x20 | 0x40)) != 0 ? 1 : 0);
        yield return Gpu("Limited By Hardware", SensorUnit.Flag, (reasons & 0x8) != 0 ? 1 : 0);
        yield return Gpu("GPU Idle", SensorUnit.Flag, (reasons & 0x1) != 0 ? 1 : 0);
    }

    private static T? Try<T>(Func<(int Code, T Value)> call) where T : struct
    {
        try { return call() is (0, var value) ? value : null; }
        catch (EntryPointNotFoundException) { return null; } // pilote trop ancien
    }

    private static readonly Lazy<bool> Nvml = new(() =>
    {
        try { return nvmlInit_v2() == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    });

    /// <summary>Zones thermiques déclarées par le PC à Windows, en °C.</summary>
    private List<double> Zones()
    {
        var result = new List<double>();
        if (_query == 0)
        {
            if (PdhOpenQueryW(0, 0, out _query) != 0) return result;
            _ = PdhAddEnglishCounterW(_query, @"\Thermal Zone Information(*)\High Precision Temperature", 0, out _zones);
        }
        if (_zones == 0 || PdhCollectQueryData(_query) != 0) return result;
        int size = 0, count = 0;
        _ = PdhGetFormattedCounterArrayW(_zones, 0x200, ref size, ref count, 0); // PDH_FMT_DOUBLE : taille nécessaire
        if (size <= 0) return result;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (PdhGetFormattedCounterArrayW(_zones, 0x200, ref size, ref count, buffer) == 0)
                for (var i = 0; i < count; i++) // nom (8 octets), état (4), alignement (4), valeur en dixièmes de kelvin
                    if (Marshal.ReadInt32(buffer, i * 24 + 8) is 0 or 1)
                        result.Add(BitConverter.Int64BitsToDouble(Marshal.ReadInt64(buffer, i * 24 + 16)) / 10 - 273.15);
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Key(Guid format, uint id)
    {
        public Guid Format = format;
        public uint Id = id;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, int inputSize, byte[] output, int outputSize, out int returned, nint overlapped);

    [DllImport("cfgmgr32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out int size, ref Guid type, string? device, uint flags);

    [DllImport("cfgmgr32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid type, string? device, [Out] char[] list, int size, uint flags);

    [DllImport("cfgmgr32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Get_Device_Interface_PropertyW(string path, ref Key key, out uint type, byte[] value, ref int size, uint flags);

    [DllImport("cfgmgr32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Locate_DevNodeW(out uint node, string instance, uint flags);

    [DllImport("cfgmgr32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Get_Parent(out uint parent, uint node, uint flags);

    [DllImport("cfgmgr32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CM_Get_DevNode_PropertyW(uint node, ref Key key, out uint type, byte[] value, ref int size, uint flags);

    [DllImport("pdh"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int PdhOpenQueryW(nint source, nint user, out nint query);

    [DllImport("pdh", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);

    [DllImport("pdh"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int PdhCollectQueryData(nint query);

    [DllImport("pdh"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int PdhGetFormattedCounterArrayW(nint counter, uint format, ref int size, ref int count, nint items);

    [DllImport("pdh"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int PdhCloseQuery(nint query);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlInit_v2();

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetEnforcedPowerLimit(nint device, out uint milliwatts);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetCurrPcieLinkGeneration(nint device, out uint generation);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetCurrPcieLinkWidth(nint device, out uint width);

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetCurrentClocksThrottleReasons(nint device, out ulong reasons);
}
