namespace AxoLot.Core;

/// <summary>Vérification d'une nouvelle version à l'ouverture. Coupée tant que l'utilisateur ne l'a pas activée, puis au plus une fois par jour.</summary>
/// <remarks>Un seul fichier, commun aux trois programmes : présent quand la fonction est active, il contient la date de la dernière réponse et la version trouvée.</remarks>
public sealed class UpdateCheck(string folder)
{
    public static UpdateCheck Shared { get; internal set; } = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxoLot"));

    private readonly string _file = Path.Combine(folder, "update-check");

    public bool On
    {
        get => File.Exists(_file);
        set
        {
            Directory.CreateDirectory(folder);
            if (!value) File.Delete(_file);
            else if (!On) File.WriteAllText(_file, "");
        }
    }

    /// <returns>La version plus récente, ou null. Sans connexion, rien n'est affiché : nouvel essai à la prochaine ouverture.</returns>
    public async Task<string?> AtOpeningAsync(string current, DateOnly today, HttpMessageHandler? handler = null)
    {
        try
        {
            if (!On) return null;
            var known = (await File.ReadAllTextAsync(_file)).Split(' ');
            var date = today.ToString("yyyy-MM-dd", null);
            if (known is [var day, var version] && day == date) return Releases.Compare(version, current) > 0 ? version : null;
            var newer = await Releases.NewerAsync(current, handler);
            // Truncate exige un fichier présent : une fonction coupée pendant la réponse reste coupée.
            await using var file = new StreamWriter(new FileStream(_file, FileMode.Truncate));
            await file.WriteAsync($"{date} {newer}");
            return newer;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SafetyException) { return null; }
    }
}
