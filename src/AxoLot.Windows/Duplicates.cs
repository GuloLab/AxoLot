using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Size">Taille d'une copie.</param>
public sealed record DuplicateGroup(long Size, List<FoundFile> Files)
{
    /// <summary>Espace rendu si une seule copie reste.</summary>
    public long Extra => Size * (Files.Count - 1);

    /// <summary>Copie arrivée la première à sa place.</summary>
    public FoundFile Oldest => Files.MinBy(f => f.NewestUtc)!;
}

/// <summary>
/// Fichiers au contenu identique dans les dossiers personnels, en lecture seule. Taille, puis début du fichier,
/// puis SHA-256 complet. Aucune copie n'est choisie à la place de l'utilisateur.
/// </summary>
public static class Duplicates
{
    public const long Minimum = 1 << 20;

    /// <summary>Dossiers d'outils de développement, dont les copies sont voulues. Ceux qui commencent par un point aussi (.git).</summary>
    private static readonly HashSet<string> Tools = new(["node_modules", "venv", "__pycache__", "site-packages"], StringComparer.OrdinalIgnoreCase);
    private const int Start = 64 * 1024;

    internal static bool IsTool(string folder) => Tools.Contains(folder);

    /// <summary>Fichiers cachés ou système, liens et fichiers restés dans le cloud : jamais lus, donc jamais téléchargés.</summary>
    internal const FileAttributes Skipped = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
        | FileAttributes.Offline | (FileAttributes)0x440000;

    /// <summary>Téléchargements, où que l'utilisateur l'ait placé. Null s'il est introuvable.</summary>
    public static string? Downloads { get; } = SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var path) == 0 && Directory.Exists(path) ? Resolve(path) : null;

    [DllImport("shell32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out string path);

    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Dossiers personnels, sous leur chemin réel. Les seuls où un doublon ou un gros fichier peut être pris.</summary>
    public static string[] Zones { get; } = [.. Personal().Where(Directory.Exists).Select(Resolve).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(f => !Holds(f, Resolve(Profile) ?? Profile))];

    /// <summary>Un dossier personnel déplacé à la racine du disque de Windows contiendrait aussi Windows et les programmes : il n'est pas retenu.</summary>
    internal static bool Holds(string folder, string profile) => (profile + '\\').StartsWith(folder.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    public static bool InOneDrive(string path) => OneDrive().Any(f => path.StartsWith(f.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase));

    /// <param name="progress">Nombre de fichiers lus.</param>
    public static List<DuplicateGroup> Find(IEnumerable<string> folders, long minimum = Minimum, IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        var paths = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); // un dossier peut en contenir un autre de la liste
        var bySize = new Dictionary<long, List<string>>();
        foreach (var folder in folders)
            foreach (var (path, size, newest) in new FileSystemEnumerable<(string, long, DateTime)>(folder, (ref FileSystemEntry e) => (e.ToFullPath(), e.Length, CleaningScanner.Newest(ref e)),
                new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = Skipped })
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && e.Length >= minimum,
                ShouldRecursePredicate = (ref FileSystemEntry e) => !e.FileName.StartsWith('.') && !Tools.Contains(e.FileName.ToString()),
            })
            {
                cancel.ThrowIfCancellationRequested();
                if (paths.TryAdd(path, newest)) (bySize.TryGetValue(size, out var list) ? list : bySize[size] = []).Add(path);
            }

        var read = 0;
        var groups = new List<DuplicateGroup>();
        foreach (var (size, candidates) in bySize.Where(p => p.Value.Count > 1))
        {
            // Même identifiant de fichier : un seul fichier sous plusieurs noms (lien physique), rien à gagner.
            var byStart = candidates.Select(p => Read(p, Start)).OfType<(string Path, string Id, string Hash)>()
                .DistinctBy(f => f.Id).GroupBy(f => f.Hash).Where(g => g.Count() > 1);
            foreach (var same in byStart)
            {
                var full = size <= Start ? same.Select(f => (f.Path, f.Hash)) : same.Select(f => Read(f.Path, long.MaxValue)).OfType<(string Path, string Id, string Hash)>().Select(f => (f.Path, f.Hash));
                foreach (var group in full.GroupBy(f => f.Hash).Where(g => g.Count() > 1))
                    groups.Add(new(size, [.. group.Select(f => new FoundFile(f.Path, size, paths[f.Path])).OrderBy(f => f.Path, StringComparer.CurrentCultureIgnoreCase)]));
            }
        }
        return [.. groups.OrderByDescending(g => g.Extra)];

        (string, string, string)? Read(string path, long length)
        {
            if (++read % 50 == 0) progress?.Report(read);
            try { return Hash(path, length, cancel); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or AxoLot.Core.SafetyException) { return null; } // utilisé, verrouillé ou disparu
        }
    }

    /// <summary>Identifiant du fichier et SHA-256 de ses premiers octets.</summary>
    internal static (string Path, string Id, string Hash) Hash(string path, long length, CancellationToken cancel)
    {
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.SequentialScan, BufferSize = 0,
        });
        var info = NativeFile.Read(stream.SafeFileHandle);
        if ((info.Attributes & Skipped) != 0) throw new IOException(); // devenu lien ou en ligne depuis l'énumération
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        for (var left = length; left > 0;)
        {
            cancel.ThrowIfCancellationRequested();
            var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
            if (count == 0) break;
            hash.AppendData(buffer, 0, count);
            left -= count;
        }
        return (path, info.Id, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static string? Resolve(string folder)
    {
        try { return NativeFile.Resolve(folder); }
        catch (Exception e) when (e is AxoLot.Core.SafetyException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static IEnumerable<string> Personal()
    {
        foreach (var folder in new[]
        {
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
        })
            if (Environment.GetFolderPath(folder) is { Length: > 0 } path) yield return path;
        if (Downloads is { } downloads) yield return downloads;
        foreach (var path in OneDrive()) yield return path;
    }

    private static IEnumerable<string> OneDrive() =>
        new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" }.Select(Environment.GetEnvironmentVariable).OfType<string>().Where(p => p.Length > 0);
}
