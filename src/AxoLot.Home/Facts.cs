using System.Globalization;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <param name="Measures">Durées de démarrage et espace libre, pour l'avant/après.</param>
/// <param name="Unread">Journaux que le système a refusé d'ouvrir.</param>
public sealed record FactSheet(List<PcEvent> Events, List<PcEvent> Measures, IReadOnlyList<string> Unread)
{
    public IEnumerable<PcEvent> Crashes => Events.Where(e => e.Kind == EventKind.Crash);

    public CrashStory Explain(PcEvent crash) => CrashStory.Explain(crash, Events, name => HomeModule.Platform.Driver(name).IsMicrosoft);
}

/// <summary>Collecte les faits et les garde dans events.db. Ne modifie rien d'autre.</summary>
public static class Facts
{
    private static readonly Lock Gate = new();
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1), First = TimeSpan.FromDays(365);
    private static (DateTime Time, FactSheet Sheet)? _last;

    private static string Database => Path.Combine(HomeModule.UserData, "events.db");

    /// <param name="force">Relit le système même si la dernière collecte date de moins d'une minute.</param>
    public static FactSheet Read(bool force = false)
    {
        lock (Gate)
        {
            if (!force && _last is { } last && DateTime.UtcNow - last.Time < Fresh) return last.Sheet;
            PulseModule.Platform!.UseSqlite();
            var now = DateTimeOffset.Now;
            var unread = new List<string>();
            using var store = new EventStore(Database);
            // Deux jours de recouvrement : un événement écrit en retard n'est pas perdu, et la clé évite les doublons.
            var since = store.LastCollect?.AddDays(-2) ?? now - First;
            store.Collect([.. HomeModule.Platform.Events(since, unread).Select(Date), .. Heat(since, now), .. Space(now)], HomeModule.Platform.Programs(), now,
                // Sous Linux, le journal peut être illisible un moment, quand le processus admin travaille. Ailleurs, un journal illisible le reste.
                complete: unread.Count == 0 || !OperatingSystem.IsLinux());
            var all = store.Read(DateTimeOffset.UnixEpoch);
            var sheet = new FactSheet(CrashStory.Tidy([.. all.Where(e => e.Kind is not (EventKind.Boot or EventKind.Space)), .. Actions()]),
                [.. all.Where(e => e.Kind is EventKind.Boot or EventKind.Space)], unread);
            _last = (DateTime.UtcNow, sheet);
            return sheet;
        }
    }

    /// <summary>La dernière trace de Windows peut dater de plusieurs minutes. Un relevé d'AxoLot plus récent prouve que le PC tournait encore.</summary>
    private static PcEvent Date(PcEvent e) => e.Crash is { } crash && crash.BootedAt > e.Time
        && SensorArchive.LastTime(HomeModule.UserData, crash.BootedAt) is { } last && last > e.Time ? e with { Time = last } : e;

    /// <summary>Une demande UAC, puis lecture seule des rapports réservés aux administrateurs.</summary>
    public static async Task<(int Dumps, int Boots)> ReadReportsAsync()
    {
        var reports = await HomeModule.Platform.AdminReports!();
        await Task.Run(() =>
        {
            lock (Gate)
            {
                PulseModule.Platform!.UseSqlite();
                using var store = new EventStore(Database);
                store.Add(reports);
                _last = null;
            }
        });
        return (reports.Count(r => r.Kind == EventKind.Dump), reports.Count(r => r.Kind == EventKind.Boot));
    }

    private static IEnumerable<PcEvent> Space(DateTimeOffset now) => HomeModule.Platform.Drives()
        .Select(d => new PcEvent(now, EventKind.Space, $"{d.Name}|{now:yyyyMMddHH}", HomeModule.Label(d), "", "", Value: d.AvailableFreeSpace));

    /// <summary>Actions validées dans AxoLot : elles comptent parmi les changements.</summary>
    private static IEnumerable<PcEvent> Actions() => Checks.Journals().SelectMany(j => j.Recent(2000))
        .Where(e => e.State is ActionState.Verified or ActionState.Purged).GroupBy(e => e.SessionId)
        .Select(s => new PcEvent(s.Min(e => e.CreatedAt), EventKind.Action, s.Key, s.First().Request.Description, "", "AxoLot", Value: s.Count()));

    /// <summary>Minutes passées au-delà du seuil d'alerte, regroupées en épisodes.</summary>
    private static IEnumerable<PcEvent> Heat(DateTimeOffset from, DateTimeOffset to) => SensorArchive
        .Minutes(HomeModule.UserData, from, to, (unit, name) => unit == SensorUnit.Temperature && AlertRule.Default(unit, name) is not null)
        .SelectMany(s => Episodes(s, AlertRule.Default(s.Unit, s.Name)!));

    internal static IEnumerable<PcEvent> Episodes(ArchiveSeries series, AlertRule rule)
    {
        PcEvent? current = null;
        var end = DateTimeOffset.MinValue;
        PcEvent Closed() => current! with { Detail = ((int)(end - current!.Time).TotalMinutes + 1).ToString(CultureInfo.InvariantCulture) };
        foreach (var p in series.Points.Where(p => rule.IsBreached(p.Average)))
        {
            if (current is not null && p.Time - end <= TimeSpan.FromMinutes(5))
                current = current with { Value = Math.Max(current.Value!.Value, p.Max) };
            else
            {
                if (current is not null) yield return Closed();
                current = new(p.Time, EventKind.Heat, $"{series.Id}|{p.Time.ToUnixTimeSeconds()}", $"{series.Hardware}|{series.Name}", "", "AxoPulse", Value: p.Max);
            }
            end = p.Time;
        }
        if (current is not null) yield return Closed();
    }
}

