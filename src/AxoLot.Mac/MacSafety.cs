using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>Moteur de sécurité prêt à l'emploi sous macOS. Aucune action n'y demande de droits admin : il n'y a pas de processus élevé.</summary>
public static class MacSafety
{
    private static readonly SimulationSwitch Switch = new(MacPulse.UserData);

    public static CarePlatform Platform { get; } = new(Switch, CreateUserEngine,
        requests => SafetyEngine.Preview(new Dictionary<ActionKind, IActionHandler>(), requests), () => null, (_, _) => NoAdmin(), _ => NoAdmin(), _ => NoAdmin(),
        MacRules.All, MacRules.Scan, LaunchAgents.Current.Read, LaunchAgents.Toggle);

    private static SafetyEngine CreateUserEngine()
    {
        MacPulse.UseSqlite();
        return new(MacPulse.UserData, [new UnixQuarantine<MacFile>(MacRules.Zones, Path.Combine(MacPulse.UserData, "quarantine")), new LaunchAgentHandler(LaunchAgents.Current)])
        {
            Simulated = () => Switch.On,
        };
    }

    private static Task<IReadOnlyList<JournalEntry>> NoAdmin() => Task.FromException<IReadOnlyList<JournalEntry>>(new SafetyException(Messages.ActionForbidden));
}

/// <summary>
/// Règles de nettoyage livrées pour macOS. Bases : https://developer.apple.com/library/archive/documentation/FileManagement/Conceptual/FileSystemProgrammingGuide/FileSystemOverview/FileSystemOverview.html
/// Ni Safari ni les applications isolées (Containers) : macOS protège leurs dossiers.
/// </summary>
public static class MacRules
{
    private static readonly Dictionary<string, string> Bases = new() { ["%CACHE%"] = "Library/Caches", ["%SUPPORT%"] = "Library/Application Support", ["%LOGS%"] = "Library/Logs" };

    public static IReadOnlyList<CleaningRule> All { get; } = Load();

    public static IEnumerable<string> Zones => All.SelectMany(r => r.Paths).Select(Expand);

    public static List<FoundFile> Scan(CleaningRule rule) => CleaningScanner.Scan(rule, rule.Paths.Select(Expand), DateTime.UtcNow);

    internal static CleaningRule[] Parse(Stream json) => CleaningRule.Parse(json, Bases.Keys);

    /// <summary>Seule la base est résolue : un lien placé plus bas reste refusé par la quarantaine.</summary>
    private static string Expand(string path)
    {
        var bar = path.IndexOf('/');
        return MacFile.Resolve(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Bases[path[..bar]])) + path[bar..];
    }

    private static CleaningRule[] Load()
    {
        using var stream = typeof(MacRules).Assembly.GetManifestResourceStream("cleaning.json")!;
        return Parse(stream);
    }
}
