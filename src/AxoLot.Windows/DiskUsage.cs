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
    public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
}

/// <param name="Unreadable">Dossiers que les droits du compte ne permettent pas de lire.</param>
public sealed record DiskReport(FolderUsage Root, List<FoundFile> Largest, int Unreadable);

/// <summary>Mesure l'espace occupé, en lecture seule. Aucun fichier n'est ouvert, donc rien n'est téléchargé du cloud.</summary>
public static class DiskUsage
{
    private const int LargestCount = 100;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    private readonly record struct Entry(string Name, bool IsDirectory, long Size);

    public static DiskReport Measure(string path, IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        var root = new FolderUsage(System.IO.Path.GetFullPath(path), null);
        var largest = new PriorityQueue<FoundFile, long>();
        var (unreadable, seen) = (0, 0);
        Visit(root);
        var files = new List<FoundFile>();
        while (largest.TryDequeue(out var file, out _)) files.Add(file);
        files.Reverse();
        return new(root, files, unreadable);

        void Visit(FolderUsage folder)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                foreach (var entry in new FileSystemEnumerable<Entry>(folder.Path,
                    (ref FileSystemEntry e) => new(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length),
                    new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 })
                {
                    ShouldIncludePredicate = (ref FileSystemEntry e) => Counts(e.Attributes, e.IsDirectory),
                })
                {
                    if (entry.IsDirectory)
                    {
                        folder.Folders.Add(new(System.IO.Path.Join(folder.Path, entry.Name), folder));
                        continue;
                    }
                    folder.Files++;
                    folder.OwnSize += entry.Size;
                    if (++seen % 20_000 == 0) progress?.Report(seen);
                    if (largest.Count < LargestCount || entry.Size > largest.Peek().Size)
                    {
                        largest.Enqueue(new(System.IO.Path.Join(folder.Path, entry.Name), entry.Size), entry.Size);
                        if (largest.Count > LargestCount) largest.Dequeue();
                    }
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