/// <summary>Met les faits en phrases. Une seule rédaction pour les écrans et le carnet.</summary>
public static class FactText
{
    public static string Title(PcEvent e) => e.Kind switch
    {
        EventKind.Crash => e.Crash is { Code: not 0 } crash ? CareText.Format(Strings.CrashBlue, Meaning(crash.Code)) : e.Crash!.PowerButton ? Strings.CrashButton : e.Crash.Dump is not null ? Strings.CrashPanic : Strings.CrashPower,
        EventKind.Heat => string.Join(" · ", e.Title.Split('|').Select(SensorText.Name)),
        EventKind.Action => e.Value > 1 ? $"{e.Title} ({e.Value:0})" : e.Title,
        _ => e.Title.Length > 0 ? e.Title : Strings.FactNoName,
    };

    /// <summary>La preuve est gardée telle que relevée. Seule celle du registre est une phrase.</summary>
    public static string Proof(PcEvent e) => FromRegistry(e) ? Strings.ProofRegistry : e.Proof;

    private static bool FromRegistry(PcEvent e) => e.Proof.StartsWith("Reg", StringComparison.Ordinal);

    public static string Kind(EventKind kind) => CareText.Os("Fact" + kind);

    public static string Detail(PcEvent e) => e.Kind switch
    {
        EventKind.Crash => e.Crash!.Asleep ? Strings.CrashAsleep : e.Crash.Code != 0 ? CareText.Format(Strings.CrashCode, $"0x{e.Crash.Code:X8}", Name(e.Crash.Code)) : e.Detail,
        EventKind.Heat => CareText.Format(Strings.FactHeatDetail, e.Value!, e.Detail),
        EventKind.AppCrash => Exception(e.Subject) + (e.Detail.Length > 0 ? " · " + e.Detail : ""),
        EventKind.Hardware or EventKind.Disk => CareText.Format(Strings.FactHardwareDetail, CareText.Os("Fact_" + e.Detail), e.Value ?? 1) + (e.Subject.Length > 0 && e.Subject != e.Title ? " · " + e.Subject : ""),
        EventKind.ProgramRemoved when e.DayOnly => CareText.Format(Strings.FactRemovedDetail, e.Detail),
        _ => e.Detail,
    };

    /// <summary>Heure exacte si le rapport la donne, sinon l'intervalle prouvé.</summary>
    public static string CrashTime(PcEvent e)
    {
        var (from, to) = (e.Time.LocalDateTime, e.Crash!.BootedAt.LocalDateTime);
        return e.Crash.Exact || from >= to ? CareText.Format(Strings.CrashDate, from)
            : CareText.Format(from.Date == to.Date ? Strings.CrashBetween : Strings.CrashBetweenDays, from, to);
    }

