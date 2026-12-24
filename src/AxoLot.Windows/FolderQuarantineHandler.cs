using System.Globalization;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>
/// Met un dossier entier en quarantaine par un seul renommage : tout part, ou rien.
/// Windows refuse ce renommage si un programme utilise un seul de ses fichiers.
/// </summary>
/// <param name="zones">Seuls dossiers admis, sous leur chemin réel. « * » remplace un nom. Marker : fichier qui prouve que le dossier est complet.</param>
internal sealed class FolderQuarantineHandler(IEnumerable<(string Path, string? Marker)> zones, string quarantine) : IActionHandler
{
    private readonly (string Path, string? Marker)[] _zones = [.. zones];
    private readonly string _quarantine = NativeFile.Resolve(Directory.CreateDirectory(quarantine).FullName);

    public ActionKind Kind => ActionKind.QuarantineFolder;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckZone(request.Target);
        QuarantineHandler.CheckVolume(request.Target, _quarantine);
        using var folder = NativeFile.Open(request.Target, directory: true);
        var (state, size) = Describe(request.Target, folder);
        return new(state, size);
    }

    public string Prepare(string id, ActionRequest request)
    {
        using var folder = NativeFile.Open(_quarantine, directory: true);
        return Path.Combine(_quarantine, id);
    }

    public void Execute(JournalEntry entry)
    {
        var target = entry.Request.Target;
        CheckZone(target);
        CheckBackup(entry);
        using var folder = NativeFile.Open(target, forChange: true, directory: true);
        if (Describe(target, folder).State != entry.Before) throw new SafetyException(Messages.TargetChanged);
        using var kept = NativeFile.Open(_quarantine, directory: true);
        // Volume et nom libre sont déjà contrôlés : le refus vient d'un fichier utilisé.
        try { NativeFile.Move(folder, kept, entry.Id); }
        catch (SafetyException) { throw new SafetyException(string.Format(Messages.PathInUse, target)); }
    }

    public void Undo(JournalEntry entry)
    {
        var target = entry.Request.Target;
        CheckZone(target);
        CheckBackup(entry);
        if (Directory.Exists(Purging(entry))) throw new SafetyException(Messages.UpdateCachePurged);
        using var folder = NativeFile.Open(entry.Backup!, forChange: true, directory: true);
        if (!SameFolder(folder, entry)) throw new SafetyException(Messages.BackupChanged);
        using var parent = QuarantineHandler.OpenOrCreate(Path.GetDirectoryName(target)!);
        NativeFile.Move(folder, parent, Path.GetFileName(target)); // refusé si l'outil l'a téléchargé à nouveau
    }

    /// <summary>Renommé d'abord : à moitié effacé, il ne peut plus être remis en place, mais la purge peut reprendre.</summary>
    public void Purge(JournalEntry entry)
    {
        CheckBackup(entry);
        var purging = Purging(entry);
        if (!Directory.Exists(purging))
        {
            using var folder = NativeFile.Open(entry.Backup!, forChange: true, directory: true);
            if (!SameFolder(folder, entry)) throw new SafetyException(Messages.BackupChanged);
            using var kept = NativeFile.Open(_quarantine, directory: true);
            NativeFile.Move(folder, kept, Path.GetFileName(purging));
        }
        using (var folder = NativeFile.Open(purging, directory: true))
            if (!SameFolder(folder, entry)) throw new SafetyException(Messages.BackupChanged);
        Delete(purging);
    }

    public ActualState Inspect(JournalEntry entry) =>
        Holds(entry.Backup, entry) || Holds(Purging(entry), entry) ? ActualState.After
        : Holds(entry.Request.Target, entry) ? ActualState.Before : ActualState.Unknown;

    /// <summary>Efface un dossier déjà mis de côté, même ses fichiers en lecture seule. Ne suit pas les liens.</summary>
    internal static void Delete(string folder)
    {
        foreach (var file in CleaningScanner.Files(folder)) File.SetAttributes(file.Path, FileAttributes.Normal);
        Directory.Delete(folder, recursive: true);
    }

    private static string Purging(JournalEntry entry) => entry.Backup + "-purge";

    private static bool Holds(string? path, JournalEntry entry)
    {
        if (!Directory.Exists(path)) return false;
        using var folder = NativeFile.Open(path, directory: true);
        return SameFolder(folder, entry);
    }

    private static bool SameFolder(Microsoft.Win32.SafeHandles.SafeFileHandle folder, JournalEntry entry) =>
        NativeFile.Read(folder).Id == entry.Before.Split('|')[0];

    private static (string State, long Size) Describe(string path, Microsoft.Win32.SafeHandles.SafeFileHandle folder)
    {
        var files = CleaningScanner.Files(path);
        var (size, newest) = (files.Sum(f => f.Size), files.Select(f => f.NewestUtc).DefaultIfEmpty().Max());
        return (string.Create(CultureInfo.InvariantCulture, $"{NativeFile.Read(folder).Id}|{files.Count}|{size}|{newest:O}"), size);
    }

    private void CheckBackup(JournalEntry entry)
    {
        if (!string.Equals(entry.Backup, Path.Combine(_quarantine, entry.Id), StringComparison.OrdinalIgnoreCase))
            throw new SafetyException(Messages.BackupPlace);
    }

    private void CheckZone(string path)
    {
        // À la remise en place, le dossier n'existe plus : son marqueur n'est exigé que s'il est là.
        if (!_zones.Any(z => QuarantineHandler.InZone(path, z.Path, exact: true) && (z.Marker is null || !Directory.Exists(path) || File.Exists(Path.Combine(path, z.Marker)))))
            throw new SafetyException(string.Format(Messages.OutsideZones, path));
    }
}
