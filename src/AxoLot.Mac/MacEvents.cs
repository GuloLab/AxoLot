using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>
/// Chronologie sous macOS, en lecture seule et sans mot de passe : historique d'installation, rapports de diagnostic, démarrages et arrêts.
/// Rapports : https://developer.apple.com/documentation/xcode/interpreting-the-json-format-of-a-crash-report et ReportCrash(8).
/// Arrêts : endutxent_wtmp(3), comme la commande « last ».
/// </summary>
public static partial class MacEvents
{
    public const string CrashSource = "https://support.apple.com/guide/mac-help/if-your-mac-restarts-and-a-message-appears-mchlp2890/mac";

    private const string Installs = "/Library/Receipts/InstallHistory.plist", SystemReports = "/Library/Logs/DiagnosticReports";
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <param name="unread">Reçoit les sources illisibles. Les rapports du système sont réservés aux comptes administrateurs.</param>
    public static List<PcEvent> Read(DateTimeOffset since, ICollection<string> unread)
    {
        var events = new List<PcEvent>();
        var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Try("/Applications", () => apps.UnionWith(Programs().Select(p => p.Name)));
        // Une application présente est suivie par l'inventaire, qui reprend la date de cet historique.
        Try(Installs, () => events.AddRange(History().Where(i => i.Time >= since && (i.System || !apps.Contains(i.Name))).Select(Event)));
        var panics = new List<PcEvent>();
        foreach (var folder in new[] { SystemReports, Path.Combine(Home, "Library/Logs/DiagnosticReports") })
            Try(folder, () => { foreach (var e in Reports(folder, since)) (e.Kind == EventKind.Crash ? panics : events).Add(e); });
        Try("wtmp", () => events.AddRange(Crashes(Sessions(), panics, since)));
        return [.. events.DistinctBy(e => (e.Kind, e.Key))];

        void Try(string name, Action read)
        {
            try { read(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or FormatException) { unread.Add(name); }
        }
    }

    // --- Installations

    /// <param name="System">Installé par Mise à jour de logiciels.</param>
    internal sealed record Installed(DateTimeOffset Time, string Name, string Version, bool System);

    private static List<Installed> History() => File.Exists(Installs) ? History(Native.ReadPlist(File.ReadAllBytes(Installs)) ?? throw new FormatException(Installs)) : [];

    internal static List<Installed> History(XElement list) => [.. list.Elements("dict")
        .Where(i => i.Item("date") is { Name.LocalName: "date" } && i.Item("displayName").Text() is not null)
        .Select(i => new Installed(DateTimeOffset.Parse(i.Item("date")!.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal), i.Item("displayName").Text()!,
            i.Item("displayVersion").Text() ?? "", i.Item("processName").Text()?.StartsWith("softwareupdate", StringComparison.Ordinal) == true))];

    private static PcEvent Event(Installed i) => new(i.Time, i.System ? EventKind.Update : EventKind.Program, $"{i.Time.ToUnixTimeSeconds()}|{i.Name}", i.Name,
        i.Name.Contains(i.Version, StringComparison.Ordinal) ? "" : i.Version, Installs, Subject: i.Name);

    public static List<InstalledItem> Programs() => Programs([.. new[] { "/Applications", Path.Combine(Home, "Applications") }.Where(Directory.Exists)], History());

    /// <summary>Applications et leur version. Une application simplement copiée n'a pas de date : seul le prochain changement sera daté.</summary>
    internal static List<InstalledItem> Programs(IEnumerable<string> folders, IReadOnlyList<Installed> history)
    {
        var found = new List<InstalledItem>();
        foreach (var app in folders.SelectMany(f => new DirectoryInfo(f).EnumerateDirectories("*.app")).Where(d => d.LinkTarget is null))
        {
            XElement? info;
            try { info = Native.ReadPlist(File.ReadAllBytes(Path.Combine(app.FullName, "Contents/Info.plist"))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException) { continue; }
            var (name, version) = (Path.GetFileNameWithoutExtension(app.Name), info.Item("CFBundleShortVersionString").Text() ?? "");
            var known = history.Where(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (known.Exists(i => i.System)) continue; // Safari : déjà daté par Mise à jour de logiciels
            found.Add(new(app.FullName, name, name, version, "", known.FindLast(i => i.Version == version)?.Time, false));
        }
        return found;
    }

    // --- Rapports de diagnostic

    private static List<PcEvent> Reports(string folder, DateTimeOffset since)
    {
        var events = new List<PcEvent>();
        if (!Directory.Exists(folder)) return events;
        // « Retired » reçoit les rapports déjà traités par macOS.
        foreach (var file in new[] { folder, Path.Combine(folder, "Retired") }.Where(Directory.Exists).SelectMany(f => new DirectoryInfo(f).EnumerateFiles())
            .Where(f => f.Extension is ".ips" or ".panic" or ".hang" or ".gpuRestart" && f.LastWriteTimeUtc >= since.UtcDateTime))
        {
            try
            {
                using var text = file.OpenText();
                if (Report(file.Name, text) is { } e) events.Add(e);
            }
            // Un rapport abîmé ou au format inconnu n'empêche pas de lire les autres.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or InvalidOperationException) { }
        }
        return events;
    }

    internal static PcEvent? Report(string file, TextReader text) => Path.GetExtension(file) is ".hang" or ".gpuRestart" ? Plain(file, text) : Json(file, text);

    private static PcEvent? Json(string file, TextReader text)
    {
        using var head = JsonDocument.Parse(text.ReadLine() ?? "");
        // 309 : plantage ; 210 : arrêt du noyau. Les autres natures décrivent la mémoire ou l'activité, pas une panne.
        var type = Value(head.RootElement, "bug_type");
        if (type is not ("309" or "210")) return null;
        using var json = JsonDocument.Parse(text.ReadToEnd());
        var body = json.RootElement;
        var key = Value(head.RootElement, "incident_id") ?? file;
        var time = Time(Value(body, "captureTime") ?? Value(head.RootElement, "timestamp") ?? throw new FormatException(file));
        if (type == "309")
        {
            if (body.TryGetProperty("isSimulated", out var simulated) && simulated.ToString() is "1" or "true" or "True") return null;
            var signal = body.TryGetProperty("exception", out var exception) ? Value(exception, "signal") ?? Value(exception, "type") : null;
            return new(time, EventKind.AppCrash, key, Value(head.RootElement, "app_name") ?? Value(head.RootElement, "name") ?? Path.GetFileNameWithoutExtension(file),
                Value(head.RootElement, "app_version") ?? "", file, Subject: signal ?? "");
        }
        var panic = Value(body, "panicString") ?? Value(body, "macOSPanicString") ?? "";
        return new(time, EventKind.Crash, key, "", panic.Split('\n')[0].Trim(), file, Crash: new(0, [], time, Dump: file, Driver: Extension(panic)));
    }

    /// <summary>Première extension d'un autre éditeur citée sur le chemin de l'erreur. macOS ne dit pas qu'elle est coupable.</summary>
    private static string? Extension(string panic) => panic.Split('\n').SkipWhile(l => !l.Contains("Kernel Extensions in backtrace", StringComparison.Ordinal)).Skip(1)
        .Select(l => Kext().Match(l)).TakeWhile(m => m.Success).Select(m => m.Groups["name"].Value).FirstOrDefault(n => !n.StartsWith("com.apple.", StringComparison.Ordinal));

    /// <summary>Texte simple : « Date/Time: … », puis « Command: … » pour un programme.</summary>
    private static PcEvent Plain(string file, TextReader text)
    {
        string? time = null, command = null, path = null;
        for (var i = 0; i < 60 && text.ReadLine() is { } line; i++)
        {
            if (line.StartsWith("Date/Time:", StringComparison.Ordinal)) time ??= line["Date/Time:".Length..].Trim();
            else if (line.StartsWith("Command:", StringComparison.Ordinal)) command ??= line["Command:".Length..].Trim();
            else if (line.StartsWith("Path:", StringComparison.Ordinal)) path ??= line["Path:".Length..].Trim();
        }
        var gpu = file.EndsWith(".gpuRestart", StringComparison.Ordinal);
        return new(Time(time ?? throw new FormatException(file)), gpu ? EventKind.Display : EventKind.AppHang, file, gpu ? "GPU" : command ?? file.Split('_')[0], gpu ? Path.GetFileName(path) ?? "" : "", file);
    }

    private static string? Value(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    /// <summary>« 2026-12-19 10:51:27.3738 +0000 », avec ou sans fraction, ou « Mon Dec 14 19:49:49 2026 » en heure locale.</summary>
    private static DateTimeOffset Time(string text) => DateTimeOffset.ParseExact(text, ["yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", "ddd MMM d HH:mm:ss yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.AllowInnerWhite | DateTimeStyles.AssumeLocal);

    // --- Démarrages et arrêts

    internal const short Boot = 2, Shutdown = 11;

    internal readonly record struct Session(short Type, DateTimeOffset Time);

    /// <summary>Un arrêt normal est noté avant le démarrage suivant. Sans lui, le Mac s'est coupé, figé ou a été éteint de force.</summary>
    /// <param name="panics">Rapports d'arrêt du noyau, écrits au redémarrage : chacun rejoint la coupure qu'il explique.</param>
    internal static List<PcEvent> Crashes(IEnumerable<Session> sessions, IReadOnlyList<PcEvent> panics, DateTimeOffset since)
    {
        var crashes = new List<PcEvent>();
        Session? last = null;
        var running = false;
        foreach (var s in sessions.OrderBy(s => s.Time).ThenBy(s => s.Type == Boot)) // à la même seconde, l'arrêt vient d'abord
        {
            if (s.Type == Boot)
            {
                if (running && s.Time >= since) crashes.Add(new(last!.Value.Time, EventKind.Crash, $"boot|{s.Time.ToUnixTimeSeconds()}", "", "", "wtmp", Crash: new(0, [], s.Time)));
                running = true;
            }
            else if (s.Type == Shutdown) running = false;
            last = s;
        }
        foreach (var panic in panics)
        {
            var at = crashes.FindIndex(c => c.Crash!.Dump is null && (c.Crash.BootedAt - panic.Time).Duration() < TimeSpan.FromHours(1));
            if (at < 0) crashes.Add(panic); // démarrages effacés, rapport encore là
            else crashes[at] = crashes[at] with { Detail = panic.Detail, Proof = $"wtmp · {panic.Proof}", Crash = panic.Crash! with { BootedAt = crashes[at].Crash!.BootedAt } };
        }
        return crashes;
    }

    /// <summary>struct utmpx, dans utmpx.h : 640 octets, type à 296, secondes à 304.</summary>
    private static List<Session> Sessions()
    {
        var sessions = new List<Session>();
        setutxent_wtmp(0);
        try
        {
            for (nint entry; (entry = getutxent_wtmp()) != 0;)
                sessions.Add(new(Marshal.ReadInt16(entry, 296), DateTimeOffset.FromUnixTimeSeconds(Marshal.ReadInt64(entry, 304))));
        }
        finally { endutxent_wtmp(); }
        // Le démarrage en cours y est toujours : une liste vide est une lecture ratée.
        return sessions.Count > 0 ? sessions : throw new IOException("wtmp");
    }

    [DllImport("/usr/lib/libSystem.dylib")] private static extern void setutxent_wtmp(int direction);
    [DllImport("/usr/lib/libSystem.dylib")] private static extern nint getutxent_wtmp();
    [DllImport("/usr/lib/libSystem.dylib")] private static extern void endutxent_wtmp();

    /// <summary>« com.editeur.pilote(1.0)[UUID]@0x…->0x… », ou « dependency: com.apple.… ».</summary>
    [GeneratedRegex(@"^\s*(dependency:\s*)?(?<name>[A-Za-z0-9_-]+(\.[A-Za-z0-9_-]+)+)\(")]
    private static partial Regex Kext();
}