    public static string When(PcEvent e) => e.DayOnly ? CareText.Format("{0:d}", e.Time.LocalDateTime) : CareText.Format("{0:d} {0:HH:mm}", e.Time.LocalDateTime);

    public static string Meaning(uint code) => StopCode.All.ContainsKey(code) ? CareText.Get($"Stop_{code:X}") : Strings.StopUnknown;

    public static string Name(uint code) => StopCode.All.TryGetValue(code, out var known) ? known.Name : Strings.StopNoName;

    /// <summary>Codes NTSTATUS les plus courants. Un code inconnu est montré tel quel.</summary>
    public static string Exception(string code) => Strings.ResourceManager.GetString("Exception_" + code) is { } text ? $"{text} ({Shown(code)})" : Shown(code);

    /// <summary>Windows donne un nombre, Linux le nom d'un signal.</summary>
    private static string Shown(string code) => code.Length == 8 && code.All(char.IsAsciiHexDigit) ? "0x" + code : code;

    public static string Cause(CrashStory story) => story.Driver is { } driver
        ? CareText.Format(CareText.Os("CauseNamed"), Describe(driver))
        : CareText.Os("Cause" + story.Family) + (story.Family == CrashFamily.Power && story.Confidence == Confidence.Medium ? " " + Strings.CauseWithTrace : "");

    public static string Advice(CrashStory story) => CareText.Os("Advice" + (story.Driver is null ? story.Family : CrashFamily.Driver));

    public static string Trust(Confidence confidence) => CareText.Get("Trust" + confidence);

    /// <summary>Pilote changé peu avant la panne, retrouvé par le nom de son fichier.</summary>
    public static PcEvent? Change(CrashStory story) => story.Driver is { } driver
        ? story.Nearby.FirstOrDefault(e => e.Kind == EventKind.Driver && e.Subject.Split('|').Contains(driver)) : null;

    /// <summary>Ce qui soutient l'explication, la preuve la plus forte en tête.</summary>
    public static List<string> Evidence(CrashStory story)
    {
        var crash = story.Crash.Crash!;
        var lines = new List<string>();
        if (crash.Driver is { } driver) lines.Add(CareText.Format(story.Driver is null ? Strings.ProofWindowsDriver : CareText.Os("ProofDriver"), Describe(driver), crash.Dump ?? ""));
        else if (crash.Exact) lines.Add(Strings.ProofNoDriver);
        else if (StopCode.AddressParameter(crash.Code) is not null) lines.Add(Strings.ProofNeedsAdmin);
        if (Change(story) is { } change) lines.Add(CareText.Format(Strings.ProofDriverChanged, When(change), Title(change)));
        if (crash.Code != 0)
            lines.Add(CareText.Format(Strings.ProofCode, $"0x{crash.Code:X8}", Name(crash.Code), string.Join(", ", crash.Parameters.Select(p => $"0x{p:X}"))));
        else if (story.Family == CrashFamily.Panic) lines.Add(CareText.Format(Strings.ProofPanic, crash.Dump!, story.Crash.Detail));
        else lines.Add(crash.PowerButton ? Strings.ProofButton : CareText.Os("ProofNoCode"));
        if (crash.Asleep) lines.Add(Strings.CrashAsleep);
        lines.AddRange(story.Evidence.Select(e => $"{When(e)} · {Kind(e.Kind)} · {Title(e)} · {Detail(e)}"));
        lines.Add(CareText.Format(Strings.ProofSource, story.Crash.Proof, CareText.Format("{0:d} {0:HH:mm:ss}", crash.BootedAt.LocalDateTime)));
        return lines;
    }

    private static string Describe(string driver)
    {
        var file = HomeModule.Platform.Driver(driver);
        var facts = string.Join(", ", new[] { file.Description, file.Company, file.Version }.Where(t => !string.IsNullOrEmpty(t)));
        return facts.Length == 0 ? CareText.Format(Strings.DriverGone, driver) : $"{driver} ({facts})";
    }
}
