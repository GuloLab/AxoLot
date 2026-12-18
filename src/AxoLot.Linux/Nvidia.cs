using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Cartes NVIDIA, par la bibliothèque NVML livrée avec le pilote officiel. Source : https://docs.nvidia.com/deploy/nvml-api/</summary>
internal static class Nvidia
{
    private const string Library = "libnvidia-ml.so.1";

    private static readonly Lazy<bool> Ready = new(() =>
    {
        try { return nvmlInit_v2() == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    });

    public static List<Reading> Read()
    {
        var readings = new List<Reading>();
        if (!Ready.Value) return readings;
        for (uint i = 0; nvmlDeviceGetHandleByIndex_v2(i, out var gpu) == 0; i++)
        {
            var buffer = new byte[96];
            var name = nvmlDeviceGetName(gpu, buffer, (uint)buffer.Length) == 0 ? Encoding.UTF8.GetString(buffer).Split('\0')[0] : "NVIDIA";
            // Au réveil, le pilote annonce parfois une puissance absurde : au-delà du double de la limite (en mW), elle est écartée.
            var maxPower = nvmlDeviceGetPowerManagementLimitConstraints(gpu, out _, out var max) == 0 && max > 0 ? max / 500f : 2000;
            void Add(string sensor, SensorUnit unit, int code, double value) => readings.Add(new(
                $"/gpu/nvidia-{i}/{unit}/{sensor.Replace(' ', '-')}".ToLowerInvariant(), name, HardwareKind.Gpu, sensor, unit,
                code == 0 ? Reading.Clean(HardwareKind.Gpu, unit, (float)value, maxPower) : null));

            Add("GPU Core", SensorUnit.Temperature, nvmlDeviceGetTemperature(gpu, 0, out var celsius), celsius);
            var loads = nvmlDeviceGetUtilizationRates(gpu, out var load);
            Add("GPU Core", SensorUnit.Load, loads, load.Gpu);
            Add("GPU Memory Controller", SensorUnit.Load, loads, load.Memory);
            Add("GPU Package", SensorUnit.Power, nvmlDeviceGetPowerUsage(gpu, out var milliwatts), milliwatts / 1000d);
            Add("GPU Core", SensorUnit.Clock, nvmlDeviceGetClockInfo(gpu, 0, out var core), core);
            Add("GPU Memory", SensorUnit.Clock, nvmlDeviceGetClockInfo(gpu, 2, out var memory), memory);
            var sizes = nvmlDeviceGetMemoryInfo(gpu, out var bytes);
            Add("GPU Memory Used", SensorUnit.SmallData, sizes, bytes.Used / 1048576d);
            Add("GPU Memory Free", SensorUnit.SmallData, sizes, bytes.Free / 1048576d);
            Add("GPU Memory Total", SensorUnit.SmallData, sizes, bytes.Total / 1048576d);
            // Un portable ne communique souvent pas son ventilateur : rien n'est affiché plutôt qu'une ligne vide.
            if (nvmlDeviceGetFanSpeed(gpu, out var fan) == 0) Add("GPU Fan", SensorUnit.Control, 0, fan);
        }
        return readings;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization { public uint Gpu, Memory; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo { public ulong Total, Free, Used; }

    [DllImport(Library)] private static extern int nvmlInit_v2();
    [DllImport(Library)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport(Library)] private static extern int nvmlDeviceGetName(nint device, byte[] name, uint length);
    [DllImport(Library)] private static extern int nvmlDeviceGetTemperature(nint device, int sensor, out uint celsius);
    [DllImport(Library)] private static extern int nvmlDeviceGetUtilizationRates(nint device, out Utilization rates);
    [DllImport(Library)] private static extern int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);
    [DllImport(Library)] private static extern int nvmlDeviceGetPowerManagementLimitConstraints(nint device, out uint min, out uint max);
    [DllImport(Library)] private static extern int nvmlDeviceGetClockInfo(nint device, int clock, out uint megahertz);
    [DllImport(Library)] private static extern int nvmlDeviceGetMemoryInfo(nint device, out MemoryInfo memory);
    [DllImport(Library)] private static extern int nvmlDeviceGetFanSpeed(nint device, out uint percent);
}
