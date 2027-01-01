using System.Diagnostics;
using System.IO.Enumeration;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AxoLot.Core;

/// <param name="Paths">Dossiers sous une base connue du système, comme %LOCALAPPDATA% ou %CACHE%. « * » remplace exactement un nom de dossier.</param>
/// <param name="Exclude">Noms à ignorer directement sous ces dossiers.</param>
/// <param name="MinAgeDays">0 : tout. Sinon, un élément est gardé dès qu'un seul de ses fichiers est plus récent.</param>
/// <param name="Processes">Programmes à fermer avant le nettoyage.</param>
/// <param name="Whole">Chaque dossier part ou reste en un seul morceau : à moitié vide, il tromperait l'outil qui s'en sert.</param>
/// <param name="Marker">Fichier que l'outil écrit en dernier. Sans lui, le dossier est inconnu ou en cours d'écriture : il n'est pas proposé.</param>
public sealed record CleaningRule(string Id, string Category, string[] Paths, string[] Exclude, int MinAgeDays,
    string[] Processes, Risk Risk, bool Selected, string Source, string License, bool Whole = false, string? Marker = null)
{
    public string[] RunningProcesses() => [.. Processes.Where(name =>
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    })];

    /// <param name="bases">Seuls débuts de chemin admis.</param>
    internal static CleaningRule[] Parse(Stream json, IEnumerable<string> bases)
    {
        var rules = JsonSerializer.Deserialize(json, RulesJson.Default.CleaningRuleArray) ?? throw new InvalidDataException("Aucune règle.");
        foreach (var rule in rules)
        {
            if (rule.Id.Length == 0 || rule.Category.Length == 0 || rule.License.Length == 0 || rule.MinAgeDays < 0 || rule.Paths.Length == 0
                || !rule.Source.StartsWith("https://", StringComparison.Ordinal))
                throw new InvalidDataException($"Règle incomplète : {rule.Id}");
            // Un dossier entier n'est jamais coché d'avance ni supprimé sans quarantaine. Âge et exclusions n'y sont pas gérés.
            if (rule.Whole ? rule.Risk == Risk.Low || rule.Selected || rule.MinAgeDays > 0 || rule.Exclude.Length > 0 : rule.Marker is not null)
                throw new InvalidDataException($"Règle de dossier entier refusée : {rule.Id}");
            foreach (var path in rule.Paths)
            {
                var parts = path.Split(Path.DirectorySeparatorChar);
                // Jamais un profil entier : un nom fixe suit la base, et le dossier visé est toujours nommé.
                if (parts.Length < 2 || !bases.Contains(parts[0]) || parts[1].Contains('*') || (parts[^1].Contains('*') && rule.Marker is null)
                    || parts[1..].Any(p => p.Length == 0 || p is "." or ".." || (p != "*" && p.AsSpan().IndexOfAny("*?%:/\\") >= 0)))
                    throw new InvalidDataException($"Chemin refusé dans la règle {rule.Id} : {path}");
            }
        }
        if (rules.DistinctBy(r => r.Id).Count() != rules.Length) throw new InvalidDataException("Identifiant de règle en double.");
        return rules;
    }
}

/// <summary>Lecture écrite à la compilation : sans elle, Native AOT ne lit pas le JSON.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, UseStringEnumConverter = true)]
[JsonSerializable(typeof(CleaningRule[]))]
internal sealed partial class RulesJson : JsonSerializerContext;

/// <param name="Path">Un fichier, ou un dossier entier selon la règle.</param>
/// <param name="NewestUtc">Création ou modification la plus récente, si l'analyse l'a lue.</param>
public sealed record FoundFile(string Path, long Size, DateTime NewestUtc = default);

public sealed class FoundFiles : List<FoundFile>
{
    /// <summary>Taille laissée de côté parce qu'un fichier du même dossier est trop récent.</summary>
    public long Recent { get; internal set; }
}

