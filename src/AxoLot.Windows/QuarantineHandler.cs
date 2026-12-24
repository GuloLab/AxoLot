using System.Globalization;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Met un fichier en quarantaine par simple renommage sur le même volume.</summary>
internal sealed class QuarantineHandler : IActionHandler
{
    /// <summary>Tout Windows est protégé, sauf ces sous-dossiers.</summary>
    private static readonly string[] CleanableWindows = ["Temp", @"SoftwareDistribution\Download"];
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    private readonly string[] _zones;
    private readonly string _quarantine;
    private readonly string[] _protected;
    private readonly bool _duplicates;

    public ActionKind Kind { get; }

    /// <summary>Condition en plus des zones, vérifiée à l'aperçu puis juste avant l'action. Renvoie la raison d'un refus.</summary>
    public Func<string, string?>? Refuse { get; init; }

    /// <param name="zones">Seuls dossiers où un fichier peut être pris, sous leur chemin réel. « * » remplace un nom de dossier.</param>
    /// <param name="kind">Copies en trop et fichiers choisis : les dossiers personnels deviennent permis. Pour une copie, une autre identique doit rester.</param>
    public QuarantineHandler(IEnumerable<string> zones, string quarantine, IEnumerable<string>? extraProtected = null, ActionKind kind = ActionKind.QuarantineFile)
    {
        Directory.CreateDirectory(quarantine);
        _quarantine = NativeFile.Resolve(quarantine);
        _zones = [.. zones];
        (Kind, _duplicates) = (kind, kind == ActionKind.QuarantineDuplicate);
        _protected = [.. (kind == ActionKind.QuarantineFile ? ProtectedFolders() : []).Concat(extraProtected ?? []).Where(Directory.Exists).Select(ResolveOrKeep)];
    }

    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckZone(request.Target);
        CheckVolume(request.Target, _quarantine);
        using var file = NativeFile.Open(request.Target);
        var info = NativeFile.Read(file);
        if (!_duplicates) return new(Describe(info), info.Size);
        using var kept = OpenCopy(request);
        var copy = NativeFile.Read(kept);
        if (copy.Id == info.Id || copy.Size != info.Size || Online(info) || Online(copy))
            throw new SafetyException(Messages.DuplicateNoCopy);
        return new(Describe(info) + "|" + Describe(copy), info.Size);
    }

    // ponytail: toutes les règles visent le volume du profil ; une quarantaine par volume si une règle en sort un jour.
    internal static void CheckVolume(string path, string quarantine)
    {
        if (!SameVolume(path, quarantine))
            throw new SafetyException(Messages.QuarantineDrive);
        if (new DriveInfo(path[..1]).DriveFormat is not ("NTFS" or "ReFS"))
            throw new SafetyException(Messages.QuarantineFormat);
    }

    /// <summary>La copie gardée, dans les mêmes zones. Ouverte en lecture, personne ne peut la modifier pendant la comparaison.</summary>
    private Microsoft.Win32.SafeHandles.SafeFileHandle OpenCopy(ActionRequest request)
    {
        if (request.Argument is not { } path) throw new SafetyException(Messages.DuplicateNoCopy);
        CheckZone(path);
        return NativeFile.Open(path, read: true);
    }

    /// <summary>Lire un fichier resté en ligne le téléchargerait.</summary>
    private static bool Online(NativeFile.Info info) => (info.Attributes & (FileAttributes.Offline | (FileAttributes)0x440000)) != 0;

    private static bool SameContent(Microsoft.Win32.SafeHandles.SafeFileHandle a, Microsoft.Win32.SafeHandles.SafeFileHandle b)
    {
        var (x, y) = (new byte[1 << 20], new byte[1 << 20]);
        for (long offset = 0; ;)
        {
            var read = RandomAccess.Read(a, x, offset);
            if (read != RandomAccess.Read(b, y, offset) || !x.AsSpan(0, read).SequenceEqual(y.AsSpan(0, read))) return false;
            if (read == 0) return true;
            offset += read;
        }
    }

    public string Prepare(string id, ActionRequest request)
    {
        using var folder = NativeFile.Open(_quarantine, directory: true);
        return Path.Combine(_quarantine, id);
    }

    public void Execute(JournalEntry entry)
    {
        CheckZone(entry.Request.Target);
        CheckBackup(entry);
        // Seul à l'ouvrir : un fichier utilisé ou une bibliothèque chargée par un programme n'est pas déplacé.
        using var file = NativeFile.Open(entry.Request.Target, forChange: true, exclusive: true, read: _duplicates);
        var before = entry.Before.Split('|');
        if (Describe(NativeFile.Read(file)) != string.Join('|', before[..3]))
            throw new SafetyException(Messages.FileChanged);
        // Copie tenue ouverte jusqu'au déplacement : la dernière copie ne peut pas partir, même si deux sélections se croisent.
        using var kept = _duplicates ? OpenCopy(entry.Request) : null;
        if (kept is not null && (Describe(NativeFile.Read(kept)) != string.Join('|', before[3..]) || !SameContent(file, kept)))
            throw new SafetyException(Messages.DuplicateNoCopy);
        using var folder = NativeFile.Open(_quarantine, directory: true);
        NativeFile.Move(file, folder, entry.Id);
    }

    public void Undo(JournalEntry entry)
    {
        var target = entry.Request.Target;
        CheckProtected(target); // la zone a été contrôlée au départ : celle d'un programme désinstallé n'existe plus
        CheckBackup(entry);
        using var file = NativeFile.Open(entry.Backup!, forChange: true);
        if (!SameFile(file, entry)) throw new SafetyException(Messages.BackupChanged);

        using var folder = OpenOrCreate(Path.GetDirectoryName(target)!);
        NativeFile.Move(file, folder, Path.GetFileName(target));
    }

    /// <summary>Recrée un niveau à la fois, le précédent contrôlé et tenu ouvert : il ne peut être ni déplacé ni supprimé.</summary>
    /// <remarks>
    /// Vide, il peut encore devenir une jonction. Le dossier créé serait alors ailleurs, mais resterait vide : « Open » refuse la suite.
    /// Le processus admin ne suit pas une telle jonction : voir <see cref="ElevatedServer.BlockUntrustedJunctions"/>.
    /// </remarks>
    internal static Microsoft.Win32.SafeHandles.SafeFileHandle OpenOrCreate(string path)
    {
        if (!Directory.Exists(path))
        {
            using var above = OpenOrCreate(Path.GetDirectoryName(path)!);
            Directory.CreateDirectory(path);
        }
        return NativeFile.Open(path, directory: true);
    }

    public void Purge(JournalEntry entry)
    {
        CheckBackup(entry);
        using var file = NativeFile.Open(entry.Backup!, forChange: true);
        if (!SameFile(file, entry)) throw new SafetyException(Messages.BackupChanged);
        NativeFile.Destroy(file);
    }

    public ActualState Inspect(JournalEntry entry)
    {
        if (Holds(entry.Backup, entry)) return ActualState.After;
        return Holds(entry.Request.Target, entry) ? ActualState.Before : ActualState.Unknown;
    }

    private static bool Holds(string? path, JournalEntry entry)
    {
        if (path is null || !File.Exists(path)) return false;
        using var file = NativeFile.Open(path);
        return SameFile(file, entry);
    }

    private static bool SameFile(Microsoft.Win32.SafeHandles.SafeFileHandle file, JournalEntry entry) =>
        NativeFile.Read(file).Id == entry.Before.Split('|')[0];

    private static string Describe(NativeFile.Info info) =>
        string.Create(CultureInfo.InvariantCulture, $"{info.Id}|{info.Size}|{info.LastWriteUtc:O}");

    private void CheckBackup(JournalEntry entry)
    {
        if (!string.Equals(entry.Backup, Path.Combine(_quarantine, entry.Id), StringComparison.OrdinalIgnoreCase))
            throw new SafetyException(Messages.BackupPlace);
    }

    private void CheckZone(string path)
    {
        if (!_zones.Any(z => InZone(path, z)))
            throw new SafetyException(string.Format(Messages.OutsideZones, path));
        CheckProtected(path);
        if (Refuse?.Invoke(path) is { } reason) throw new SafetyException(reason);
    }

    private void CheckProtected(string path)
    {
        var inWindows = IsInside(path, Windows) && !CleanableWindows.Any(d => IsInside(path, Path.Combine(Windows, d)));
        if (inWindows || IsInside(path, _quarantine) || _protected.Any(p => IsInside(path, p)))
            throw new SafetyException(string.Format(Messages.ProtectedPlace, path));
    }

    /// <param name="exact">La zone nomme la cible elle-même, et non un dossier qui la contient.</param>
    internal static bool InZone(string path, string zone, bool exact = false)
    {
        var parts = path.Split('\\');
        var expected = zone.TrimEnd('\\').Split('\\');
        return (exact ? parts.Length == expected.Length : parts.Length > expected.Length)
            && expected.Zip(parts).All(p => p.First == "*" || string.Equals(p.First, p.Second, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsInside(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);

    private static bool SameVolume(string a, string b) =>
        char.ToUpperInvariant(a[0]) == char.ToUpperInvariant(b[0]);

    /// <summary>Un dossier protégé illisible reste protégé sous son nom connu.</summary>
    private static string ResolveOrKeep(string folder)
    {
        try { return NativeFile.Resolve(folder); }
        catch (Exception e) when (e is SafetyException or System.ComponentModel.Win32Exception) { return folder; }
    }

    private static IEnumerable<string> ProtectedFolders()
    {
        Environment.SpecialFolder[] folders =
        [
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.CommonDocuments, Environment.SpecialFolder.CommonDesktopDirectory,
        ];
        foreach (var folder in folders)
            if (Environment.GetFolderPath(folder) is { Length: > 0 } path) yield return path;
        yield return Duplicates.Downloads ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        foreach (var name in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } path) yield return path;
    }
}
