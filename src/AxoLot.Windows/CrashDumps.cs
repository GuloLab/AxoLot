using System.Diagnostics;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>
/// Rapports d'écran bleu (.dmp). Lit l'en-tête et la liste des pilotes chargés, pour nommer celui où se trouvait l'adresse fautive.
/// Le fichier est traité comme douteux : chaque position est vérifiée, rien n'est exécuté.
/// </summary>
public static class CrashDumps
{
    private const int HeaderSize = 0x2000, MaxSize = 64 * 1024 * 1024, TriageDump = 4;
    // Taille relevée sur de vrais rapports de Windows 10 19045 et Windows 11 26300 : tous les noms de pilotes y sont lisibles.
    private const int EntrySize = 0x90, EntryBase = 0x38, EntryImageSize = 0x48;

    /// <summary>Les 20 rapports les plus récents, puis MEMORY.DMP. Demande les droits admin.</summary>
    internal static List<PcEvent> Read()
    {
        using var control = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CrashControl");
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var folder = new DirectoryInfo(control?.GetValue("MinidumpDir") as string ?? Path.Combine(windows, "Minidump"));
        var files = folder.Exists ? folder.EnumerateFiles("*.dmp").OrderByDescending(f => f.LastWriteTimeUtc).Take(20).ToList() : [];
        if (new FileInfo(control?.GetValue("DumpFile") as string ?? Path.Combine(windows, "MEMORY.DMP")) is { Exists: true } full) files.Add(full);

        var events = new List<PcEvent>();
        foreach (var file in files)
        {
            try
            {
                using var stream = file.OpenRead();
                // D'un vidage complet, seul l'en-tête est lu : il pèse plusieurs gigaoctets.
                var data = new byte[stream.Length > MaxSize ? HeaderSize : (int)stream.Length];
                stream.ReadExactly(data);
                if (Parse(data) is { } found && !events.Any(e => (e.Time - found.Time).Duration() < TimeSpan.FromMinutes(1)))
                    events.Add(new(found.Time, EventKind.Dump, file.Name + found.Time.ToUnixTimeSeconds(), file.Name, "", file.Name, Crash: found.Info));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // rapport en cours d'écriture ou verrouillé
        }
        return events;
    }

    /// <returns>null si ce n'est pas un vidage 64 bits lisible.</returns>
    internal static (DateTimeOffset Time, CrashInfo Info)? Parse(byte[] data)
    {
        if (data.Length < HeaderSize || Encoding.ASCII.GetString(data, 0, 8) != "PAGEDU64") return null;
        var code = BitConverter.ToUInt32(data, 0x38);
        var parameters = Enumerable.Range(0, 4).Select(i => BitConverter.ToUInt64(data, 0x40 + i * 8)).ToArray();
        var ticks = BitConverter.ToInt64(data, 0xFA8);
        if (ticks <= 0 || ticks > DateTime.MaxValue.ToFileTimeUtc()) return null;
        var time = DateTimeOffset.FromFileTime(ticks);
        var driver = StopCode.AddressParameter(code) is { } index && BitConverter.ToUInt32(data, 0xF98) == TriageDump ? DriverAt(data, parameters[index]) : null;
        return (time, new(code, parameters, time, Driver: driver, Exact: true));
    }

    private static string? DriverAt(byte[] data, ulong address)
    {
        uint At(long offset) => offset >= 0 && offset + 4 <= data.Length ? BitConverter.ToUInt32(data, (int)offset) : 0;
        ulong Long(long offset) => offset >= 0 && offset + 8 <= data.Length ? BitConverter.ToUInt64(data, (int)offset) : 0;
        long list = At(HeaderSize + 0x30);
        var count = Math.Min(At(HeaderSize + 0x34), 2000);
        if (address == 0 || list == 0) return null;
        for (var i = 0; i < count; i++)
        {
            var entry = list + i * EntrySize;
            var (start, size) = (Long(entry + EntryBase), At(entry + EntryImageSize));
            if (start == 0 || address < start || address - start >= size) continue;
            long name = At(entry);
            var length = At(name);
            if (name == 0 || length is 0 or > 260 || name + 4 + length * 2 > data.Length) return null;
            return Path.GetFileName(Encoding.Unicode.GetString(data, (int)name + 4, (int)length * 2)).ToLowerInvariant();
        }
        return null;
    }
}

/// <summary>Identité d'un pilote nommé par un rapport.</summary>
/// <param name="Company">null si le fichier n'est plus là.</param>
public sealed record DriverFile(string Name, string? Company, string? Description, string? Version)
{
    public bool IsMicrosoft => Company?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true;

    public static DriverFile Find(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return new(name, null, null, null);
        foreach (var folder in new[] { Path.Combine(Environment.SystemDirectory, "drivers"), Environment.SystemDirectory })
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path)) continue;
            var info = FileVersionInfo.GetVersionInfo(path);
            return new(name, info.CompanyName?.Trim(), info.FileDescription?.Trim(), info.FileVersion?.Trim());
        }
        return new(name, null, null, null);
    }
}
