using System.Diagnostics;
using System.IO.Enumeration;
using AxoLot.Core;

namespace AxoLot.Windows;

public sealed class FolderUsage(string path, FolderUsage? parent)
{
    public string Path { get; } = path;
    public FolderUsage? Parent { get; } = parent;
    public long Size { get; internal set; }
    public int Files { get; internal set; }
    /// <summary>Taille des fichiers placés directement dans ce dossier.</summary>
    public long OwnSize { get; internal set; }
    public List<FolderUsage> Folders { get; } = [];
    /// <summary>Dossier personnel, ou rangé dans l'un d'eux.</summary>
    internal bool Personal { get; init; }
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
}

/// <param name="Unreadable">Dossiers que les droits du compte ne permettent pas de lire.</param>
/// <param name="Personal">Plus gros fichiers des dossiers personnels : les seuls que l'utilisateur peut choisir de retirer.</param>
public sealed record DiskReport(FolderUsage Root, List<FoundFile> Largest, int Unreadable, List<FoundFile> Personal);

/// <summary>Mesure l'espace occupé, en lecture seule. Aucun fichier n'est ouvert, donc rien n'est téléchargé du cloud.</summary>
public static class DiskUsage
{
    private const int LargestCount = 100;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <param name="Plain">Ni caché, ni système, ni en ligne.</param>
    private readonly record struct Entry(string Name, bool IsDirectory, long Size, DateTime NewestUtc, bool Plain);

    /// <param name="personal">Dossiers personnels, sous leur chemin réel. Les dossiers d'outils qu'ils contiennent, comme .git, n'en font pas partie.</param>
    public static DiskReport Measure(string path, IProgress<int>? progress = null, CancellationToken cancel = default, params string[] personal)
    {
        path = System.IO.Path.GetFullPath(path);
        var zones = personal.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var root = new FolderUsage(path, null) { Personal = zones.Contains(path) };
        var (largest, chosen) = (new PriorityQueue<FoundFile, long>(), new PriorityQueue<FoundFile, long>());
        var (unreadable, seen) = (0, 0);
        Visit(root);
        return new(root, Sorted(largest), unreadable, Sorted(chosen));

        static List<FoundFile> Sorted(PriorityQueue<FoundFile, long> queue)
        {
            var files = new List<FoundFile>();
            while (queue.TryDequeue(out var file, out _)) files.Add(file);
            files.Reverse();
            return files;
        }

        static void Keep(PriorityQueue<FoundFile, long> queue, FolderUsage folder, Entry entry)
        {
            if (queue.Count == LargestCount && entry.Size <= queue.Peek().Size) return;
            queue.Enqueue(new(System.IO.Path.Join(folder.Path, entry.Name), entry.Size, entry.NewestUtc), entry.Size);
            if (queue.Count > LargestCount) queue.Dequeue();
        }

        void Visit(FolderUsage folder)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                foreach (var entry in new FileSystemEnumerable<Entry>(folder.Path,
                    (ref FileSystemEntry e) => new(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, CleaningScanner.Newest(ref e), (e.Attributes & Duplicates.Skipped) == 0),
                    new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 })
                {
                    ShouldIncludePredicate = (ref FileSystemEntry e) => Counts(e.Attributes, e.IsDirectory),
                })
                {
                    if (entry.IsDirectory)
                    {
                        var child = System.IO.Path.Join(folder.Path, entry.Name);
                        folder.Folders.Add(new(child, folder) { Personal = zones.Contains(child) || (folder.Personal && entry.Plain && !entry.Name.StartsWith('.') && !Duplicates.IsTool(entry.Name)) });
                        continue;
                    }
                    folder.Files++;
                    folder.OwnSize += entry.Size;
                    if (++seen % 20_000 == 0) progress?.Report(seen);
                    Keep(largest, folder, entry);
                    if (folder.Personal && entry.Plain && entry.Size >= Duplicates.Minimum) Keep(chosen, folder, entry);
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { unreadable++; }
            folder.Size = folder.OwnSize;
            foreach (var child in folder.Folders)
            {
                Visit(child);
                folder.Size += child.Size;
                folder.Files += child.Files;
            }
            folder.Folders.Sort((a, b) => b.Size.CompareTo(a.Size));
        }
    }

    /// <summary>Ouvre l'Explorateur de Windows sur le fichier, sans l'exécuter. Un chemin ne peut pas contenir de guillemet.</summary>
    public static void Reveal(string path) =>
        Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{path}\""))?.Dispose();

    /// <summary>Dossier que Windows garde après une mise à niveau. Mesuré seulement : le retirer revient à Windows.</summary>
    /// <remarks>Un fichier rangé sous plusieurs noms y est compté plusieurs fois : c'est un maximum.</remarks>
    internal static string OldWindows { get; } = System.IO.Path.GetPathRoot(Environment.SystemDirectory) + "Windows.old";

    /// <summary>Ni lien ni jonction, pour ne rien compter deux fois. Un fichier resté en ligne n'occupe pas le disque.</summary>
    private static bool Counts(FileAttributes attributes, bool isDirectory) => isDirectory
        ? !attributes.HasFlag(FileAttributes.ReparsePoint)
        : (attributes & (FileAttributes.Offline | RecallOnDataAccess)) == 0;
}
