using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AxoLot.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <summary>Lit ce que Windows a gardé. Lecture seule, sans droits admin.</summary>
public static partial class EventCollector
{
    public const string UnexpectedSource = "https://learn.microsoft.com/troubleshoot/windows-client/performance/event-id-41-restart";

    /// <summary>Faits voulus par journal : le reste n'est pas lu.</summary>
    private static readonly (string Log, (string Provider, int[] Ids)[] Wanted)[] Sources =
    [
        ("System",
        [
            ("Microsoft-Windows-Kernel-Power", [41]), ("EventLog", [6008]), ("Microsoft-Windows-WER-SystemErrorReporting", [1001]),
            ("Microsoft-Windows-WindowsUpdateClient", [19, 20]), ("Microsoft-Windows-WHEA-Logger", [1, 17, 18, 19, 20, 47]),
            ("disk", [7, 11, 153]), ("Ntfs", [55]), ("Microsoft-Windows-Ntfs", [55]), ("stornvme", [11, 129]), ("storahci", [11, 129]), ("Display", [4101]),
        ]),
        ("Application", [("Application Error", [1000]), ("Application Hang", [1002]), ("MsiInstaller", [1033, 1034])]),
        ("Microsoft-Windows-Kernel-PnP/Configuration", [("Microsoft-Windows-Kernel-PnP", [400])]),
    ];

    /// <param name="unread">Reçoit les journaux que Windows a refusé d'ouvrir.</param>
    public static List<PcEvent> Read(DateTimeOffset since, ICollection<string> unread)
    {
        var entries = new List<LogEntry>();
        foreach (var (log, wanted) in Sources)
        {
            try { entries.AddRange(Query(log, wanted, since)); }
            catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { unread.Add(log); }
        }
        return Translate(entries, DriverFiles, DeviceName);
    }

    /// <summary>Durées de démarrage mesurées par Windows. Ce journal demande les droits admin.</summary>
    internal static List<PcEvent> Boots()
    {
        try
        {
            return [.. Query("Microsoft-Windows-Diagnostics-Performance/Operational", [("Microsoft-Windows-Diagnostics-Performance", [100])], DateTimeOffset.Now.AddDays(-365))
                .Where(e => double.TryParse(e["BootTime"], CultureInfo.InvariantCulture, out _))
                .Select(e => new PcEvent(e.Time, EventKind.Boot, e.Key, "", "", e.Proof, Value: double.Parse(e["BootTime"], CultureInfo.InvariantCulture)))];
        }
        catch (EventLogException) { return []; } // journal désactivé : pas de mesure plutôt qu'une erreur
    }

