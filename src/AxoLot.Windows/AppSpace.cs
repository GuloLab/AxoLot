namespace AxoLot.Windows;

/// <param name="Program">Dossier du programme, mesuré, ou taille annoncée par son éditeur.</param>
/// <param name="Announced">Vrai si la taille n'a pas pu être mesurée.</param>
/// <param name="Data">Dossiers du même nom dans le profil.</param>
public sealed record AppUsage(string Key, string Name, long Program, bool Announced, long Data, string? Folder)
{
    public long Total => Program + Data;
}

/// <summary>Place prise par chaque programme de bureau, en lecture seule.</summary>
public static class AppSpace
{
    private static readonly string[] General = [.. new[]
        {
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.Windows,
        }.Select(f => Environment.GetFolderPath(f) + '\\')];

    public static List<AppUsage> Measure(IProgress<(int Done, int Total)>? progress = null)
    {
        var programs = InstalledPrograms.Read();
        // Un dossier commun à plusieurs programmes ne dit rien de l'un d'eux.
        var common = programs.GroupBy(p => p.Folder ?? "", StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new List<AppUsage>();
        foreach (var program in programs)
        {
            progress?.Report((found.Count, programs.Count));
            var folder = program.Folder is { } f && !common.Contains(f) && IsOwn(f) && Directory.Exists(f) ? f : null;
            var size = folder is null ? 0 : DiskUsage.Measure(folder).Root.Size;
            // Certains programmes s'installent dans leur propre dossier de données : compté une seule fois.
            var data = Leftovers.Find(program, programs).Where(l => folder is null || !Overlaps(l.Path, folder)).Sum(l => l.Files.Sum(x => x.Size));
            found.Add(new(program.Key, program.Name, size > 0 ? size : program.Size, size == 0, data, folder));
        }
        return [.. found.Where(a => a.Total > 0).OrderByDescending(a => a.Total)];
    }

    private static bool Overlaps(string a, string b) =>
        (a + '\\').StartsWith(b + '\\', StringComparison.OrdinalIgnoreCase) || (b + '\\').StartsWith(a + '\\', StringComparison.OrdinalIgnoreCase);

    /// <summary>Ni un disque entier, ni un dossier qui en contient d'autres par nature, ni un emplacement réseau.</summary>
    internal static bool IsOwn(string folder) => folder.Length > 3 && char.IsAsciiLetter(folder[0]) && folder[1..3] == @":\"
        && !Array.Exists(General, g => g.StartsWith(folder.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase))
        && !folder.StartsWith(General[^1], StringComparison.OrdinalIgnoreCase);
}
