using System.Diagnostics;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Paths">Dossiers sous %LOCALAPPDATA% ou %APPDATA%. « * » remplace exactement un nom de dossier.</param>
/// <param name="Exclude">Noms à ignorer directement sous ces dossiers.</param>
/// <param name="MinAgeDays">0 : tout. Sinon, un élément est gardé dès qu'un seul de ses fichiers est plus récent.</param>
/// <param name="Processes">Programmes à fermer avant le nettoyage.</param>
public sealed record CleaningRule(string Id, string Category, string[] Paths, string[] Exclude, int MinAgeDays,
    string[] Processes, Risk Risk, bool Selected, string Source, string License)
{
    private static readonly Dictionary<string, Environment.SpecialFolder> Bases = new()
    {
        ["%LOCALAPPDATA%"] = Environment.SpecialFolder.LocalApplicationData,
        ["%APPDATA%"] = Environment.SpecialFolder.ApplicationData,
    };

    /// <summary>Règles livrées avec AxoLot, contrôlées à chaque chargement.</summary>
    public static IReadOnlyList<CleaningRule> All { get; } = Load();

    public static IEnumerable<string> Zones => All.SelectMany(r => r.Paths).Select(Expand);

    public string[] RunningProcesses() => [.. Processes.Where(name =>
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    })];

    internal static CleaningRule[] Parse(Stream json)
    {
        var rules = JsonSerializer.Deserialize<CleaningRule[]>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter() },
        }) ?? throw new InvalidDataException("Aucune règle.");
        foreach (var rule in rules)
        {
            if (rule.Id.Length == 0 || rule.Category.Length == 0 || rule.License.Length == 0 || rule.MinAgeDays < 0 || rule.Paths.Length == 0
                || !rule.Source.StartsWith("https://", StringComparison.Ordinal))
                throw new InvalidDataException($"Règle incomplète : {rule.Id}");
            foreach (var path in rule.Paths)
            {
                var parts = path.Split('\\');
                // Jamais un profil entier : un nom fixe suit la base, et le dossier visé est toujours nommé.
                if (parts.Length < 2 || !Bases.ContainsKey(parts[0]) || parts[1].Contains('*') || parts[^1].Contains('*')
                    || parts[1..].Any(p => p.Length == 0 || p is "." or ".." || (p != "*" && p.AsSpan().IndexOfAny("*?%:/") >= 0)))
                    throw new InvalidDataException($"Chemin refusé dans la règle {rule.Id} : {path}");
            }
        }
        if (rules.DistinctBy(r => r.Id).Count() != rules.Length) throw new InvalidDataException("Identifiant de règle en double.");
        return rules;
    }

    /// <summary>Seule la base est résolue : un lien placé plus bas reste refusé par la quarantaine.</summary>
    internal static string Expand(string path)
    {
        var bar = path.IndexOf('\\');
        return NativeFile.Resolve(Environment.GetFolderPath(Bases[path[..bar]])) + path[bar..];
    }

    private static CleaningRule[] Load()
    {
        using var stream = typeof(CleaningRule).Assembly.GetManifestResourceStream("cleaning.json")!;
        return Parse(stream);
    }
}

public sealed record FoundFile(string Path, long Size);

/// <summary>Recherche les fichiers visés par une règle, sans rien modifier.</summary>
public static class CleaningScanner
{
    public static List<FoundFile> Scan(CleaningRule rule, CancellationToken cancel = default) =>
        Scan(rule, rule.Paths.Select(CleaningRule.Expand), DateTime.UtcNow, cancel);

    internal static List<FoundFile> Scan(CleaningRule rule, IEnumerable<string> paths, DateTime nowUtc, CancellationToken cancel = default)
    {
        var limit = nowUtc.AddDays(-rule.MinAgeDays);
        var result = new List<FoundFile>();
        foreach (var root in paths.SelectMany(Roots))
        {
            foreach (var item in List(root, recurse: false, cancel))
            {
                if (rule.Exclude.Contains(Path.GetFileName(item.Path), StringComparer.OrdinalIgnoreCase)) continue;
                var files = item.IsDirectory ? List(item.Path, recurse: true, cancel).Where(f => !f.IsDirectory).ToList() : [item];
                // Un seul fichier récent protège tout le dossier : il appartient sans doute à un programme en cours.
                if (rule.MinAgeDays > 0 && files.Any(f => f.NewestUtc > limit)) continue;
                result.AddRange(files.Select(f => new FoundFile(f.Path, f.Size)));
            }
        }
        return result;
    }

    /// <summary>Tous les fichiers d'un dossier, sans suivre les liens.</summary>
    internal static List<FoundFile> Files(string folder) =>
        [.. List(folder, recurse: true, default).Where(i => !i.IsDirectory).Select(i => new FoundFile(i.Path, i.Size))];

    private sealed record Item(string Path, bool IsDirectory, long Size, DateTime NewestUtc);

    /// <summary>Les liens et les fichiers en ligne ne sont ni listés ni suivis.</summary>
    private static IEnumerable<Item> List(string folder, bool recurse, CancellationToken cancel)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        IEnumerable<Item> items = new FileSystemEnumerable<Item>(folder, (ref FileSystemEntry e) =>
        {
            // Un fichier extrait d'une archive garde sa vieille date de modification : sa création compte aussi.
            var newest = e.CreationTimeUtc > e.LastWriteTimeUtc ? e.CreationTimeUtc : e.LastWriteTimeUtc;
            return new(e.ToFullPath(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, newest.UtcDateTime);
        }, options);
        foreach (var item in items)
        {
            cancel.ThrowIfCancellationRequested();
            yield return item;
        }
    }

    private static IEnumerable<string> Roots(string pattern)
    {
        var star = pattern.IndexOf(@"\*\", StringComparison.Ordinal);
        if (star < 0) return IsPlainFolder(pattern) ? [pattern] : [];
        var parent = pattern[..star];
        return IsPlainFolder(parent)
            ? Directory.EnumerateDirectories(parent, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .SelectMany(d => Roots(d + pattern[(star + 2)..]))
            : [];
    }

    private static bool IsPlainFolder(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }
}
