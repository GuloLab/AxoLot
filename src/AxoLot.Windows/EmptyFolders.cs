using System.IO.Enumeration;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Inside">Nombre de sous-dossiers, tous vides eux aussi.</param>
public sealed record EmptyFolder(string Path, int Inside);

/// <summary>Dossiers sans aucun fichier, dans les dossiers personnels seulement : ailleurs, un programme peut attendre le sien.</summary>
public static class EmptyFolders
{
    public const string Source = "https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-removedirectoryw";

    private const FileAttributes Special = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000;

    public static List<EmptyFolder> Find() => Find(Duplicates.Zones);

    /// <summary>Seul le dossier le plus haut d'une branche vide est rendu.</summary>
    internal static List<EmptyFolder> Find(string[] zones)
    {
        var found = new List<EmptyFolder>();
        foreach (var zone in zones) Visit(zone);
        return [.. found.DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase).OrderBy(f => f.Path, StringComparer.CurrentCultureIgnoreCase)];

        // Nombre de sous-dossiers, ou null si la branche contient autre chose que des dossiers ordinaires.
        int? Visit(string folder)
        {
            var empty = !zones.Contains(folder, StringComparer.OrdinalIgnoreCase);
            var children = new List<EmptyFolder>();
            try
            {
                foreach (var (name, attributes) in new FileSystemEnumerable<(string, FileAttributes)>(folder, (ref FileSystemEntry e) => (e.FileName.ToString(), e.Attributes),
                    new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }))
                {
                    var path = Path.Join(folder, name);
                    if (!attributes.HasFlag(FileAttributes.Directory) || (attributes & Special) != 0 || name.StartsWith('.') || Duplicates.IsTool(name)) empty = false;
                    else if (Visit(path) is { } inside) children.Add(new(path, inside));
                    else empty = false;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { empty = false; }
            if (empty) return children.Sum(c => c.Inside + 1);
            found.AddRange(children);
            return null;
        }
    }
}

/// <summary>Retire une branche de dossiers vides. Windows refuse lui-même de retirer un dossier qui contient quelque chose.</summary>
internal sealed class EmptyFolderHandler(string[] zones) : IActionHandler
{
    private const int MaxFolders = 1000;

    public ActionKind Kind => ActionKind.RemoveEmptyFolder;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckZone(request.Target);
        return new(JsonSerializer.Serialize(Read(request.Target), WindowsJson.Default.ListString), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null; // la liste des dossiers est dans le journal

    public void Execute(JournalEntry entry)
    {
        var target = entry.Request.Target;
        CheckZone(target);
        using var parent = NativeFile.Open(Path.GetDirectoryName(target)!, directory: true); // ne peut plus être remplacé par un lien
        if (JsonSerializer.Serialize(Read(target), WindowsJson.Default.ListString) != entry.Before) throw new SafetyException(Messages.FolderNotEmpty);
        foreach (var folder in Folders(entry).Reverse()) Directory.Delete(folder, recursive: false);
    }

    public void Undo(JournalEntry entry)
    {
        CheckZone(entry.Request.Target);
        if (Inspect(entry) != ActualState.After) throw new SafetyException(Messages.ValueChanged);
        foreach (var folder in Folders(entry)) QuarantineHandler.OpenOrCreate(folder).Dispose();
    }

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        if (!Path.Exists(entry.Request.Target)) return ActualState.After;
        try { return JsonSerializer.Serialize(Read(entry.Request.Target), WindowsJson.Default.ListString) == entry.Before ? ActualState.Before : ActualState.Unknown; }
        catch (SafetyException) { return ActualState.Unknown; }
    }

    /// <summary>Du plus haut au plus profond.</summary>
    private static IEnumerable<string> Folders(JournalEntry entry) =>
        JsonSerializer.Deserialize(entry.Before, WindowsJson.Default.ListString)!.Select(f => entry.Request.Target + f);

    private void CheckZone(string path)
    {
        if (!zones.Any(z => path.StartsWith(z.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase))
            || zones.Any(z => (z + '\\').StartsWith(path.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase)))
            throw new SafetyException(string.Format(Messages.OutsideZones, path));
    }

    /// <summary>Chemins relatifs, le dossier lui-même en premier. Refuse tout ce qui n'est pas un dossier ordinaire.</summary>
    private static List<string> Read(string target)
    {
        var found = new List<string>();
        Visit(target);
        return found;

        void Visit(string folder)
        {
            using var handle = NativeFile.Open(folder, directory: true);
            var info = new DirectoryInfo(folder);
            // Des droits particuliers ne reviendraient pas avec l'annulation.
            if (found.Count == MaxFolders || info.GetAccessControl(AccessControlSections.Access).GetAccessRules(true, false, typeof(SecurityIdentifier)).Count > 0)
                throw new SafetyException(Messages.FolderSpecial);
            found.Add(folder[target.Length..]);
            foreach (var child in info.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }).OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                if (child is not DirectoryInfo) throw new SafetyException(Messages.FolderNotEmpty);
                Visit(child.FullName);
            }
        }
    }
}
