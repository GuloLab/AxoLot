using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Règles de nettoyage livrées pour Windows, contrôlées à chaque chargement.</summary>
public static class CleaningRules
{
    /// <summary>Le profil lui-même n'est pas une base : une règle ne peut y nommer que ces dossiers d'outils.</summary>
    private static readonly Dictionary<string, (Environment.SpecialFolder Folder, string Below)> Bases = new()
    {
        ["%LOCALAPPDATA%"] = (Environment.SpecialFolder.LocalApplicationData, ""),
        ["%APPDATA%"] = (Environment.SpecialFolder.ApplicationData, ""),
        ["%NUGET%"] = (Environment.SpecialFolder.UserProfile, @"\.nuget"),
        ["%CARGO%"] = (Environment.SpecialFolder.UserProfile, @"\.cargo"),
    };

    public static IReadOnlyList<CleaningRule> All { get; } = Load();

    /// <summary>Dossiers dont les fichiers partent un par un.</summary>
    public static IEnumerable<string> Zones => All.Where(r => !r.Whole).SelectMany(r => r.Paths).Select(Expand);

    /// <summary>Dossiers qui partent en un seul morceau, avec le fichier qui les dit complets.</summary>
    public static IEnumerable<(string Path, string? Marker)> Folders => All.Where(r => r.Whole).SelectMany(r => r.Paths.Select(p => (Expand(p), r.Marker)));

    public static FoundFiles Scan(CleaningRule rule) => CleaningScanner.Scan(rule, rule.Paths.Select(Expand), DateTime.UtcNow);

    internal static CleaningRule[] Parse(Stream json) => CleaningRule.Parse(json, Bases.Keys);

    /// <summary>Seule la base est résolue : un lien placé plus bas reste refusé par la quarantaine.</summary>
    internal static string Expand(string path)
    {
        var bar = path.IndexOf('\\');
        var (folder, below) = Bases[path[..bar]];
        return NativeFile.Resolve(Environment.GetFolderPath(folder)) + below + path[bar..];
    }

    private static CleaningRule[] Load()
    {
        using var stream = typeof(CleaningRules).Assembly.GetManifestResourceStream("cleaning.json")!;
        return Parse(stream);
    }
}
