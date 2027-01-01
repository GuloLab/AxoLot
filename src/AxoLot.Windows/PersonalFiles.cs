using System.ComponentModel;
using System.Text.Json;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Sources personnelles du nettoyage : les téléchargements anciens, puis chaque dossier ajouté par l'utilisateur.</summary>
public static class PersonalFiles
{
    public static List<PersonalSource> Read() =>
    [
        new(null, OldDownloads.Days, OldDownloads.Find()),
        .. CustomFolders.Read().Select(f => new PersonalSource(f.Path, f.Days, [.. CustomFolders.Scan(f).Select(x => new OldItem(x.Path, false, [x], x.NewestUtc.ToLocalTime()))])),
    ];
}

/// <summary>Contenu ancien du dossier Téléchargements, en lecture seule.</summary>
public static class OldDownloads
{
    public const int Days = 30;

    public static List<OldItem> Find() => Duplicates.Downloads is { } folder ? Find(folder, DateTime.UtcNow.AddDays(-Days)) : [];

    /// <summary>Un dossier n'est ancien que si tous ses fichiers le sont.</summary>
    internal static List<OldItem> Find(string folder, DateTime limitUtc)
    {
        var found = new List<OldItem>();
        foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = Duplicates.Skipped, IgnoreInaccessible = true }))
        {
            List<FoundFile> files = item is FileInfo single ? [new(single.FullName, single.Length)] : CleaningScanner.Files(item.FullName, mayVanish: true);
            if (files.Count == 0) continue; // dossier vide : un autre écran s'en charge
            var date = files.Select(f => new FileInfo(f.Path)).Max(f => f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc);
            if (date < limitUtc) found.Add(new(item.FullName, item is DirectoryInfo, files, date.ToLocalTime()));
        }
        return [.. found.OrderByDescending(i => i.Size)];
    }
}

/// <param name="Days">Âge minimal d'un élément, en jours. 0 : tout.</param>
public sealed record CustomFolder(string Path, int Days);

/// <summary>Dossiers de cache ajoutés par l'utilisateur. La liste est contrôlée à chaque lecture.</summary>
public static class CustomFolders
{
    private static string Store => Path.Combine(WindowsSafety.UserData, "folders.json");

    public static List<CustomFolder> Read()
    {
        if (!File.Exists(Store)) return [];
        try { return [.. (JsonSerializer.Deserialize(File.ReadAllText(Store), WindowsJson.Default.ListCustomFolder) ?? []).Where(f => f is { Path: not null, Days: >= 0 } && Refusal(f.Path) is null)]; }
        catch (JsonException) { return []; }
    }

    public static void Save(IEnumerable<CustomFolder> folders)
    {
        Directory.CreateDirectory(WindowsSafety.UserData);
        File.WriteAllText(Store, JsonSerializer.Serialize([.. folders], WindowsJson.Default.ListCustomFolder));
    }

    public static FoundFiles Scan(CustomFolder folder) =>
        CleaningScanner.Scan(new("custom", "Custom", [folder.Path], [], folder.Days, [], Risk.Medium, false, "", ""), [folder.Path], DateTime.UtcNow);

    /// <returns>Raison du refus, ou null si ce dossier peut être ajouté.</returns>
    public static string? Refusal(string path)
    {
        try { return Directory.Exists(path) && !string.Equals(NativeFile.Resolve(path), path, StringComparison.OrdinalIgnoreCase) ? Messages.CustomLink : Refusal(path, Inside, Containing); }
        catch (Exception e) when (e is SafetyException or Win32Exception) { return e.Message; }
    }

    /// <param name="inside">Rien de ce qu'ils contiennent n'est permis.</param>
    /// <param name="containing">Ni eux-mêmes, ni un dossier qui les contient. Un sous-dossier est permis.</param>
    internal static string? Refusal(string path, string[] inside, string[] containing)
    {
        var start = path.TrimEnd('\\') + '\\';
        if (start.Length < 5 || start[1..3] != @":\") return Messages.CustomRefused;
        if (char.ToUpperInvariant(path[0]) != char.ToUpperInvariant(WindowsSafety.UserData[0])) return Messages.QuarantineDrive;
        return inside.Any(f => start.StartsWith(f + '\\', StringComparison.OrdinalIgnoreCase)) || inside.Concat(containing).Any(f => (f + '\\').StartsWith(start, StringComparison.OrdinalIgnoreCase))
            ? Messages.CustomRefused : null;
    }

    private static string Special(Environment.SpecialFolder folder, string below = "") => Path.Combine(Environment.GetFolderPath(folder), below);

    private static readonly string[] Inside =
    [
        Special(Environment.SpecialFolder.Windows), Special(Environment.SpecialFolder.ProgramFiles), Special(Environment.SpecialFolder.ProgramFilesX86),
        Special(Environment.SpecialFolder.CommonApplicationData), WindowsSafety.UserData, Path.GetPathRoot(Environment.SystemDirectory) + "$Recycle.Bin",
    ];

    private static readonly string[] Containing =
    [
        Special(Environment.SpecialFolder.LocalApplicationData, "Microsoft"), Special(Environment.SpecialFolder.LocalApplicationData, "Packages"),
        Special(Environment.SpecialFolder.ApplicationData, "Microsoft"), Special(Environment.SpecialFolder.UserProfile, @"AppData\LocalLow"), .. Duplicates.Zones,
    ];
}
