using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Home;

/// <summary>Du plus grave au plus rassurant : cet ordre est celui de l'accueil.</summary>
public enum CheckState { Important, Warning, Advice, Unavailable, Ok }

public enum Destination { None, Cleaning, Startup, Disk, History, Pulse, WindowsUpdate, Security, Crashes, Wear }

/// <param name="Proof">Mesure et seuil qui justifient l'état : jamais de note globale.</param>
public sealed record Check(CheckState State, string Title, string Proof, Destination Open = Destination.None);

/// <summary>Constats de l'accueil. Tout est en lecture seule, sans droits admin ni accès réseau.</summary>
public static class Checks
{
    private const long WorthCleaning = 500L * 1024 * 1024;

    /// <summary>Chaque contrôle est indépendant : un échec s'affiche « non vérifié » sans bloquer les autres.</summary>
    public static IReadOnlyList<(string Name, Func<IEnumerable<Check>> Run)> All { get; } =
    [
        (Strings.CheckDisk, () => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => Disk(d.Name, d.TotalFreeSpace, d.TotalSize))),
        (Strings.CheckWindows, () => [Support(WindowsSupport.Current(), DateOnly.FromDateTime(DateTime.Now), WindowsSupport.PinnedVersion())]),
        (Strings.SecurityTab, () => Security([.. SecurityStatus.Read().Where(i => i.Id != "Support")])),
        (Strings.CheckStartup, () => Startup(StartupPrograms.Read())),
        (Strings.History, ReadJournals),
        (Strings.CrashTab, () => Crashes(Facts.Read().Crashes, DateTimeOffset.Now)),
        (Strings.WearTab, () => WearData.Checks(WearData.Read(DateTimeOffset.Now, cooling: false))),
        (Strings.CleanTab, () =>
        {
            var files = CleaningRule.All.Where(r => r.Selected).SelectMany(r => CleaningScanner.Scan(r)).ToList();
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
            ? new(CheckState.Ok, Strings.CheckCrashOk, Strings.CheckCrashOkProof, Destination.Crashes)
            : new(recent.Count > 1 ? CheckState.Important : CheckState.Warning, CareText.Format(Strings.CheckCrash, recent.Count),
                $"{FactText.When(recent[0])} · {FactText.Title(recent[0])}", Destination.Crashes);
    }

    internal static Check Disk(string name, long free, long total)
    {
        var share = (double)free / total;
        var proof = CareText.Format(Strings.CheckDiskProof, CareText.Size(free), CareText.Size(total), share);
        return share >= 0.10
            ? new(CheckState.Ok, CareText.Format(Strings.CheckDiskOk, name), proof, Destination.Disk)
            : new(share < 0.05 ? CheckState.Important : CheckState.Warning, CareText.Format(Strings.CheckDiskLow, name), proof, Destination.Disk);
    }

    internal static Check Support(WindowsSupport windows, DateOnly today, string? pinned = null)
    {
        if (windows.End is not { } end) return new(CheckState.Unavailable, Strings.CheckWindows, CareText.Format(Strings.CheckWindowsUnknown, windows.Name));
        var proof = CareText.Format(Strings.CheckWindowsProof, windows.Name, end.ToDateTime(default), WindowsSupport.Source);
        // Sans ce rappel, « Ouvrir Windows Update » mènerait à un écran qui ne propose rien.
        if (pinned is not null && today.AddDays(60) > end) proof += "\n" + CareText.Format(Strings.CheckWindowsPinned, pinned);
        if (today > end)
        {
            // Une inscription aux mises à jour étendues n'est pas visible d'ici : le doute est écrit plutôt que tranché.
            var extended = windows.IsWindows10 && today <= WindowsSupport.ExtendedEnd;
            return new(extended ? CheckState.Warning : CheckState.Important, CareText.Format(Strings.CheckWindowsEnded, windows.Name),
                extended ? proof + "\n" + CareText.Format(Strings.CheckWindowsExtended, WindowsSupport.ExtendedEnd.ToDateTime(default)) : proof, Destination.WindowsUpdate);
        }
        return today.AddDays(60) > end
            ? new(CheckState.Advice, CareText.Format(Strings.CheckWindowsSoon, windows.Name), proof, Destination.WindowsUpdate)
            : new(CheckState.Ok, CareText.Format(Strings.CheckWindowsOk, windows.Name), proof);
    }

    /// <summary>Un état inconnu reste « non vérifié ». Le chiffrement et le démarrage sécurisé sont des conseils : bien des PC fixes s'en passent.</summary>
    internal static IEnumerable<Check> Security(IReadOnlyList<SecurityItem> items) => items.Select(item => new Check(item.State switch
    {
        SecurityState.Good => CheckState.Ok,
        SecurityState.Unknown => CheckState.Unavailable,
        _ => item.Id switch
        {
            "Antivirus" or "Firewall" or "Uac" => CheckState.Important,
            "Encryption" or "SecureBoot" or "Restart" => CheckState.Advice,
            _ => CheckState.Warning,
        },
    }, SecurityView.Title(item), SecurityView.Text(item), Destination.Security));

    internal static IEnumerable<Check> Startup(IReadOnlyList<StartupProgram> programs)
    {
        var active = programs.Where(p => p.Enabled).ToList();
        var altered = active.Where(p => p.Signature == SignatureState.Invalid).ToList();
        var missing = active.Where(p => p is { File: not null, FileExists: false }).ToList();
        if (altered.Count > 0) yield return new(CheckState.Important, Strings.CheckStartupAltered, Names(altered), Destination.Startup);
        if (missing.Count > 0) yield return new(CheckState.Advice, Strings.CheckStartupMissing, Names(missing), Destination.Startup);
        if (altered.Count + missing.Count == 0)
            yield return new(CheckState.Ok, Strings.CheckStartupOk,
                CareText.Format(Strings.CheckStartupProof, active.Count, active.Count(p => p.Signature != SignatureState.Valid)), Destination.Startup);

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
        WindowsSafety.UseWindowsSqlite();
        var path = Path.Combine(WindowsSafety.UserData, "journal.db");
        var journals = new List<Journal>();
        if (File.Exists(path)) journals.Add(new(path, readOnly: true));
        if (WindowsSafety.OpenAdminJournal() is { } admin) journals.Add(admin);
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
                CareText.Format(Strings.CheckQuarantineProof, old.Count), Destination.History);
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
                kind == HardwareKind.Gpu && gpuPaused ? Strings.PulseGpuPaused : full ? Strings.CheckNoSensor : Strings.CheckNeedsFull, Destination.Pulse);
    }
}
