using System.Globalization;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Linux;

/// <summary>Met un fichier de l'utilisateur en quarantaine par simple renommage sur le même volume.</summary>
internal sealed class LinuxQuarantine : IActionHandler
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly string[] _zones;
    private readonly string _quarantine;

    /// <param name="zones">Seuls dossiers où un fichier peut être pris, sous leur chemin réel. « * » remplace un nom de dossier.</param>
    public LinuxQuarantine(IEnumerable<string> zones, string quarantine)
    {
        Directory.CreateDirectory(quarantine, Private);
        _quarantine = LinuxFile.Resolve(quarantine);
        _zones = [.. zones];
    }

    public ActionKind Kind => ActionKind.QuarantineFile;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckZone(request.Target);
        using var folder = LinuxFile.OpenFolder(Path.GetDirectoryName(request.Target)!);
        using var file = LinuxFile.OpenFile(folder, Path.GetFileName(request.Target));
        using var quarantine = LinuxFile.OpenFolder(_quarantine);
        var info = LinuxFile.Read(file);
        if (!info.IsFile) throw new SafetyException(string.Format(Messages.PathNotFile, request.Target));
        if (info.Owner != LinuxFile.geteuid()) throw new SafetyException(string.Format(Messages.PathDenied, request.Target));
        if (info.Volume != LinuxFile.Read(quarantine).Volume) throw new SafetyException(Messages.QuarantineDrive);
        return new(Describe(info), info.Size);
    }

    public string Prepare(string id, ActionRequest request)
    {
        using var folder = LinuxFile.OpenFolder(_quarantine);
        return Path.Combine(_quarantine, id);
    }

    public void Execute(JournalEntry entry)
    {
        CheckZone(entry.Request.Target);
        CheckBackup(entry);
        var name = Path.GetFileName(entry.Request.Target);
        using var folder = LinuxFile.OpenFolder(Path.GetDirectoryName(entry.Request.Target)!);
        using var file = LinuxFile.OpenFile(folder, name);
        LinuxFile.Claim(file, entry.Request.Target);
        if (Describe(LinuxFile.Read(file)) != entry.Before) throw new SafetyException(Messages.FileChanged);
        using var quarantine = LinuxFile.OpenFolder(_quarantine);
        LinuxFile.Move(file, folder, name, quarantine, entry.Id);
    }

    public void Undo(JournalEntry entry)
    {
        CheckBackup(entry);
        using var quarantine = LinuxFile.OpenFolder(_quarantine);
        using var file = OpenBackup(quarantine, entry);
        using var folder = OpenOrCreate(Path.GetDirectoryName(entry.Request.Target)!);
        LinuxFile.Move(file, quarantine, entry.Id, folder, Path.GetFileName(entry.Request.Target));
    }

    public void Purge(JournalEntry entry)
    {
        CheckBackup(entry);
        using var quarantine = LinuxFile.OpenFolder(_quarantine);
        using var file = OpenBackup(quarantine, entry);
        LinuxFile.Delete(quarantine, entry.Id);
    }

    public ActualState Inspect(JournalEntry entry)
    {
        if (Holds(entry.Backup, entry)) return ActualState.After;
        return Holds(entry.Request.Target, entry) ? ActualState.Before : ActualState.Unknown;
    }

    /// <summary>Recrée un niveau à la fois, le précédent contrôlé : aucun ne peut passer par un lien.</summary>
    private static SafeFileHandle OpenOrCreate(string path)
    {
        if (!Directory.Exists(path))
        {
            using var above = OpenOrCreate(Path.GetDirectoryName(path)!);
            Directory.CreateDirectory(path, Private);
        }
        return LinuxFile.OpenFolder(path);
    }

    private static SafeFileHandle OpenBackup(SafeFileHandle quarantine, JournalEntry entry)
    {
        var file = LinuxFile.OpenFile(quarantine, entry.Id);
        if (SameFile(file, entry)) return file;
        file.Dispose();
        throw new SafetyException(Messages.BackupChanged);
    }

    private static bool Holds(string? path, JournalEntry entry)
    {
        if (path is null || !File.Exists(path)) return false;
        using var folder = LinuxFile.OpenFolder(Path.GetDirectoryName(path)!);
        using var file = LinuxFile.OpenFile(folder, Path.GetFileName(path));
        return SameFile(file, entry);
    }

    private static bool SameFile(SafeFileHandle file, JournalEntry entry) => LinuxFile.Read(file).Id == entry.Before.Split('|')[0];

    private static string Describe(LinuxFile.Info info) => string.Create(CultureInfo.InvariantCulture, $"{info.Id}|{info.Size}|{info.LastWriteUtc:O}");

    private void CheckBackup(JournalEntry entry)
    {
        if (entry.Backup != Path.Combine(_quarantine, entry.Id)) throw new SafetyException(Messages.BackupPlace);
    }

    private void CheckZone(string path)
    {
        var parts = path.Split('/');
        if (parts.Contains("..") || !_zones.Any(zone => InZone(parts, zone.Split('/')))) throw new SafetyException(string.Format(Messages.OutsideZones, path));
        if (path.StartsWith(_quarantine + "/", StringComparison.Ordinal)) throw new SafetyException(string.Format(Messages.ProtectedPlace, path));
    }

    private static bool InZone(string[] parts, string[] zone) => parts.Length > zone.Length && zone.Zip(parts).All(p => p.First == "*" || p.First == p.Second);
}
