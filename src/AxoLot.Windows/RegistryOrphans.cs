using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

public enum OrphanKind { AppPath, OpenWith, Startup, Uninstall, SharedDll }

/// <param name="Target">« HKCU\chemin » pour une clé entière, ou « HKLM64\chemin|nom » pour une seule valeur.</param>
/// <param name="File">Fichier que l'entrée désigne et qui n'existe plus.</param>
public sealed record RegistryOrphan(OrphanKind Kind, string Target, string Name, string File, string Source)
{
    /// <summary>Les entrées communes à tous les comptes demandent les droits admin.</summary>
    public bool Admin => !Target.StartsWith(@"HKCU\", StringComparison.Ordinal);
}

/// <summary>
/// Entrées du registre qui désignent un fichier disparu, dans cinq emplacements documentés par Microsoft. Rien d'autre n'est lu.
/// Au moindre doute (disque absent, lien, accès refusé, commande ambiguë), l'entrée n'est pas proposée.
/// </summary>
public static class RegistryOrphans
{
    private const string AppRegistration = "https://learn.microsoft.com/windows/win32/shell/app-registration";

    /// <param name="Path">Sous « Software ».</param>
    /// <param name="Values">Vrai si chaque valeur est une entrée, faux si c'est chaque sous-clé.</param>
    internal sealed record Place(OrphanKind Kind, string Hive, string Path, bool Values, string Source);

    private static readonly Place[] Places =
    [
        .. In(OrphanKind.AppPath, @"Microsoft\Windows\CurrentVersion\App Paths", false, AppRegistration, "HKCU", "HKLM64"),
        .. In(OrphanKind.OpenWith, @"Classes\Applications", false, AppRegistration, "HKCU", "HKLM64"),
        .. In(OrphanKind.Startup, @"Microsoft\Windows\CurrentVersion\Run", true, "https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys", "HKCU", "HKLM64", "HKLM32"),
        .. In(OrphanKind.Uninstall, @"Microsoft\Windows\CurrentVersion\Uninstall", false, InstalledProgram.Source, "HKCU", "HKLM64", "HKLM32"),
        .. In(OrphanKind.SharedDll, @"Microsoft\Windows\CurrentVersion\SharedDLLs", true, "https://learn.microsoft.com/windows/win32/msi/component-table", "HKLM64", "HKLM32"),
    ];

    private static IEnumerable<Place> In(OrphanKind kind, string path, bool values, string source, params string[] hives) =>
        hives.Select(h => new Place(kind, h, path, values, source));

    public static List<RegistryOrphan> Find() => Find("Software");

    /// <param name="software">« Software », ou une clé factice pour les tests.</param>
    internal static List<RegistryOrphan> Find(string software)
    {
        var found = new List<RegistryOrphan>();
        foreach (var place in Places)
        {
            using var root = Root(place.Hive);
            using var key = root.OpenSubKey($@"{software}\{place.Path}");
            foreach (var name in (place.Values ? key?.GetValueNames() : key?.GetSubKeyNames()) ?? [])
            {
                try
                {
                    if (Missing(place, key!, name) is { } file) found.Add(new(place.Kind, Start(place, software) + name, Title(place, key!, name), file, place.Source));
                }
                catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { } // illisible : non proposée
            }
        }
        return found;
    }

    private static string Start(Place place, string software) => $@"{place.Hive}\{software}\{place.Path}" + (place.Values ? "|" : @"\");

    /// <summary>Découpe une cible, ou la refuse si elle n'est pas une entrée directe d'un des cinq emplacements.</summary>
    internal static (Place Place, string Path, string Name) Parse(string target, string software)
    {
        foreach (var place in Places)
        {
            var start = Start(place, software);
            if (!target.StartsWith(start, StringComparison.OrdinalIgnoreCase)) continue;
            var name = target[start.Length..];
            if (name.Length == 0 || (!place.Values && name.Contains('\\'))) break;
            return (place, $@"{software}\{place.Path}", name);
        }
        throw new SafetyException(string.Format(Messages.KeyForbidden, target));
    }

    internal static bool IsOrphan(string target, string software)
    {
        var (place, path, name) = Parse(target, software);
        using var root = Root(place.Hive);
        using var key = root.OpenSubKey(path);
        return key is not null && Missing(place, key, name) is not null;
    }

    internal static RegistryKey Root(string hive) => hive switch
    {
        "HKCU" => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
        "HKLM64" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        _ => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32),
    };

