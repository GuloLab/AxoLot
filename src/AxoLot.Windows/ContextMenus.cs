using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="Places">Sur quoi elle s'affiche : fichiers, dossiers, lecteurs…</param>
/// <param name="Targets">Valeurs du registre qui la masquent.</param>
/// <param name="Admin">Commune à tous les comptes : la masquer demande les droits admin.</param>
public sealed record ContextEntry(string Title, string File, string[] Places, string[] Targets, bool Hidden, bool Admin)
{
    public IEnumerable<ActionRequest> Set(bool hidden, string description) => Targets.Where(t => ContextMenus.IsHidden(t) != hidden).Select(t => new ActionRequest(
        ActionKind.SetRegistryValue, t, hidden ? JsonSerializer.Serialize(new RegistryData(RegistryValueKind.String, [""])) : null, description, Risk.Low,
        t.StartsWith(ContextMenus.Blocked, StringComparison.Ordinal) ? ContextMenus.HandlerSource : ContextMenus.VerbSource));
}

/// <summary>
/// Entrées ajoutées au clic droit classique par des programmes. Celles de Windows et de Defender ne sont pas proposées.
/// Rien n'est supprimé : une valeur du registre masque l'entrée, la retirer la fait revenir.
/// </summary>
public static partial class ContextMenus
{
    /// <summary>Valeur « ProgrammaticAccessOnly » : la commande reste utilisable par les programmes, mais quitte le menu.</summary>
    public const string VerbSource = "https://learn.microsoft.com/windows/win32/shell/context-menu-handlers";
    /// <summary>Aucune page de Microsoft trouvée pour « Blocked » : effet et retour contrôlés en machine virtuelle.</summary>
    public const string HandlerSource = @"Shell Extensions\Blocked (Windows 11 24H2)";

    internal const string Blocked = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    private const string Hide = "ProgrammaticAccessOnly";

    internal static readonly string[] Classes = ["*", "AllFilesystemObjects", "Directory", @"Directory\Background", "Folder", "Drive"];

    private static readonly string[] Protected =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft"),
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
    ];

    /// <summary>Seules valeurs que ces réglages peuvent écrire.</summary>
    internal static bool IsTarget(string target, string hive) => target.StartsWith(hive + '\\', StringComparison.Ordinal) && Target().IsMatch(target);

    [GeneratedRegex(@"^(HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Shell Extensions\\Blocked\|\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}|HK(CU|LM)\\Software\\Classes\\(\*|AllFilesystemObjects|Directory|Directory\\Background|Folder|Drive)\\shell\\[^\\|]+\|ProgrammaticAccessOnly)\z")]
    private static partial Regex Target();

    internal static bool IsHidden(string target)
    {
        var bar = target.IndexOf('|');
        using var root = RegistryOrphans.Root(target.StartsWith("HKCU", StringComparison.Ordinal) ? "HKCU" : "HKLM64");
        using var key = root.OpenSubKey(target[5..bar]);
        return key?.GetValue(target[(bar + 1)..]) is not null;
    }

    public static List<ContextEntry> Read()
    {
        var found = new List<ContextEntry>();
        foreach (var hive in new[] { "HKCU", "HKLM" })
        {
            using var root = RegistryOrphans.Root(hive == "HKCU" ? hive : "HKLM64");
            foreach (var place in Classes)
            {
                using var verbs = Open(root, $@"Software\Classes\{place}\shell");
                foreach (var name in verbs?.GetSubKeyNames() ?? []) if (Verb(verbs!, hive, place, name) is { } entry) found.Add(entry);
                using var handlers = Open(root, $@"Software\Classes\{place}\shellex\ContextMenuHandlers");
                foreach (var name in handlers?.GetSubKeyNames() ?? []) if (Handler(handlers!, place, name) is { } entry) found.Add(entry);
            }
        }
        // Un même programme s'inscrit souvent à plusieurs endroits : une seule ligne, un seul interrupteur.
        return [.. found.GroupBy(e => (e.Title, e.File, e.Admin)).Select(g => new ContextEntry(g.Key.Title, g.Key.File, [.. g.SelectMany(e => e.Places).Distinct()],
            [.. g.SelectMany(e => e.Targets).Distinct()], g.All(e => e.Hidden), g.Key.Admin)).OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static ContextEntry? Verb(RegistryKey shell, string hive, string place, string name)
    {
        using var verb = Open(shell, name);
        using var command = Open(shell, name + @"\command");
        if (verb is null || name.Contains('|') || command?.GetValue(null) is not string text || StartupPrograms.Executable(text, File.Exists) is not { } file
            || !Path.IsPathFullyQualified(file) || IsWindows(file)) return null;
        var title = Text(verb.GetValue("MUIVerb") as string) ?? Text(verb.GetValue(null) as string) ?? name;
        return new(title, file, [place], [$@"{hive}\Software\Classes\{place}\shell\{name}|{Hide}"], verb.GetValue(Hide) is not null, hive == "HKLM");
    }

    private static ContextEntry? Handler(RegistryKey handlers, string place, string name)
    {
        using var handler = Open(handlers, name);
        if (!Guid.TryParse(handler?.GetValue(null) as string, out var id) && !Guid.TryParse(name, out id)) return null;
        var clsid = id.ToString("B").ToUpperInvariant();
        using var user = Registry.CurrentUser.OpenSubKey($@"Software\Classes\CLSID\{clsid}\InprocServer32");
        using var root = RegistryOrphans.Root("HKLM64");
        using var machine = root.OpenSubKey($@"Software\Classes\CLSID\{clsid}\InprocServer32");
        if ((user ?? machine)?.GetValue(null) is not string { Length: > 0 } dll || dll.Trim('"') is not { } file || !Path.IsPathFullyQualified(file) || IsWindows(file)) return null;
        var target = $"{Blocked}|{clsid}";
        return new(Product(file) ?? name, file, [place], [target], IsHidden(target), Admin: false);
    }

    private static bool IsWindows(string file) => Array.Exists(Protected, f => file.StartsWith(f + '\\', StringComparison.OrdinalIgnoreCase));

    private static string? Product(string file)
    {
        if (!File.Exists(file)) return null;
        var info = FileVersionInfo.GetVersionInfo(file);
        return new[] { info.ProductName, info.FileDescription }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim();
    }

    /// <summary>Texte du menu : direct, ou « @fichier,-numéro » à demander à Windows.</summary>
    private static string? Text(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value[0] == '@')
        {
            var buffer = new char[512];
            if (SHLoadIndirectString(value, buffer, buffer.Length, 0) != 0) return null;
            value = new string(buffer).Split('\0')[0];
        }
        return value.Replace("&", "", StringComparison.Ordinal).Trim() is { Length: > 0 } text ? text : null;
    }

    private static RegistryKey? Open(RegistryKey parent, string path)
    {
        try { return parent.OpenSubKey(path); }
        catch (SecurityException) { return null; }
    }

    [DllImport("shlwapi", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHLoadIndirectString(string source, [Out] char[] text, int length, nint reserved);
}
