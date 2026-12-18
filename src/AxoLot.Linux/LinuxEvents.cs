using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>
/// Chronologie : opérations d'apt ou de dnf, et journal de systemd. Lecture seule. Les identifiants de message ne dépendent pas de la langue :
/// https://github.com/systemd/systemd/blob/main/src/systemd/sd-messages.h
/// </summary>
public static partial class LinuxEvents
{
    public const string CrashSource = "https://www.freedesktop.org/software/systemd/man/latest/journalctl.html";

    private const string Shutdown = "98268866d1d54a499c4e98921d93bc40", UnitStarted = "39f53479d3a045ac8e11786248231fbf", BootDone = "b07a249cd024414a82dd00cd181378ff",
        Sleep = "6bbd95ee977941e497c48be27c254128", Wake = "8811e6df2a8e40f58a94cea26f8ebf14", CoreDump = "fc2e22bc6ee647b6b90729ab34a250b1";

    private const string Fields = "MESSAGE_ID,_BOOT_ID,_PID,COREDUMP_COMM,COREDUMP_EXE,COREDUMP_SIGNAL_NAME,KERNEL_USEC,INITRD_USEC,USERSPACE_USEC";

    /// <summary>Lignes du noyau demandées à journalctl ; le tri fin est fait ici.</summary>
    private const string KernelLines = @"segfault at |[Oo]ut of memory: Killed process|I/O error, dev |EXT4-fs error|BTRFS error|XFS \(.*(orruption|I/O error)|nvme nvme.*(timeout|controller is down)|\[Hardware Error\]|PCIe Bus Error|EDAC .* [CU]E |NVRM: Xid|amdgpu.*ring .* timeout|GPU HANG";

    /// <param name="unread">Reçoit les journaux illisibles.</param>
    public static List<PcEvent> Read(DateTimeOffset since, ICollection<string> unread)
    {
        var events = new List<PcEvent>();
        Try(PackageManager.Current ?? "apt, dnf", () => Packages(since));
        // Seuls certains groupes (adm, wheel, systemd-journal) lisent le journal du système : sinon, le processus admin s'en charge.
        Try("systemd-journald", () => CanReadJournal() ? Journal(since) : LinuxElevatedClient.ReadJournalAsync(since).GetAwaiter().GetResult());
        return events;

        void Try(string name, Func<IEnumerable<PcEvent>?> read)
        {
            try
            {
                if (read() is { } found) events.AddRange(found);
                else unread.Add(name);
            }
            catch (Exception e) when (e is SafetyException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException
                or InvalidOperationException or FormatException or System.ComponentModel.Win32Exception) { unread.Add(name); }
        }
    }

    // --- Paquets