    private static string Title(Place place, RegistryKey key, string name)
    {
        if (place.Kind == OrphanKind.SharedDll) return Path.GetFileName(name);
        if (place.Kind != OrphanKind.Uninstall) return name;
        using var entry = key.OpenSubKey(name);
        return entry?.GetValue("DisplayName") is string { Length: > 0 } title ? title : name;
    }

    /// <returns>Le fichier disparu, ou null si l'entrée sert encore ou si un doute existe.</returns>
    private static string? Missing(Place place, RegistryKey key, string name)
    {
        if (place.Kind == OrphanKind.SharedDll) return IsGone(name) ? name : null;
        if (place.Kind == OrphanKind.Startup) return name.Length == 0 ? null : Program(key.GetValue(name));
        using var entry = key.OpenSubKey(name);
        if (entry is null) return null;
        if (place.Kind == OrphanKind.AppPath) return Program(entry.GetValue(null));
        if (place.Kind == OrphanKind.OpenWith)
        {
            // Une seule commande encore valable suffit à garder l'entrée.
            using var shell = entry.OpenSubKey("shell");
            var files = (shell?.GetSubKeyNames() ?? []).Select(verb =>
            {
                using var command = shell!.OpenSubKey(verb + @"\command");
                return Program(command?.GetValue(null));
            }).ToList();
            return files.Count > 0 && files.TrueForAll(f => f is not null) ? files[0] : null;
        }
        // Windows Installer tient son propre inventaire : ses entrées ne se retirent qu'avec lui.
        if (entry.GetValue("WindowsInstaller") is 1 || entry.GetValue("SystemComponent") is 1 || entry.GetValue("ParentKeyName") is not null) return null;
        var folder = (entry.GetValue("InstallLocation") as string)?.Trim().Trim('"').TrimEnd('\\');
        return string.IsNullOrEmpty(folder) || IsGone(folder) ? Program(entry.GetValue("UninstallString")) : null;
    }

    private static string? Program(object? command) =>
        command is string { Length: > 0 } text && StartupPrograms.Executable(text, File.Exists) is { } file && IsGone(file) ? file : null;

    /// <summary>Vrai seulement si Windows répond « introuvable » sur un disque interne présent, sans lien sur le chemin.</summary>
    internal static bool IsGone(string path)
    {
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' || path.AsSpan(2).IndexOfAny(":*?\"<>|%/~") >= 0) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        // Windows gère ces dossiers lui-même, et y redirige les programmes 32 bits.
        if (full.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + '\\', StringComparison.OrdinalIgnoreCase)
            || full.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return false;
        var drive = new DriveInfo(full[..1]);
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady || Look(full) is not { Exists: false }) return false;
        // Un dossier qui est un lien peut mener à un disque débranché.
        for (var folder = Path.GetDirectoryName(full); folder is { Length: > 3 }; folder = Path.GetDirectoryName(folder))
            if (Look(folder) is not { } found || found.IsLink) return false;
        return true;
    }

