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

    /// <param name="zones">Seuls dossiers où un fichier peut être pris, sous leur chemin réel. « * » remplace un nom de dossier.</param>
    public QuarantineHandler(IEnumerable<string> zones, string quarantine, IEnumerable<string>? extraProtected = null)
    {
        Directory.CreateDirectory(quarantine);
        _quarantine = NativeFile.Resolve(quarantine);
        _zones = [.. zones];
        _protected = [.. ProtectedFolders().Concat(extraProtected ?? []).Where(Directory.Exists).Select(ResolveOrKeep)];
    }

    public ActionKind Kind => ActionKind.QuarantineFile;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckZone(request.Target);
        // ponytail: toutes les règles visent le volume du profil ; une quarantaine par volume si une règle en sort un jour.
        if (!SameVolume(request.Target, _quarantine))
            throw new SafetyException("Ce lecteur n'est pas encore pris en charge par la quarantaine.");
        if (new DriveInfo(request.Target[..1]).DriveFormat is not ("NTFS" or "ReFS"))
            throw new SafetyException("Quarantaine impossible : le format de ce lecteur ne permet pas d'identifier les fichiers.");
        using var file = NativeFile.Open(request.Target);
        var info = NativeFile.Read(file);
        return new(Describe(info), info.Size);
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
        using var file = NativeFile.Open(entry.Request.Target, forChange: true, exclusive: true);
        if (Describe(NativeFile.Read(file)) != entry.Before)
            throw new SafetyException("Le fichier a changé depuis l'analyse.");
        using var folder = NativeFile.Open(_quarantine, directory: true);
        NativeFile.Move(file, folder, entry.Id);
    }

    public void Undo(JournalEntry entry)
    {
        var target = entry.Request.Target;
        CheckProtected(target); // la zone a été contrôlée au départ : celle d'un programme désinstallé n'existe plus
        CheckBackup(entry);
        using var file = NativeFile.Open(entry.Backup!, forChange: true);
        if (!SameFile(file, entry)) throw new SafetyException("La sauvegarde n'est plus celle d'origine.");

        var parent = Path.GetDirectoryName(target)!;
        var existing = parent;
        while (!Directory.Exists(existing)) existing = Path.GetDirectoryName(existing)!;
        if (existing != parent)
        {
            using var ancestor = NativeFile.Open(existing, directory: true); // contrôlé avant de recréer quoi que ce soit
            Directory.CreateDirectory(parent);
        }
        using var folder = NativeFile.Open(parent, directory: true);
        NativeFile.Move(file, folder, Path.GetFileName(target));
    }

    public void Purge(JournalEntry entry)
    {
        CheckBackup(entry);
        using var file = NativeFile.Open(entry.Backup!, forChange: true);
        if (!SameFile(file, entry)) throw new SafetyException("La sauvegarde n'est plus celle d'origine.");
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
            throw new SafetyException("Emplacement de sauvegarde inattendu.");
    }

    private void CheckZone(string path)
    {
        if (!_zones.Any(z => InZone(path, z)))
            throw new SafetyException($"Hors des zones autorisées : {path}");
        CheckProtected(path);
    }

    private void CheckProtected(string path)
    {
        var inWindows = IsInside(path, Windows) && !CleanableWindows.Any(d => IsInside(path, Path.Combine(Windows, d)));
        if (inWindows || IsInside(path, _quarantine) || _protected.Any(p => IsInside(path, p)))
            throw new SafetyException($"Emplacement protégé : {path}");
    }

    private static bool InZone(string path, string zone)
    {
        var parts = path.Split('\\');
        var expected = zone.TrimEnd('\\').Split('\\');
        return parts.Length > expected.Length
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
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        foreach (var name in new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" })
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } path) yield return path;
    }
}
