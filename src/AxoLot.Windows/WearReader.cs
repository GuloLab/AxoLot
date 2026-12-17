using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <summary>Journal de santé NVMe (page 02h), tel que le SSD le donne.</summary>
/// <param name="Critical">Avertissements critiques, un bit par défaut. 0 : aucun.</param>
/// <param name="Used">Part de la durée de vie prévue par le fabricant déjà consommée. Peut dépasser 100.</param>
/// <param name="Spare">Réserve de cellules restante, et le seuil sous lequel le SSD se déclare en danger.</param>
public sealed record SsdHealth(string Name, string Serial, byte Critical, int Used, int Spare, int SpareThreshold, double WrittenTb, long Hours, long MediaErrors)
{
    public const string Source = "NVM Express Base Specification, SMART / Health Information (Log Page 02h)";
}

public sealed record BatteryWeek(DateTimeOffset Time, long Design, long Full);

/// <param name="Design">Capacité d'origine, en mWh.</param>
/// <param name="Full">Capacité à pleine charge aujourd'hui, en mWh.</param>
/// <param name="History">Une valeur par semaine, gardée par Windows.</param>
public sealed record BatteryHealth(string Name, long Design, long Full, int? Cycles, List<BatteryWeek> History)
{
    public const string Source = "Microsoft Learn, powercfg /batteryreport";
}

/// <summary>Usure lue sans droits admin et sans rien modifier.</summary>
public static class WearReader
{
    private const uint QueryProperty = 0x2D1400;

    /// <summary>SSD NVMe seulement : un SSD SATA ne donne pas ce journal sans droits admin.</summary>
    public static List<SsdHealth> Ssds()
    {
        var drives = new List<SsdHealth>();
        for (var i = 0; i < 32; i++)
        {
            // Aucun droit demandé : Windows permet alors seulement les questions sur le disque.
            using var disk = CreateFileW(@"\\.\PhysicalDrive" + i.ToString(CultureInfo.InvariantCulture), 0, 3, 0, 3, 0, 0);
            if (disk.IsInvalid) continue;
            var (name, serial) = Describe(disk);
            if (HealthLog(disk) is { } log) drives.Add(Parse(log, name, serial));
        }
        return drives;
    }

    internal static SsdHealth Parse(byte[] log, string name, string serial)
    {
        // Compteurs de 128 bits : les 64 bits bas suffisent pour des millions de To.
        long Counter(int at) => (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(log.AsSpan(at)), long.MaxValue);
        return new(name, serial, log[0], log[5], log[3], log[4], Counter(48) * 512_000.0 / 1e12, Counter(128), Counter(160));
    }

    private static byte[]? HealthLog(SafeFileHandle disk)
    {
        // STORAGE_PROPERTY_QUERY (protocole), puis STORAGE_PROTOCOL_SPECIFIC_DATA, puis les 512 octets du journal.
        var buffer = new byte[8 + 40 + 512];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, 50); // StorageDeviceProtocolSpecificProperty
        Span<int> data = [3, 2, 2, 0, 40, 512]; // NVMe, page de journal, page 02h, sous-valeur, position, longueur
        for (var k = 0; k < data.Length; k++) BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(8 + k * 4), data[k]);
        return DeviceIoControl(disk, QueryProperty, buffer, buffer.Length, buffer, buffer.Length, out var read, 0) && read >= buffer.Length
            ? buffer[48..] : null;
    }

    private static (string Name, string Serial) Describe(SafeFileHandle disk)
    {
        var buffer = new byte[1024]; // STORAGE_DEVICE_DESCRIPTOR
        if (!DeviceIoControl(disk, QueryProperty, new byte[12], 12, buffer, buffer.Length, out _, 0)) return ("", "");
        string Text(int at)
        {
            var offset = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(at));
            if (offset <= 0 || offset >= buffer.Length) return "";
            var end = Array.IndexOf(buffer, (byte)0, offset);
            return Encoding.ASCII.GetString(buffer, offset, (end < 0 ? buffer.Length : end) - offset).Trim();
        }
        return ($"{Text(12)} {Text(16)}".Trim(), Text(24));
    }

    /// <summary>Rapport batterie de Windows, écrit dans le dossier d'AxoLot puis effacé. Liste vide sans batterie.</summary>
    public static List<BatteryHealth> Batteries()
    {
        var folder = Path.Combine(WindowsSafety.UserData, "temp");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "battery.xml");
        using (var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), ["/batteryreport", "/xml", "/output", file])
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!)
        {
            process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(30_000)) process.Kill();
        }
        if (!File.Exists(file)) return [];
        try { return Parse(XDocument.Load(file)); }
        finally { File.Delete(file); }
    }

    internal static List<BatteryHealth> Parse(XDocument report)
    {
        static long Number(XElement e, string name) => long.TryParse((string?)e.Attribute(name) ?? e.Element(e.Name.Namespace + name)?.Value, CultureInfo.InvariantCulture, out var n) ? n : 0;
        var ns = report.Root!.Name.Namespace;
        var history = report.Root.Element(ns + "History")?.Elements(ns + "HistoryEntry")
            .Where(h => DateTimeOffset.TryParse((string?)h.Attribute("EndDate"), CultureInfo.InvariantCulture, out _))
            .Select(h => new BatteryWeek(DateTimeOffset.Parse((string)h.Attribute("EndDate")!, CultureInfo.InvariantCulture), Number(h, "DesignCapacity"), Number(h, "FullChargeCapacity")))
            .Where(w => w.Design > 0 && w.Full > 0).ToList() ?? [];
        var batteries = report.Root.Element(ns + "Batteries")?.Elements(ns + "Battery").ToList() ?? [];
        // Windows ne dit pas à quelle batterie appartient l'historique : il n'est rattaché que s'il n'y en a qu'une.
        return [.. batteries.Select(b => new BatteryHealth(b.Element(ns + "Id")?.Value.Trim() ?? "", Number(b, "DesignCapacity"), Number(b, "FullChargeCapacity"),
                b.Element(ns + "CycleCount") is { } c && int.TryParse(c.Value, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
                batteries.Count == 1 ? history : []))
            .Where(b => b.Design > 0 && b.Full > 0)];
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, nint overlapped);
}