    /// <returns>Null si Windows refuse de répondre.</returns>
    private static (bool Exists, bool IsLink)? Look(string path)
    {
        try { return (true, File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return (false, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>Retire une entrée orpheline. Son contenu complet est dans le journal : l'annulation la recrée à l'identique.</summary>
/// <param name="admin">Le moteur de l'utilisateur ne touche qu'à HKCU, le moteur élevé qu'à HKLM.</param>
internal sealed class RegistryEntryHandler(bool admin, string software = "Software") : IActionHandler
{
    private const int MaxKeys = 200; // une entrée normale en a moins de dix

    internal sealed record Node(Dictionary<string, RegistryData> Values, Dictionary<string, Node> Keys);

    public ActionKind Kind => ActionKind.RemoveRegistryEntry;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        CheckHive(request.Target);
        if (!RegistryOrphans.IsOrphan(request.Target, software)) throw new SafetyException(Messages.OrphanUsed);
        return new(Read(request.Target) ?? throw new SafetyException(Messages.OrphanUsed), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null; // l'état exact est dans le journal

    public void Execute(JournalEntry entry)
    {
        CheckHive(entry.Request.Target);
        if (!RegistryOrphans.IsOrphan(entry.Request.Target, software) || Read(entry.Request.Target) != entry.Before) throw new SafetyException(Messages.TargetChanged);
        var (place, path, name) = RegistryOrphans.Parse(entry.Request.Target, software);
        using var root = RegistryOrphans.Root(place.Hive);
        using var key = root.OpenSubKey(path, writable: true) ?? throw new SafetyException(Messages.TargetChanged);
        if (place.Values) key.DeleteValue(name);
        else key.DeleteSubKeyTree(name);
    }

    public void Undo(JournalEntry entry)
    {
        CheckHive(entry.Request.Target);
        // Programme réinstallé depuis : l'entrée actuelle est la bonne.
        if (Inspect(entry) != ActualState.After) throw new SafetyException(Messages.ValueChanged);
        var (place, path, name) = RegistryOrphans.Parse(entry.Request.Target, software);
        using var root = RegistryOrphans.Root(place.Hive);
        using var key = root.CreateSubKey(path);
        if (!place.Values)
        {
            Write(key, name, JsonSerializer.Deserialize(entry.Before, WindowsJson.Default.Node)!);
            return;
        }
        var value = JsonSerializer.Deserialize(entry.Before, WindowsJson.Default.RegistryData)!;
        key.SetValue(name, RegistryHandler.ToRaw(value), value.Kind);
    }

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var now = Read(entry.Request.Target);
        return now is null ? ActualState.After : now == entry.Before ? ActualState.Before : ActualState.Unknown;
    }

    private void CheckHive(string target)
    {
        if (target.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) == admin) throw new SafetyException(string.Format(Messages.KeyForbidden, target));
    }

    /// <summary>Contenu de l'entrée sous une forme comparable, ou null si elle n'existe pas.</summary>
    private string? Read(string target)
    {
        var (place, path, name) = RegistryOrphans.Parse(target, software);
        using var root = RegistryOrphans.Root(place.Hive);
        using var key = root.OpenSubKey(path);
        if (place.Values) return key is not null && Value(key, name) is { } value ? value.ToJson() : null;
        using var entry = key?.OpenSubKey(name);
        var count = 0;
        return entry is null ? null : JsonSerializer.Serialize(Read(entry, ref count), WindowsJson.Default.Node);
    }

    private static RegistryData? Value(RegistryKey key, string name) =>
        key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value ? RegistryHandler.FromRaw(key.GetValueKind(name), value) : null;

    private static Node Read(RegistryKey key, ref int count)
    {
        // Des droits particuliers ne reviendraient pas avec l'annulation.
        if (++count > MaxKeys || key.GetAccessControl(AccessControlSections.Access).GetAccessRules(true, false, typeof(SecurityIdentifier)).Count > 0)
            throw new SafetyException(Messages.OrphanComplex);
        var node = new Node([], []);
        foreach (var name in key.GetValueNames().Order(StringComparer.Ordinal)) node.Values.Add(name, Value(key, name) ?? throw new SafetyException(Messages.TargetChanged));
        foreach (var name in key.GetSubKeyNames().Order(StringComparer.Ordinal))
        {
            using var child = key.OpenSubKey(name) ?? throw new SafetyException(Messages.TargetChanged);
            node.Keys.Add(name, Read(child, ref count));
        }
        return node;
    }

    private static void Write(RegistryKey parent, string name, Node node)
    {
        using var key = parent.CreateSubKey(name);
        foreach (var (value, data) in node.Values) key.SetValue(value, RegistryHandler.ToRaw(data), data.Kind);
        foreach (var (child, content) in node.Keys) Write(key, child, content);
    }
}
