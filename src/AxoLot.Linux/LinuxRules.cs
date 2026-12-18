using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Règles de nettoyage livrées pour Linux. Bases : https://specifications.freedesktop.org/basedir-spec/latest/</summary>
public static class LinuxRules
{
    /// <summary>Jamais le dossier personnel lui-même : seulement les caches, et les dossiers propres à snap et Flatpak.</summary>
    private static readonly Dictionary<string, Func<string>> Bases = new()
    {
        ["%CACHE%"] = () => Xdg("XDG_CACHE_HOME", ".cache"),
        ["%CONFIG%"] = () => Xdg("XDG_CONFIG_HOME", ".config"),
        ["%DATA%"] = () => Xdg("XDG_DATA_HOME", ".local/share"),
        ["%SNAP%"] = () => Path.Combine(Home, "snap"),
        ["%FLATPAK%"] = () => Path.Combine(Home, ".var/app"),
    };

    public static IReadOnlyList<CleaningRule> All { get; } = Load();

    public static IEnumerable<string> Zones => All.SelectMany(r => r.Paths).Select(Expand);

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static List<FoundFile> Scan(CleaningRule rule) => CleaningScanner.Scan(rule, rule.Paths.Select(Expand), DateTime.UtcNow);

    internal static CleaningRule[] Parse(Stream json) => CleaningRule.Parse(json, Bases.Keys);

    /// <summary>La norme demande d'ignorer un chemin relatif.</summary>
    internal static string Xdg(string variable, string fallback) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 1 } path && path[0] == '/' ? path.TrimEnd('/') : Path.Combine(Home, fallback);

    /// <summary>Seule la base est résolue : un lien placé plus bas reste refusé par la quarantaine.</summary>
    private static string Expand(string path)
    {
        var bar = path.IndexOf('/');
        return LinuxFile.Resolve(Bases[path[..bar]]()) + path[bar..];
    }

    private static CleaningRule[] Load()
    {
        using var stream = typeof(LinuxRules).Assembly.GetManifestResourceStream("cleaning.json")!;
        return Parse(stream);
    }
}
