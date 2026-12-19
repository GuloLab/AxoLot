using System.Text.Json;
using System.Text.RegularExpressions;

namespace AxoLot.Core;

/// <summary>Cherche une nouvelle version d'AxoLot, seulement quand l'utilisateur le demande. Rien n'est téléchargé ni installé.</summary>
public static partial class Releases
{
    public const string Page = "https://github.com/GuloLab/AxoLot/releases";
    private const string List = "https://api.github.com/repos/GuloLab/AxoLot/releases?per_page=100";
    private const int MaxSize = 4 << 20;

    /// <summary>Windows, Linux et macOS avancent chacun à leur rythme : « windows-1.9.0 », « linux-2.0.0-beta.4 ».</summary>
    private static string System => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public static string PageOf(string version) => $"{Page}/tag/{System}-{version}";

    /// <returns>La version plus récente, ou null si « current » est la dernière.</returns>
    public static async Task<string?> NewerAsync(string current, HttpMessageHandler? handler = null)
    {
        using var client = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxSize };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AxoLot"); // exigé par GitHub ; la version installée n'est pas envoyée
        try { return Newer(await client.GetStringAsync(List), System, current); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            // Les phrases de .NET sont en anglais : le code suffit pour comprendre ou signaler le problème.
            var cause = e is HttpRequestException web ? web.StatusCode is { } code ? $"HTTP {(int)code}" : web.HttpRequestError.ToString() : e.GetType().Name;
            throw new SafetyException(string.Format(Messages.ReleasesUnread, cause));
        }
    }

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

    [GeneratedRegex(@"\A([0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})(?:-(alpha|beta)\.([0-9]{1,4}))?\z")]
    private static partial Regex Number();
}
