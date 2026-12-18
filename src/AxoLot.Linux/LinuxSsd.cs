using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Linux;

/// <summary>
/// Journal de santé des SSD NVMe, demandé au noyau comme le fait nvme-cli. Réservé à root. Une seule commande possible : lire la page 02h.
/// https://github.com/torvalds/linux/blob/master/include/uapi/linux/nvme_ioctl.h
/// </summary>
internal static class LinuxSsd
{
    private const nuint AdminCommand = 0xC0484E41; // _IOWR('N', 0x41, struct nvme_passthru_cmd), 72 octets
    private const string Folder = "/sys/class/nvme";

    public static List<SsdHealth> Read()
    {
        var drives = new List<SsdHealth>();
        if (!Directory.Exists(Folder)) return drives;
        foreach (var controller in Directory.EnumerateDirectories(Folder).Order(StringComparer.Ordinal))
        {
            string Text(string file) => File.Exists($"{controller}/{file}") ? File.ReadAllText($"{controller}/{file}").Trim() : "";
            try
            {
                // Pas les disques d'un autre PC, atteints par le réseau.
                if (Text("transport") is "tcp" or "rdma" or "fc" or "loop") continue;
                using var device = File.OpenHandle("/dev/" + Path.GetFileName(controller));
                if (HealthLog(device) is { } log) drives.Add(SsdHealth.Parse(log, Text("model"), Text("serial")));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // disque retiré ou en défaut : les autres restent lus
        }
        return drives;
    }

    private static byte[]? HealthLog(SafeFileHandle device)
    {
        var log = new byte[512];
        var command = new byte[72];
        var pinned = GCHandle.Alloc(log, GCHandleType.Pinned); // le noyau écrit à cette adresse
        try
        {
            command[0] = 0x02; // Get Log Page
            BinaryPrimitives.WriteUInt32LittleEndian(command.AsSpan(4), uint.MaxValue); // tout le disque
            BinaryPrimitives.WriteInt64LittleEndian(command.AsSpan(24), pinned.AddrOfPinnedObject());
            BinaryPrimitives.WriteInt32LittleEndian(command.AsSpan(36), log.Length);
            BinaryPrimitives.WriteInt32LittleEndian(command.AsSpan(40), 0x02 | (log.Length / 4 - 1) << 16); // page 02h, longueur en mots de 32 bits
            BinaryPrimitives.WriteInt32LittleEndian(command.AsSpan(64), 5000); // ms
            return ioctl(device, AdminCommand, command) == 0 ? log : null;
        }
        finally { pinned.Free(); }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(SafeFileHandle device, nuint request, byte[] command);
}