/// <summary>Recherche les fichiers visés par une règle, sans rien modifier.</summary>
public static class CleaningScanner
{
    public static FoundFiles Scan(CleaningRule rule, IEnumerable<string> paths, DateTime nowUtc, CancellationToken cancel = default)
    {
        var limit = nowUtc.AddDays(-rule.MinAgeDays);
        var result = new FoundFiles();
        if (rule.Whole)
        {
            // Le séparateur final fait aussi développer un « * » en dernière place.
            foreach (var folder in paths.SelectMany(p => Roots(p + Path.DirectorySeparatorChar)).Select(Path.TrimEndingDirectorySeparator))
            {
                cancel.ThrowIfCancellationRequested();
                if (rule.Marker is { } marker && !File.Exists(Path.Combine(folder, marker))) continue;
                if (Files(folder, mayVanish: true) is { Count: > 0 } files) result.Add(new(folder, files.Sum(f => f.Size), files.Max(f => f.NewestUtc)));
            }
            return result;
        }
        foreach (var root in paths.SelectMany(Roots))
        {
            foreach (var item in List(root, recurse: false, mayVanish: true, cancel))
            {
                if (rule.Exclude.Contains(Path.GetFileName(item.Path), StringComparer.OrdinalIgnoreCase)) continue;
                var files = item.IsDirectory ? List(item.Path, recurse: true, mayVanish: true, cancel).Where(f => !f.IsDirectory).ToList() : [item];
                // Un seul fichier récent protège tout le dossier : il appartient sans doute à un programme en cours.
                if (rule.MinAgeDays > 0 && files.Any(f => f.NewestUtc > limit)) result.Recent += files.Sum(f => f.Size);
                else result.AddRange(files.Select(f => new FoundFile(f.Path, f.Size, f.NewestUtc)));
            }
        }
        return result;
    }

    /// <summary>Un fichier extrait d'une archive, ou copié, garde sa vieille date de modification : sa création compte aussi.</summary>
    public static DateTime Newest(ref FileSystemEntry e) => (e.CreationTimeUtc > e.LastWriteTimeUtc ? e.CreationTimeUtc : e.LastWriteTimeUtc).UtcDateTime;

    /// <summary>Tous les fichiers d'un dossier, sans suivre les liens.</summary>
    /// <param name="mayVanish">Pour une analyse : un dossier effacé entre-temps est vide. Sinon, c'est une erreur.</param>
    public static List<FoundFile> Files(string folder, bool mayVanish = false) =>
        [.. List(folder, recurse: true, mayVanish, default).Where(i => !i.IsDirectory).Select(i => new FoundFile(i.Path, i.Size, i.NewestUtc))];

    private sealed record Item(string Path, bool IsDirectory, long Size, DateTime NewestUtc);

    /// <summary>Les liens et les fichiers en ligne ne sont ni listés ni suivis.</summary>
    private static IEnumerable<Item> List(string folder, bool recurse, bool mayVanish, CancellationToken cancel)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        IEnumerable<Item> items;
        try
        {
            items = new FileSystemEnumerable<Item>(folder, (ref FileSystemEntry e) =>
            {
                return new(e.ToFullPath(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, Newest(ref e));
            }, options);
        }
        catch (DirectoryNotFoundException) when (mayVanish) { yield break; }
        foreach (var item in items)
        {
            cancel.ThrowIfCancellationRequested();
            yield return item;
        }
    }

    private static IEnumerable<string> Roots(string pattern)
    {
        var star = pattern.IndexOf($"{Path.DirectorySeparatorChar}*{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
        if (star < 0) return IsPlainFolder(pattern) ? [pattern] : [];
        var parent = pattern[..star];
        return IsPlainFolder(parent)
            ? List(parent, recurse: false, mayVanish: true, default).Where(i => i.IsDirectory).SelectMany(i => Roots(i.Path + pattern[(star + 2)..]))
            : [];
    }

    private static bool IsPlainFolder(string path)
    {
        var info = new DirectoryInfo(path);
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }
}
