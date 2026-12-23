using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Du plus grave au plus rassurant : cet ordre est celui de l'accueil.</summary>
public enum CheckState { Important, Warning, Advice, Unavailable, Ok }

public enum Destination { None, Cleaning, Startup, Disk, History, Pulse, WindowsUpdate, Security, Crashes, Wear, Quarantine }

/// <param name="Proof">Mesure et seuil qui justifient l'état : jamais de note globale.</param>
public sealed record Check(CheckState State, string Title, string Proof, Destination Open = Destination.None);

/// <summary>Constats de l'accueil. Tout est en lecture seule, sans droits admin ni accès réseau.</summary>
public static class Checks
{
    private const long WorthCleaning = 500L * 1024 * 1024;
    private const int ManyErrors = 10, ManyHeats = 3;

    /// <summary>Chaque contrôle est indépendant : un échec s'affiche « non vérifié » sans bloquer les autres.</summary>
    public static IReadOnlyList<(string Name, Func<IEnumerable<Check>> Run)> All =>
    [
        (Strings.CheckDisk, () =>
        {
            var drives = HomeModule.Platform.Drives().ToList();
            StorageLog.Record(drives, DateTimeOffset.Now);
            return drives.Select(d => Disk(HomeModule.Label(d), d.TotalFreeSpace, d.TotalSize));
        }),
        .. HomeModule.Platform.Checks,
        (Strings.CheckStartup, () => Startup(CareModule.Platform.Startup())),
        (Strings.History, ReadJournals),
        (Strings.CrashTab, () =>
        {
            var facts = Facts.Read();
            return Crashes(facts.Crashes, DateTimeOffset.Now).Concat(Hardware(facts.Events, DateTimeOffset.Now));
        }),
        (Strings.WearTab, () => WearData.Checks(WearData.Read(DateTimeOffset.Now, cooling: false))),
        (Strings.CleanTab, () =>
        {
            var files = CareModule.Platform.Rules.Where(r => r.Selected).SelectMany(CareModule.Platform.Scan).ToList();
            return [Cleaning(files.Count, files.Sum(f => f.Size))];
        }),
    ];