    private static List<PcEvent> Packages(DateTimeOffset since)
    {
        if (PackageManager.Current == "dnf")
        {
            var ids = Dnf(["history", "list", "--json"], list => list.EnumerateArray().Where(t => Start(t) >= since)
                .Select(t => t.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture)).ToList());
            return ids.Count == 0 ? [] : Dnf(["history", "info", .. ids, "--json"], DnfHistory);
        }
        var folder = new DirectoryInfo("/var/log/apt");
        if (PackageManager.Current is null || !folder.Exists) return [];
        // Un fichier par mois, compressé ensuite. Celui écrit pour la dernière fois avant la date voulue n'apprend plus rien.
        return [.. folder.EnumerateFiles("history.log*").Where(f => f.LastWriteTimeUtc >= since.UtcDateTime).SelectMany(f =>
        {
            using var file = f.OpenRead();
            using var text = new StreamReader(f.Extension == ".gz" ? new GZipStream(file, CompressionMode.Decompress) : file);
            return AptHistory(text.ReadToEnd()).ToList();
        }).Where(e => e.Time >= since)];
    }

    private static DateTimeOffset Start(JsonElement transaction) => DateTimeOffset.FromUnixTimeSeconds(transaction.GetProperty("start_time").GetInt64());

    private static T Dnf<T>(string[] arguments, Func<JsonElement, T> read)
    {
        var (code, output, errors) = LinuxTool.Run("/usr/bin/dnf5", arguments);
        if (code != 0) throw LinuxTool.Failed("dnf", code, errors);
        using var json = JsonDocument.Parse(output);
        return read(json.RootElement);
    }

    private readonly record struct Change(EventKind Kind, string Name, string Detail);

    /// <summary>Une opération peut toucher des centaines de paquets : une ligne par nature, les pilotes et le noyau à part.</summary>
    private static IEnumerable<PcEvent> Describe(DateTimeOffset time, string key, string proof, IEnumerable<Change> changes) =>
        changes.GroupBy(c => c.Kind != EventKind.ProgramRemoved && PackageManager.IsDriver(c.Name) ? EventKind.Driver : c.Kind).Select(group =>
        {
            var packages = group.DistinctBy(c => c.Name).ToList();
            var title = string.Join(", ", packages.Take(3).Select(p => p.Name)) + (packages.Count > 3 ? $" +{packages.Count - 3}" : "");
            return new PcEvent(time, group.Key, $"{key}|{group.Key}", title, packages.Count == 1 ? packages[0].Detail : "", proof,
                Subject: string.Join(' ', packages.Select(p => p.Name)));
        });

    /// <summary>« Start-Date: 2026-12-18  20:59:24 », puis « Upgrade: nom:amd64 (ancienne, nouvelle), … ». Heure locale.</summary>
    internal static IEnumerable<PcEvent> AptHistory(string text)
    {
        const string proof = "/var/log/apt/history.log";
        foreach (var block in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = block.Split('\n').Select(l => l.Split(": ", 2)).Where(p => p.Length == 2).DistinctBy(p => p[0]).ToDictionary(p => p[0], p => p[1]);
            if (!fields.TryGetValue("Start-Date", out var date)
                || !DateTime.TryParseExact(date, "yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time)) continue;
            IEnumerable<Change> Of(string action, EventKind kind) => AptPackage().Matches(fields.GetValueOrDefault(action) ?? "")
                // Les dépendances arrivées toutes seules n'apprennent rien de plus que leur paquet.
                .Where(m => !m.Groups["versions"].Value.EndsWith(", automatic", StringComparison.Ordinal))
                .Select(m => new Change(kind, m.Groups["name"].Value, m.Groups["versions"].Value.Replace(", ", " > ", StringComparison.Ordinal)));
            var key = "apt|" + date;
            foreach (var e in Describe(time, key, proof, [.. Of("Install", EventKind.Program), .. Of("Upgrade", EventKind.ProgramUpdated),
                .. Of("Downgrade", EventKind.ProgramUpdated), .. Of("Remove", EventKind.ProgramRemoved), .. Of("Purge", EventKind.ProgramRemoved)])) yield return e;
            if (fields.TryGetValue("Error", out var error)) yield return new(time, EventKind.UpdateFailed, key, "apt", error, proof);
        }
    }

    internal static List<PcEvent> DnfHistory(JsonElement transactions)
    {
        var events = new List<PcEvent>();
        foreach (var transaction in transactions.EnumerateArray())
        {
            var packages = transaction.GetProperty("packages").EnumerateArray()
                .Select(p => (Parts: Nevra().Match(p.GetProperty("nevra").GetString()!), Action: p.GetProperty("action").GetString(), Reason: p.GetProperty("reason").GetString() ?? ""))
                .Where(p => p.Parts.Success).Select(p => (Name: p.Parts.Groups["name"].Value, Version: p.Parts.Groups["version"].Value, p.Action, p.Reason)).ToList();
            var replaced = packages.Where(p => p.Action == "Replaced").DistinctBy(p => p.Name).ToDictionary(p => p.Name, p => p.Version);
            var changes = new List<Change>();
            foreach (var p in packages)
            {
                EventKind? kind = p.Action switch
                {
                    "Install" when !p.Reason.Contains("Dependency", StringComparison.Ordinal) || PackageManager.IsDriver(p.Name) => EventKind.Program,
                    "Upgrade" or "Downgrade" => EventKind.ProgramUpdated,
                    "Remove" => EventKind.ProgramRemoved,
                    _ => null,
                };
                if (kind is { } known) changes.Add(new(known, p.Name, replaced.TryGetValue(p.Name, out var old) ? $"{old} > {p.Version}" : p.Version));
            }
            var (id, time) = (transaction.GetProperty("id").GetInt64(), Start(transaction));
            var (key, proof) = ($"dnf|{id}|{time.ToUnixTimeSeconds()}", $"dnf5 history {id}");
            events.AddRange(Describe(time, key, proof, changes));
            if (transaction.GetProperty("status").GetString() == "Error") events.Add(new(time, EventKind.UpdateFailed, key, "dnf", "", proof));
        }
        return events;
    }

    // --- Journal de systemd

    private static bool CanReadJournal()
    {
        foreach (var root in new[] { "/var/log/journal", "/run/log/journal" }.Where(Directory.Exists))
            foreach (var file in Directory.EnumerateDirectories(root).Select(d => Path.Combine(d, "system.journal")).Where(File.Exists))
            {
                try { File.OpenRead(file).Dispose(); }
                catch (UnauthorizedAccessException) { return false; }
            }
        return true;
    }

    /// <summary>Utilisable par le processus admin : seule la date vient de l'interface.</summary>
    internal static List<PcEvent> Journal(DateTimeOffset since)
    {
        // Une heure de marge, car la trace d'un arrêt normal précède de peu la dernière ligne de sa session. Heures entières : les erreurs sont comptées par heure.
        var from = $"--since=@{Math.Max(0, since.ToUnixTimeSeconds() / 3600 * 3600 - 3600)}";
        string[] common = ["-q", "--system", "-o", "json", "--no-pager"];
        // « + » sépare des conditions dont une seule suffit.
        var marks = Lines(JournalTool([.. common, from, "--output-fields=" + Fields, .. new[] { Shutdown, Sleep, Wake, CoreDump, BootDone }.SelectMany(id => new[] { "MESSAGE_ID=" + id, "+" }),
            "MESSAGE_ID=" + UnitStarted, "UNIT=shutdown.target"]));
        var kernel = Lines(JournalTool([.. common, from, "--output-fields=MESSAGE,_BOOT_ID", "--grep=" + KernelLines, "--case-sensitive=yes", "_TRANSPORT=kernel"]));
        var boots = JournalTool([.. common, "--list-boots"]);
        using var list = JsonDocument.Parse(boots.Length == 0 ? "[]" : boots);
        return [.. Crashes([.. list.RootElement.EnumerateArray().Select(b => new Boot(b.GetProperty("boot_id").GetString()!, Micro(b.GetProperty("first_entry").GetInt64()), Micro(b.GetProperty("last_entry").GetInt64())))], marks, since),
            .. Messages(marks, kernel)];
    }

    private static string JournalTool(string[] arguments)
    {
        var (code, output, errors) = LinuxTool.Run("/usr/bin/journalctl", arguments);
        // Sans résultat, --grep rend 1 et n'écrit rien.
        return code == 0 || output.Length == 0 && errors.Trim().Length == 0 ? output : throw LinuxTool.Failed("journalctl", code, errors);
    }

    internal sealed record Boot(string Id, DateTimeOffset First, DateTimeOffset Last);

    internal sealed record Line(DateTimeOffset Time, Dictionary<string, string> Fields)
    {
        public string this[string name] => Fields.GetValueOrDefault(name) ?? "";
    }

    private static DateTimeOffset Micro(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value / 1000);

    /// <summary>Un objet JSON par ligne. Un champ qui n'est pas du texte y est un tableau ou null : il est ignoré.</summary>
    internal static List<Line> Lines(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l =>
    {
        using var json = JsonDocument.Parse(l);
        var fields = json.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!);
        return new Line(Micro(long.Parse(fields["__REALTIME_TIMESTAMP"], CultureInfo.InvariantCulture)), fields);
    })];

    /// <summary>Un arrêt normal laisse toujours une trace avant la fin de sa session. Sans elle, le PC s'est coupé, figé ou a été éteint de force.</summary>
    internal static IEnumerable<PcEvent> Crashes(IReadOnlyList<Boot> boots, IReadOnlyList<Line> marks, DateTimeOffset since)
    {
        var ordered = boots.OrderBy(b => b.First).ToList();
        for (var i = 0; i < ordered.Count - 1; i++) // la dernière session est celle en cours
        {
            var boot = ordered[i];
            var own = marks.Where(m => m["_BOOT_ID"] == boot.Id).ToList();
            if (boot.Last < since || own.Any(m => m["MESSAGE_ID"] is Shutdown or UnitStarted)) continue;
            var asleep = own.Where(m => m["MESSAGE_ID"] is Sleep or Wake).MaxBy(m => m.Time)?["MESSAGE_ID"] == Sleep;
            var next = ordered[i + 1].First;
            yield return new(boot.Last, EventKind.Crash, boot.Id, "", "", "systemd-journald", Crash: new(0, [], next < boot.Last ? boot.Last : next, Asleep: asleep));
        }
    }

    internal static List<PcEvent> Messages(IReadOnlyList<Line> marks, IReadOnlyList<Line> kernel)
    {
        var events = new List<PcEvent>();
        foreach (var m in marks)
        {
            var key = $"{m["_BOOT_ID"]}|{m.Time.ToUnixTimeMilliseconds()}";
            if (m["MESSAGE_ID"] == CoreDump) events.Add(new(m.Time, EventKind.AppCrash, key, m["COREDUMP_COMM"], m["COREDUMP_EXE"], "systemd-coredump", Subject: m["COREDUMP_SIGNAL_NAME"]));
            else if (m["MESSAGE_ID"] == BootDone && m["_PID"] == "1") // les sessions d'utilisateur ont le même message
            {
                var microseconds = new[] { "KERNEL_USEC", "INITRD_USEC", "USERSPACE_USEC" }.Sum(f => long.TryParse(m[f], CultureInfo.InvariantCulture, out var n) ? n : 0);
                if (microseconds > 0) events.Add(new(m.Time, EventKind.Boot, m["_BOOT_ID"], "", "", "systemd", Value: microseconds / 1000.0));
            }
        }
        var physical = new List<(Line Line, EventKind Kind, string Device)>();
        foreach (var line in kernel)
        {
            var text = line["MESSAGE"];
            var key = $"{line["_BOOT_ID"]}|{line.Time.ToUnixTimeMilliseconds()}";
            if (Killed().Match(text) is { Success: true } killed) events.Add(new(line.Time, EventKind.AppCrash, key, killed.Groups["name"].Value, "", "kernel", Subject: "OOM"));
            else if (Fault().Match(text) is { Success: true } fault)
            {
                var name = fault.Groups["name"].Value;
                // systemd-coredump raconte le même plantage, en mieux.
                if (!events.Any(e => e.Proof == "systemd-coredump" && e.Title == name && (e.Time - line.Time).Duration() < TimeSpan.FromSeconds(30)))
                    events.Add(new(line.Time, EventKind.AppCrash, key, name, "", "kernel", Subject: "SIGSEGV"));
            }
            else if (Graphics().Match(text) is { Success: true } graphics)
                events.Add(new(line.Time, EventKind.Display, key, graphics.Groups["driver"].Value is "NVRM" ? "NVIDIA" : graphics.Groups["driver"].Value, text, "kernel"));
            else if (Disk().Match(text) is { Success: true } disk) physical.Add((line, EventKind.Disk, disk.Groups["device"].Value));
            else if (Bus().Match(text) is { Success: true } bus) physical.Add((line, EventKind.Hardware, bus.Groups["device"].Value));
            else if (text.StartsWith("EDAC ", StringComparison.Ordinal)) physical.Add((line, EventKind.Hardware, "EDAC"));
            else if (text.Contains("[Hardware Error]", StringComparison.Ordinal)) physical.Add((line, EventKind.Hardware, "MCE"));
        }
        // Une panne matérielle peut écrire des dizaines de lignes par heure : une seule entrée, avec leur nombre.
        foreach (var hour in physical.GroupBy(p => (p.Kind, p.Device, Hour: p.Line.Time.UtcDateTime.ToString("yyyyMMddHH", CultureInfo.InvariantCulture))))
        {
            var last = hour.MaxBy(p => p.Line.Time).Line;
            events.Add(new(last.Time, hour.Key.Kind, $"{hour.Key.Device}|{hour.Key.Hour}", hour.Key.Device, hour.All(p => Corrected().IsMatch(p.Line["MESSAGE"])) ? "corrected" : "error",
                "kernel", Subject: hour.Key.Device, Value: hour.Count()));
        }
        return events;
    }

    [GeneratedRegex(@"(?<name>[^\s,:()]+)(:[^\s(]+)? \((?<versions>[^)]*)\)")]
    private static partial Regex AptPackage();

    /// <summary>« curl-0:8.18.0-4.fc44.x86_64 ». L'époque 0 n'apprend rien.</summary>
    [GeneratedRegex(@"^(?<name>.+)-(?:0:)?(?<version>[^-]+-[^-]+)\.[^.]+$")]
    private static partial Regex Nevra();

    [GeneratedRegex(@"[Oo]ut of memory: Killed process \d+ \((?<name>.*?)\)")]
    private static partial Regex Killed();

    [GeneratedRegex(@"^(?<name>.+)\[\d+\]: segfault at ")]
    private static partial Regex Fault();

    [GeneratedRegex(@"(?<driver>NVRM): Xid|(?<driver>amdgpu).*ring .* timeout|(?<driver>i915|xe)\b.*GPU HANG")]
    private static partial Regex Graphics();

    [GeneratedRegex(@"I/O error, dev (?<device>[^\s,]+)|^(EXT4-fs error|BTRFS error|XFS) ?\((device )?(?<device>[^)\s:]+)|^nvme (?<device>nvme\d+)")]
    private static partial Regex Disk();

    [GeneratedRegex(@"(?<device>[0-9a-f]{4}:[0-9a-f]{2}:[0-9a-f]{2}\.[0-9a-f]).*PCIe Bus Error")]
    private static partial Regex Bus();

    [GeneratedRegex(@"\b[Cc]orrect(ed|able)\b| CE ")]
    private static partial Regex Corrected();
}
