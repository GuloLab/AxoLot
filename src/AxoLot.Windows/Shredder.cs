using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

public enum DiskKind { Unknown, HardDisk, Flash }

/// <summary>Dit si réécrire un fichier efface vraiment son ancien contenu.</summary>
public static class Shredder
{
    public const string Source = "https://csrc.nist.gov/pubs/sp/800/88/r2/final";

    /// <summary>Un SSD écrit à côté de l'ancien contenu : l'écrasement n'y est jamais garanti.</summary>
    public static DiskKind Disk(string path)
    {
        using var volume = CreateFileW($@"\\.\{path[..1]}:", 0, 3, 0, 3, 0, 0); // aucun droit demandé : seulement des questions
        var answer = new byte[12]; // DEVICE_SEEK_PENALTY_DESCRIPTOR
        byte[] query = [7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]; // StorageDeviceSeekPenaltyProperty
        return volume.IsInvalid || !DeviceIoControl(volume, 0x2D1400, query, query.Length, answer, answer.Length, out var read, 0) || read < 9 ? DiskKind.Unknown
            : answer[8] != 0 ? DiskKind.HardDisk : DiskKind.Flash;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int read, nint overlapped);
}

/// <summary>Écrase puis supprime un fichier. Irréversible et sans sauvegarde, par nature. Windows et les programmes sont refusés.</summary>
internal sealed class ShredHandler : IActionHandler
{
    private const int Block = 1 << 20, Cluster = 4096;

    /// <summary>Compressé, chiffré, à trous ou resté en ligne : une réécriture n'atteindrait pas l'ancien contenu.</summary>
    private const FileAttributes Elsewhere = FileAttributes.Compressed | FileAttributes.Encrypted | FileAttributes.SparseFile | FileAttributes.IntegrityStream
        | FileAttributes.Offline | (FileAttributes)0x440000;

    private static readonly string[] Forbidden = [.. new[]
        {
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
        }.Select(Environment.GetFolderPath).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData"))
        .Concat(new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" }.Select(Environment.GetEnvironmentVariable))
        .Where(f => !string.IsNullOrEmpty(f)).Select(f => f!.TrimEnd('\\') + '\\')];

    private readonly string[] _forbidden;

    public ShredHandler() : this(Forbidden) { }

    /// <param name="forbidden">Les essais utilisent un dossier temporaire, situé dans AppData.</param>
    internal ShredHandler(string[] forbidden) => _forbidden = forbidden;

    public ActionKind Kind => ActionKind.ShredFile;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        using var file = NativeFile.Open(request.Target);
        var info = Check(request.Target, file);
        return new(Describe(info), info.Size);
    }

    public string? Prepare(string id, ActionRequest request) => null; // une copie serait l'inverse du but ; l'aperçu le dit

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> report)
    {
        var path = entry.Request.Target;
        // Seul à l'ouvrir : un fichier utilisé par un programme est refusé.
        using var file = NativeFile.Open(path, forChange: true, exclusive: true);
        var info = Check(path, file);
        if (Describe(info) != entry.Before) throw new SafetyException(Messages.FileChanged);
        Overwrite(file, info.Size, percent => report(ActionPhase.Installing, percent));
        using (var folder = NativeFile.Open(Path.GetDirectoryName(path)!, directory: true)) NativeFile.Move(file, folder, entry.Id); // l'ancien nom quitte le dossier
        NativeFile.Destroy(file);
    }

    /// <summary>Une seule passe : NIST SP 800-88r2 juge les passes multiples inutiles. Va au bout du dernier bloc, où peut rester la fin d'une version plus longue.</summary>
    internal static void Overwrite(SafeFileHandle file, long size, Action<int> report)
    {
        var length = (size + Cluster - 1) / Cluster * Cluster;
        var buffer = new byte[Block];
        if (size is > 0 and < Cluster)
        {
            // Un petit fichier vit dans la table des fichiers : l'agrandir d'abord le déplacerait en y laissant l'ancien contenu.
            var small = buffer.AsSpan(0, (int)size);
            RandomNumberGenerator.Fill(small);
            RandomAccess.Write(file, small, 0);
            RandomAccess.FlushToDisk(file);
        }
        var last = -1;
        for (long at = 0; at < length;)
        {
            var part = buffer.AsSpan(0, (int)Math.Min(Block, length - at));
            RandomNumberGenerator.Fill(part);
            RandomAccess.Write(file, part, at);
            at += part.Length;
            if ((int)(at * 100.0 / length) is var percent && percent > last) report(last = percent);
        }
        RandomAccess.FlushToDisk(file);
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.ShredNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        if (!File.Exists(entry.Request.Target))
            return File.Exists(Path.Combine(Path.GetDirectoryName(entry.Request.Target)!, entry.Id)) ? ActualState.Unknown : ActualState.After;
        using var file = NativeFile.Open(entry.Request.Target);
        return Describe(NativeFile.Read(file)) == entry.Before ? ActualState.Before : ActualState.Unknown;
    }

    private NativeFile.Info Check(string path, SafeFileHandle file)
    {
        if (Array.Exists(_forbidden, f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase))) throw new SafetyException(string.Format(Messages.ProtectedPlace, path));
        var info = NativeFile.Read(file);
        if ((info.Attributes & (FileAttributes.System | FileAttributes.ReadOnly)) != 0) throw new SafetyException(Messages.ShredReadOnly);
        if ((info.Attributes & Elsewhere) != 0) throw new SafetyException(Messages.ShredElsewhere);
        if (NativeFile.Links(file) != 1) throw new SafetyException(Messages.ShredLinked);
        return info;
    }

    private static string Describe(NativeFile.Info info) => string.Create(CultureInfo.InvariantCulture, $"{info.Id}|{info.Size}|{info.LastWriteUtc:O}");
}