    /// <summary>Tous les contrôles, pour le carnet de santé.</summary>
    internal static IEnumerable<Check> RunAll() => All.SelectMany(c =>
    {
        try { return c.Run().ToArray(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return [new(CheckState.Unavailable, c.Name, e.Message)]; }
    });

    /// <summary>Sept jours : au-delà, une panne déjà lue ne mérite plus une alerte.</summary>
    internal static IEnumerable<Check> Crashes(IEnumerable<PcEvent> crashes, DateTimeOffset now)
    {
        var recent = crashes.Where(c => c.Time > now.AddDays(-7)).ToList();
        yield return recent.Count == 0
            ? new(CheckState.Ok, Strings.CheckCrashOk, CareText.Os("CheckCrashOkProof"), Destination.Crashes)
            : new(recent.Count > 1 ? CheckState.Important : CheckState.Warning, CareText.Format(Strings.CheckCrash, recent.Count),
                $"{FactText.When(recent[0])} · {FactText.Title(recent[0])}", Destination.Crashes);
    }

    /// <summary>
    /// Alertes qui n'ont rien interrompu, mais qui se répètent. Aucune source ne fixe ces seuils :
    /// ce sont des choix d'AxoLot, toujours écrits dans la preuve. Une erreur de disque peut venir d'une clé USB retirée trop tôt.
    /// </summary>
    internal static IEnumerable<Check> Hardware(IEnumerable<PcEvent> events, DateTimeOffset now)
    {
        var recent = events.Where(e => e.Time > now.AddDays(-7)).ToList();
        var checks = new List<Check>();
        foreach (var group in recent.Where(e => e.Kind is EventKind.Hardware or EventKind.Disk).GroupBy(e => (Title: FactText.Title(e), Fatal: e.Kind == EventKind.Hardware && e.Detail == "error")))
        {
            var (count, last) = (group.Sum(e => e.Value ?? 1), FactText.When(group.MaxBy(e => e.Time)!));
            if (group.Key.Fatal) checks.Add(new(CheckState.Warning, CareText.Format(Strings.CheckHardwareError, group.Key.Title), CareText.Format(Strings.CheckHardwareErrorProof, count, last), Destination.Crashes));
            else if (count >= ManyErrors) checks.Add(new(CheckState.Advice, CareText.Format(Strings.CheckHardware, group.Key.Title), 
                CareText.Format(group.Any(e => e.Detail == "error") ? Strings.CheckHardwareErrorProof : Strings.CheckHardwareProof, count, last, ManyErrors), Destination.Crashes));
        }
        foreach (var group in recent.Where(e => e.Kind == EventKind.Heat).GroupBy(FactText.Title).Where(g => g.Count() >= ManyHeats))
            checks.Add(new(CheckState.Advice, CareText.Format(Strings.CheckHeat, group.Key), CareText.Format(Strings.CheckHeatProof, group.Count(), group.Max(e => e.Value ?? 0), ManyHeats), Destination.Crashes));
        return checks.Count > 0 ? checks : [new(CheckState.Ok, Strings.CheckHardwareOk, CareText.Format(Strings.CheckHardwareOkProof, ManyErrors, ManyHeats), Destination.Crashes)];
    }

    internal static Check Disk(string name, long free, long total)
    {
        var share = (double)free / total;
        var proof = CareText.Format(Strings.CheckDiskProof, CareText.Size(free), CareText.Size(total), share);
        return share >= 0.10
            ? new(CheckState.Ok, CareText.Format(Strings.CheckDiskOk, name), proof, Destination.Disk)
            : new(share < 0.05 ? CheckState.Important : CheckState.Warning, CareText.Format(Strings.CheckDiskLow, name), proof, Destination.Disk);
    }

    internal static IEnumerable<Check> Startup(IReadOnlyList<StartupProgram> programs)
    {
        var active = programs.Where(p => p.Enabled).ToList();
        var altered = active.Where(p => p.Signature == SignatureState.Invalid).ToList();
        var missing = active.Where(p => p is { File: not null, FileExists: false }).ToList();
        if (altered.Count > 0) yield return new(CheckState.Important, Strings.CheckStartupAltered, Names(altered), Destination.Startup);
        if (missing.Count > 0) yield return new(CheckState.Advice, Strings.CheckStartupMissing, Names(missing), Destination.Startup);
        if (altered.Count + missing.Count == 0)
            yield return new(CheckState.Ok, Strings.CheckStartupOk,
                CareText.Format(CareText.Os("CheckStartupProof"), active.Count, active.Count(p => p.Signature != SignatureState.Valid)), Destination.Startup);

        static string Names(List<StartupProgram> list) => string.Join("\n", list.Select(p => $"{p.Name}{Strings.Colon}{p.File}"));
    }

    internal static Check Cleaning(int files, long size)
    {
        var worth = size >= WorthCleaning; // en dessous, le gain ne vaut pas un conseil
        return new(worth ? CheckState.Advice : CheckState.Ok, worth ? CareText.Format(Strings.CheckClean, CareText.Size(size)) : Strings.CheckCleanOk,
            CareText.Format(Strings.CheckCleanProof, files, CareText.Size(size), CareText.Size(WorthCleaning)), Destination.Cleaning);
    }

    private static IEnumerable<Check> ReadJournals() => History([.. Journals().SelectMany(j =>
        j.WithStates(ActionState.Conflict, ActionState.Prepared, ActionState.Undoing, ActionState.Purging, ActionState.Verified))], DateTimeOffset.Now);

    /// <summary>Journal de l'utilisateur et journal administrateur, s'ils existent.</summary>
    internal static List<Journal> Journals()
    {
        PulseModule.Platform!.UseSqlite();
        var path = Path.Combine(HomeModule.UserData, "journal.db");
        var journals = new List<Journal>();
        if (File.Exists(path)) journals.Add(new(path, readOnly: true));
        if (CareModule.Platform.AdminJournal() is { } admin) journals.Add(admin);
        return journals;
    }

    internal static IEnumerable<Check> History(IReadOnlyList<JournalEntry> entries, DateTimeOffset now)
    {
        var conflicts = entries.Count(e => e.State == ActionState.Conflict && e.Reversibility != Reversibility.None);
        var pending = entries.Count(e => e.State is ActionState.Prepared or ActionState.Undoing or ActionState.Purging);
        var kept = entries.Where(e => e.CanPurge).ToList();
        var old = kept.Where(e => e.CreatedAt < now.AddDays(-7)).ToList();
        if (conflicts > 0) yield return new(CheckState.Warning, Strings.CheckConflict, CareText.Format(Strings.CheckConflictProof, conflicts), Destination.History);
        if (pending > 0) yield return new(CheckState.Warning, Strings.CheckPending, CareText.Format(Strings.CheckPendingProof, pending), Destination.History);
        if (old.Count > 0)
            yield return new(CheckState.Advice, CareText.Format(Strings.CheckQuarantine, CareText.Size(old.Sum(e => e.Size))),
                CareText.Format(Strings.CheckQuarantineProof, old.Count), Destination.Quarantine);
        if (conflicts + pending + old.Count == 0)
            yield return new(CheckState.Ok, Strings.CheckHistoryOk, kept.Count == 0 ? Strings.QuarantineEmpty
                : CareText.Format(Strings.QuarantineSize, kept.Count, CareText.Size(kept.Sum(e => e.Size))), Destination.History);
    }

    /// <param name="ruleOf">Seuil choisi par l'utilisateur, ou celui d'AxoPulse.</param>
    internal static IEnumerable<Check> Sensors(IReadOnlyList<SensorState> sensors, Func<Reading, AlertRule?> ruleOf, bool full, bool gpuPaused)
    {
        if (sensors.Count == 0)
        {
            yield return new(CheckState.Unavailable, Strings.Pulse, Strings.PulseStarting, Destination.Pulse);
            yield break;
        }
        var temperatures = new HashSet<HardwareKind>();
        foreach (var sensor in sensors)
        {
            var reading = sensor.Reading;
            if (reading.Value is not { } value) continue;
            if (reading.Unit == SensorUnit.Temperature) temperatures.Add(reading.Kind);
            if (ruleOf(reading) is not { } rule) continue;
            var state = sensor.Alert.Active ? CheckState.Important : rule.IsBreached(value) ? CheckState.Warning : CheckState.Ok;
            yield return new(state, $"{SensorText.Name(reading.Hardware)} · {SensorText.Name(reading.Name)}",
                SensorText.Format(Strings.CheckSensorProof, SensorText.Value(reading.Unit, value), SensorText.Threshold(rule, reading.Unit), rule.Seconds), Destination.Pulse);
        }
        foreach (var kind in new[] { HardwareKind.Cpu, HardwareKind.Gpu, HardwareKind.Storage }.Where(k => !temperatures.Contains(k)))
            yield return new(CheckState.Unavailable, SensorText.Format(Strings.CheckNoTemperature, SensorText.Kind(kind)),
                kind == HardwareKind.Gpu && gpuPaused ? Strings.PulseGpuPaused : full ? CareText.Os("CheckNoSensor") : Strings.CheckNeedsFull, Destination.Pulse);
    }
}
