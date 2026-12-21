using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AxoLot.Core;

/// <param name="Sha256">Empreinte calculée par GitHub à la publication, en minuscules.</param>
public sealed record Installer(string Address, long Size, string Sha256);

/// <summary>Versions d'AxoLot publiées sur GitHub : les chercher, puis télécharger l'installateur que l'utilisateur a accepté.</summary>
public static partial class Releases
{
    public const string Page = "https://github.com/GuloLab/AxoLot/releases";
    private const string List = "https://api.github.com/repos/GuloLab/AxoLot/releases?per_page=100";
    private const int MaxSize = 4 << 20, MaxInstaller = 500 << 20;

    /// <summary>Windows, Linux et macOS avancent chacun à leur rythme : « windows-1.9.0 », « linux-2.0.0-beta.4 ».</summary>
    private static string System => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public static string PageOf(string version) => $"{Page}/tag/{System}-{version}";

    /// <returns>La version plus récente, ou null si « current » est la dernière.</returns>
    public static async Task<string?> NewerAsync(string current, HttpMessageHandler? handler = null)
    {
        using var client = Client(handler);
        return await ReadAsync(async () => Newer(await client.GetStringAsync(List), System, current));
    }

    /// <summary>Le fichier d'installation de cette version pour ce système, relu chez GitHub au moment de l'installer.</summary>
    /// <param name="file">Nom exact du fichier publié : installateur Windows, paquet deb ou rpm.</param>
    public static async Task<Installer> InstallerAsync(string version, string file, HttpMessageHandler? handler = null)
    {
        using var client = Client(handler);
        return await ReadAsync(async () => InstallerOf(await client.GetStringAsync(List), version, file)) ?? throw new SafetyException(Messages.UpdateNoInstaller);
    }

    /// <summary>Écrit l'installateur, sans dépasser la taille annoncée. Son empreinte reste à contrôler sur le fichier écrit.</summary>
    public static async Task DownloadAsync(Installer installer, Stream target, Action<int> percent, HttpMessageHandler? handler = null)
    {
        using var client = Client(handler);
        await ReadAsync(async () =>
        {
            using var response = await client.GetAsync(installer.Address, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync();
            var buffer = new byte[1 << 17];
            var (done, shown) = (0L, -1);
            while (true)
            {
                using var silent = new CancellationTokenSource(TimeSpan.FromSeconds(60)); // une connexion lente continue, une connexion morte s'arrête
                var read = await source.ReadAsync(buffer, silent.Token);
                if (read == 0) break;
                if ((done += read) > installer.Size) break;
                await target.WriteAsync(buffer.AsMemory(0, read));
                if ((int)(done * 100 / installer.Size) is var now && now != shown) percent(shown = now);
            }
            return done == installer.Size ? true : throw new SafetyException(Messages.UpdateDamaged);
        });
    }

    public static void Check(Installer installer, Stream file)
    {
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(installer.Sha256))) throw new SafetyException(Messages.UpdateDamaged);
    }

    private static HttpClient Client(HttpMessageHandler? handler)
    {
        var client = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxSize };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AxoLot"); // exigé par GitHub ; la version installée n'est pas envoyée
        return client;
    }

    private static async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
        try { return await read(); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or HttpIOException)
        {
            // Les phrases de .NET sont en anglais : le code suffit pour comprendre ou signaler le problème.
            var cause = e is HttpRequestException web ? web.StatusCode is { } code ? $"HTTP {(int)code}" : web.HttpRequestError.ToString() : e.GetType().Name;
            throw new SafetyException(string.Format(Messages.ReleasesUnread, cause));
        }
    }

    internal static Installer? InstallerOf(string json, string version, string file)
    {
        if (!IsVersion(version)) return null;
        var tag = $"{System}-{version}";
        using var list = JsonDocument.Parse(json);
        foreach (var release in list.RootElement.EnumerateArray())
        {
            if (release.GetProperty("tag_name").GetString() != tag) continue;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != file) continue;
                var (size, digest) = (asset.GetProperty("size").GetInt64(), asset.GetProperty("digest").GetString() ?? "");
                // L'adresse est construite ici, jamais reprise de la réponse.
                return size is > 0 and <= MaxInstaller && Digest().IsMatch(digest) ? new($"{Page}/download/{tag}/{file}", size, digest[7..]) : null;
            }
        }
        return null;
    }

    public static bool IsVersion(string text) => Number().IsMatch(text);

    internal static string? Newer(string json, string system, string current)
    {
        using var list = JsonDocument.Parse(json);
        var best = current;
        foreach (var release in list.RootElement.EnumerateArray())
        {
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            // Le numéro finit dans une adresse ouverte par le navigateur : seule cette forme exacte est admise.
            if (tag.StartsWith(system + "-", StringComparison.Ordinal) && Number().IsMatch(tag[(system.Length + 1)..]) && Compare(tag[(system.Length + 1)..], best) > 0) best = tag[(system.Length + 1)..];
        }
        return best == current ? null : best;
    }

    /// <summary>« 2.0.0-alpha.9 », puis « 2.0.0-beta.4 », puis « 2.0.0 ».</summary>
    internal static int Compare(string a, string b)
    {
        static (Version Core, string Stage, int Step) Parts(string text)
        {
            var match = Number().Match(text);
            return match.Success ? (new(match.Groups[1].Value), match.Groups[2].Success ? match.Groups[2].Value : "~", match.Groups[3].Success ? int.Parse(match.Groups[3].Value, null) : 0) : (new(0, 0, 0), "", 0);
        }
        var (x, y) = (Parts(a), Parts(b));
        return x.Core != y.Core ? x.Core.CompareTo(y.Core) : x.Stage != y.Stage ? string.CompareOrdinal(x.Stage, y.Stage) : x.Step.CompareTo(y.Step);
    }

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z")]
    private static partial Regex Digest();

    [GeneratedRegex(@"\A([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})(?:-(alpha|beta)\.([0-9]{1,4}))?\z")]
    private static partial Regex Number();
}