    /// <summary>Dernier entretien réussi de chaque lecteur, « C: », noté par l'optimiseur de Windows.</summary>
    internal static Dictionary<string, DateTimeOffset> Optimizations()
    {
        try { return Optimizations([.. Query("Application", [("Microsoft-Windows-Defrag", [258])], DateTimeOffset.Now.AddDays(-365))]); }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Le nom de l'opération est traduit par Windows, mais le lecteur finit toujours le nom du volume : « DATA (D:) ».</summary>
    internal static Dictionary<string, DateTimeOffset> Optimizations(IEnumerable<LogEntry> entries) => entries
        .Select(e => (e.Time, Drive: DriveAtEnd().Match(e.At(1)).Groups[1].Value)).Where(e => e.Drive.Length > 0)
        .GroupBy(e => e.Drive).ToDictionary(g => g.Key, g => g.Max(e => e.Time));

    private static IEnumerable<LogEntry> Query(string log, (string Provider, int[] Ids)[] wanted, DateTimeOffset since)
    {
        var filter = string.Join(" or ", wanted.Select(w => $"(Provider[@Name='{w.Provider}'] and ({string.Join(" or ", w.Ids.Select(i => "EventID=" + i.ToString(CultureInfo.InvariantCulture)))}))"));
        var query = new EventLogQuery(log, PathType.LogName, $"*[System[({filter}) and TimeCreated[@SystemTime>='{since.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}']]]");
        using var reader = new EventLogReader(query);
        while (reader.ReadEvent() is { } record)
            using (record)
                if (LogEntry.Parse(record.ToXml()) is { } entry) yield return entry;
    }

    /// <param name="driverFiles">Dossier du magasin de pilotes vers ses fichiers .sys.</param>
    internal static List<PcEvent> Translate(IReadOnlyList<LogEntry> entries, Func<string, string> driverFiles, Func<string, string?> deviceName)
    {
        var events = new List<PcEvent>();
        foreach (var e in entries)
        {
            switch (e.Provider, e.Id)
            {
                case ("Microsoft-Windows-WindowsUpdateClient", 19 or 20):
                    var title = e["updateTitle"];
                    // Définitions de Defender (parfois traduites « 2267602 Ko ») et applications du Store : plusieurs par jour, sans lien avec une panne.
                    if (title.Length == 0 || title.Contains("2267602", StringComparison.Ordinal) || StoreApp().IsMatch(title)) break;
                    events.Add(e.Id == 19
                        ? new(e.Time, EventKind.Update, e.Key, title, "", e.Proof, Subject: Kb().Match(title).Value)
                        : new(e.Time, EventKind.UpdateFailed, e.Key, title, Hex(e["errorCode"]), e.Proof, Subject: Kb().Match(title).Value));
                    break;

                case ("Application Error", 1000):
                    events.Add(new(e.Time, EventKind.AppCrash, e.Key, e.At(0, "AppName"), $"{e.At(1, "AppVersion")} · {e.At(3, "ModuleName")}", e.Proof,
                        Subject: e.At(6, "ExceptionCode").ToLowerInvariant().Replace("0x", "", StringComparison.Ordinal).PadLeft(8, '0')));
                    break;

                case ("Application Hang", 1002):
                    events.Add(new(e.Time, EventKind.AppHang, e.Key, e.At(0, "Program"), e.At(1, "ProgramVersion"), e.Proof));
                    break;

                case ("MsiInstaller", 1033 or 1034) when e.At(3) is "0" or "1641" or "3010": // les échecs portent le même numéro
                    events.Add(new(e.Time, e.Id == 1033 ? EventKind.Program : EventKind.ProgramRemoved, e.Key, e.At(0), $"{e.At(1)} · {e.At(4)}", e.Proof,
                        Subject: InstalledPrograms.ShortName(e.At(0))));
                    break;

                case ("Microsoft-Windows-Kernel-PnP", 400) when e["DriverInbox"] == "false" && e["Status"] is "0x0" or "0":
                    var package = e["DriverPackageId"];
                    var time = e.Time;
                    // Le fichier .inf copié par Windows date de l'installation ; l'événement, lui, revient à chaque branchement.
                    if (OemInf().IsMatch(e["DriverName"]) && new FileInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", e["DriverName"])) is { Exists: true } inf
                        && inf.CreationTimeUtc < time.UtcDateTime) time = inf.CreationTimeUtc;
                    events.Add(new(time, EventKind.Driver, package.Length > 0 ? package : e.Key, deviceName(e["DeviceInstanceId"]) ?? e["DriverName"],
                        $"{e["DriverProvider"]} · {e["DriverVersion"]}", $"{e.Proof} · {e["DriverName"]}", Subject: driverFiles(package)));
                    break;

                case ("Display", 4101):
                    events.Add(new(e.Time, EventKind.Display, e.Key, e.At(0), "", e.Proof));
                    break;
            }
        }

        // Une panne matérielle peut écrire des dizaines de lignes par heure : une seule entrée, avec leur nombre.
        static EventKind? Physical(LogEntry e) => e.Provider == "Microsoft-Windows-WHEA-Logger" ? EventKind.Hardware
            : e.Provider is "disk" or "Ntfs" or "Microsoft-Windows-Ntfs" or "stornvme" or "storahci" ? EventKind.Disk : null;
        foreach (var hour in entries.Where(e => Physical(e) is not null).GroupBy(e => (e.Provider, e.Id, Device(e), e.Time.UtcDateTime.ToString("yyyyMMddHH", CultureInfo.InvariantCulture))))
        {
            var last = hour.MaxBy(e => e.Time)!;
            var device = hour.Key.Item3;
            events.Add(new(last.Time, Physical(last)!.Value, $"{hour.Key}", deviceName(device) ?? device, last.Level <= 2 ? "error" : "corrected", last.Proof,
                Subject: device, Value: hour.Count()));
        }
        events.AddRange(Crashes(entries));
        return events;
    }

    private static string Device(LogEntry e) => e["PrimaryDeviceName"] is { Length: > 0 } pci ? pci : e.Provider == "Microsoft-Windows-WHEA-Logger" ? "" : e.At(0);

    /// <summary>Un arrêt brutal laisse jusqu'à trois traces au démarrage suivant : elles décrivent la même panne.</summary>
    private static IEnumerable<PcEvent> Crashes(IReadOnlyList<LogEntry> entries)
    {
        var reports = entries.Where(e => e.Provider == "Microsoft-Windows-WER-SystemErrorReporting").ToList();
        foreach (var e in entries.Where(e => e.Provider == "Microsoft-Windows-Kernel-Power"))
        {
            var report = reports.FirstOrDefault(r => r.Time >= e.Time.AddMinutes(-5) && r.Time < e.Time.AddMinutes(30));
            if (report is not null) reports.Remove(report);
            var seen = entries.FirstOrDefault(s => s.Provider == "EventLog" && (s.Time - e.Time).Duration() < TimeSpan.FromMinutes(10));
            uint.TryParse(e["BugcheckCode"], CultureInfo.InvariantCulture, out var code);
            var info = new CrashInfo(code, [.. Enumerable.Range(1, 4).Select(i => Number(e["BugcheckParameter" + i.ToString(CultureInfo.InvariantCulture)]))], e.Time,
                PowerButton: e["PowerButtonTimestamp"] is not ("" or "0"), Asleep: e["SleepInProgress"] is not ("" or "0" or "false"));
            if (report is not null && Parse(report) is { } detail) info = info with { Code = detail.Code, Parameters = detail.Parameters, Dump = detail.Dump };
            var proof = string.Join(" · ", new[] { e.Proof, seen?.Proof, report?.Proof }.Where(p => p is not null));
            // La dernière trace d'activité précède la panne d'au plus quelques minutes ; l'événement 41, lui, date du redémarrage.
            yield return new(seen is not null && LastSeen(seen.Binary) is { } alive && alive < e.Time ? alive : e.Time, EventKind.Crash, e.Key, "", "", proof, Crash: info);
        }
        foreach (var report in reports)
            if (Parse(report) is { } info) yield return new(report.Time, EventKind.Crash, report.Key, "", "", report.Proof, Crash: info);
    }

    /// <summary>« 0x000000d1 (0x…, 0x…, 0x…, 0x…) », puis le chemin du rapport.</summary>
    private static CrashInfo? Parse(LogEntry report)
    {
        var numbers = HexNumber().Matches(report.At(0, "param1")).Select(m => Number(m.Value)).ToArray();
        return numbers.Length == 0 ? null : new((uint)numbers[0], [.. numbers.Skip(1)], report.Time, Dump: report.At(1, "param2"));
    }

    /// <summary>Événement 6008 : deux dates SYSTEMTIME à la suite, locale puis UTC. Le texte, lui, dépend de la langue.</summary>
    internal static DateTimeOffset? LastSeen(byte[] data)
    {
        if (data.Length < 32) return null;
        int At(int index) => BitConverter.ToUInt16(data, 16 + index * 2);
        try { return new DateTimeOffset(At(0), At(1), At(3), At(4), At(5), At(6), At(7), TimeSpan.Zero); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static ulong Number(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? ulong.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : 0
        : ulong.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static string Hex(string code) => int.TryParse(code, CultureInfo.InvariantCulture, out var value) ? $"0x{value:X8}" : code;

    /// <summary>Nom affiché par le Gestionnaire de périphériques, ou null s'il est absent ou protégé.</summary>
    internal static string? DeviceName(string id)
    {
        if (!id.Contains('\\')) return null;
        // Windows réserve certains périphériques au compte Système : leur identifiant suffit alors.
        try { return ReadName(id); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    private static string? ReadName(string id)
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
        static string? Name(RegistryKey? key) => (key?.GetValue("FriendlyName") ?? key?.GetValue("DeviceDesc")) is string text ? text[(text.LastIndexOf(';') + 1)..] : null;
        if (Name(root) is { } name) return name;
        foreach (var instance in root?.GetSubKeyNames() ?? [])
        {
            using var key = root!.OpenSubKey(instance);
            if (Name(key) is { } found) return found;
        }
        return null;
    }

    private static string DriverFiles(string package)
    {
        if (package.Length == 0 || package.Contains("..", StringComparison.Ordinal)) return "";
        var folder = new DirectoryInfo(Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository", package));
        try { return folder.Exists ? string.Join('|', folder.EnumerateFiles("*.sys", SearchOption.AllDirectories).Select(f => f.Name.ToLowerInvariant()).Distinct()) : ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    [GeneratedRegex(@"^9[0-9A-Z]{11}-")]
    private static partial Regex StoreApp();

    [GeneratedRegex(@"\(([A-Z]:)\)$")]
    private static partial Regex DriveAtEnd();

    [GeneratedRegex(@"KB\d{6,}")]
    private static partial Regex Kb();

    [GeneratedRegex(@"^oem\d+\.inf$")]
    private static partial Regex OemInf();

    [GeneratedRegex("0x[0-9a-fA-F]+")]
    private static partial Regex HexNumber();
}

/// <summary>Événement lu dans son XML : les noms des champs ne dépendent pas de la langue de Windows.</summary>
internal sealed record LogEntry(string Provider, int Id, int Level, DateTimeOffset Time, long Record, string Channel, List<(string Name, string Value)> Data, byte[] Binary)
{
    public string this[string name] => Data.Find(d => d.Name == name).Value ?? "";

    /// <summary>Par nom si Windows le donne, sinon par rang : les anciens fournisseurs n'ont pas de noms.</summary>
    public string At(int index, string? name = null) => name is not null && this[name] is { Length: > 0 } value ? value : index < Data.Count ? Data[index].Value : "";

    public string Key => $"{Provider}|{Id}|{Record}|{Time.ToUnixTimeMilliseconds()}";
    public string Proof => $"{(Provider.StartsWith("Microsoft-Windows-", StringComparison.Ordinal) ? Provider["Microsoft-Windows-".Length..] : Provider)} {Id}";

    public static LogEntry? Parse(string xml)
    {
        XElement root;
        // Un événement abîmé est ignoré : il ne doit pas masquer les autres.
        try { root = XElement.Parse(xml); }
        catch (System.Xml.XmlException) { return null; }
        var ns = root.Name.Namespace;
        if (root.Element(ns + "System") is not { } system) return null;
        string Text(string name) => system.Element(ns + name)?.Value ?? "";
        if (!DateTimeOffset.TryParse(system.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)) return null;
        var data = root.Element(ns + "EventData");
        byte[] binary = [];
        try { binary = Convert.FromHexString(data?.Element(ns + "Binary")?.Value ?? ""); }
        catch (FormatException) { }
        return new(system.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "", int.TryParse(Text("EventID"), out var id) ? id : 0, int.TryParse(Text("Level"), out var level) ? level : 0,
            time, long.TryParse(Text("EventRecordID"), out var record) ? record : 0, Text("Channel"),
            [.. (data?.Elements(ns + "Data") ?? []).Select(d => (d.Attribute("Name")?.Value ?? "", d.Value.Trim()))], binary);
    }
}

/// <summary>Programmes installés, avec l'heure d'écriture de leur clé quand elle confirme la date annoncée.</summary>
public static class ProgramInventory
{
    public static List<InstalledItem> Read() => [.. InstalledPrograms.Read().Select(p =>
    {
        var written = Written(p.Key);
        // Une clé retouchée plus tard donnerait une fausse date : l'heure ne sert que si le jour concorde.
        DateTimeOffset? day = p.Date is { } date ? new DateTimeOffset(date.ToDateTime(default)) : null;
        var precise = written is not null && (day is null || written.Value.LocalDateTime.Date == day.Value.LocalDateTime.Date);
        return new InstalledItem(p.Key, p.Name, InstalledPrograms.ShortName(p.Name), p.Version ?? "", p.Publisher ?? "", precise ? written : day, !precise);
    }).DistinctBy(p => p.Key)];

    private static DateTimeOffset? Written(string key)
    {
        using var entry = InstalledPrograms.OpenKey(key);
        if (entry is null) return null;
        return RegQueryInfoKey(entry.Handle, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, out var time) == 0 ? DateTimeOffset.FromFileTime(time) : null;
    }

    [DllImport("advapi32", EntryPoint = "RegQueryInfoKeyW")]
    private static extern int RegQueryInfoKey(SafeRegistryHandle key, nint c, nint cc, nint r, nint sk, nint ms, nint mc, nint v, nint mv, nint ml, nint sd, out long lastWrite);
}
