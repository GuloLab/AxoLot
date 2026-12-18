using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Règles de nettoyage livrées pour Windows, contrôlées à chaque chargement.</summary>
public static class CleaningRules
{
    private static readonly Dictionary<string, Environment.SpecialFolder> Bases = new()
    {
        ["%LOCALAPPDATA%"] = Environment.SpecialFolder.LocalApplicationData,
        ["%APPDATA%"] = Environment.SpecialFolder.ApplicationData,
    };

    public static IReadOnlyList<CleaningRule> All { get; } = Load();

    public static IEnumerable<string> Zones => All.SelectMany(r => r.Paths).Select(Expand);

    public static List<FoundFile> Scan(CleaningRule rule) => CleaningScanner.Scan(rule, rule.Paths.Select(Expand), DateTime.UtcNow);

    internal static CleaningRule[] Parse(Stream json) => CleaningRule.Parse(json, Bases.Keys);

    /// <summary>Seule la base est résolue : un lien placé plus bas reste refusé par la quarantaine.</summary>
    internal static string Expand(string path)
    {
        var bar = path.IndexOf('\\');
        return NativeFile.Resolve(Environment.GetFolderPath(Bases[path[..bar]])) + path[bar..];
    }

    private static CleaningRule[] Load()
    {
        using var stream = typeof(CleaningRules).Assembly.GetManifestResourceStream("cleaning.json")!;
        return Parse(stream);
    }
}
