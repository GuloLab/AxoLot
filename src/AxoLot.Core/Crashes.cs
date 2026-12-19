namespace AxoLot.Core;

/// <summary>Famille de cause annoncée par le code d'arrêt, d'après sa page officielle.</summary>
public enum CrashFamily { Driver, Graphics, Hardware, Memory, Disk, System, Manual, PowerButton, Power, Unknown, Panic }

public enum Confidence { Low, Medium, High }

/// <param name="Slug">Page de la référence officielle.</param>
public sealed record StopCode(uint Code, string Name, CrashFamily Family, string Slug)
{
    public const string Reference = "https://learn.microsoft.com/windows-hardware/drivers/debugger/";
    public string Source => Reference + Slug;

    /// <summary>Codes décrits par Microsoft. La famille reprend la cause donnée par chaque page, sans la préciser.</summary>
    public static IReadOnlyDictionary<uint, StopCode> All { get; } = new StopCode[]
    {
        new(0x0A, "IRQL_NOT_LESS_OR_EQUAL", CrashFamily.Driver, "bug-check-0xa--irql-not-less-or-equal"),
        new(0x19, "BAD_POOL_HEADER", CrashFamily.Memory, "bug-check-0x19--bad-pool-header"),
        new(0x1A, "MEMORY_MANAGEMENT", CrashFamily.Memory, "bug-check-0x1a--memory-management"),
        new(0x1E, "KMODE_EXCEPTION_NOT_HANDLED", CrashFamily.Driver, "bug-check-0x1e--kmode-exception-not-handled"),
        new(0x24, "NTFS_FILE_SYSTEM", CrashFamily.Disk, "bug-check-0x24--ntfs-file-system"),
        new(0x3B, "SYSTEM_SERVICE_EXCEPTION", CrashFamily.Driver, "bug-check-0x3b--system-service-exception"),
        new(0x4E, "PFN_LIST_CORRUPT", CrashFamily.Memory, "bug-check-0x4e--pfn-list-corrupt"),
        new(0x50, "PAGE_FAULT_IN_NONPAGED_AREA", CrashFamily.Memory, "bug-check-0x50--page-fault-in-nonpaged-area"),
        new(0x77, "KERNEL_STACK_INPAGE_ERROR", CrashFamily.Disk, "bug-check-0x77--kernel-stack-inpage-error"),
        new(0x7A, "KERNEL_DATA_INPAGE_ERROR", CrashFamily.Disk, "bug-check-0x7a--kernel-data-inpage-error"),
        new(0x7B, "INACCESSIBLE_BOOT_DEVICE", CrashFamily.Disk, "bug-check-0x7b--inaccessible-boot-device"),
        new(0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", CrashFamily.Driver, "bug-check-0x7e--system-thread-exception-not-handled"),
        new(0x7F, "UNEXPECTED_KERNEL_MODE_TRAP", CrashFamily.Hardware, "bug-check-0x7f--unexpected-kernel-mode-trap"),
        new(0x80, "NMI_HARDWARE_FAILURE", CrashFamily.Hardware, "bug-check-0x80--nmi-hardware-failure"),
        new(0x9C, "MACHINE_CHECK_EXCEPTION", CrashFamily.Hardware, "bug-check-0x9c--machine-check-exception"),
        new(0x9F, "DRIVER_POWER_STATE_FAILURE", CrashFamily.Driver, "bug-check-0x9f--driver-power-state-failure"),
        new(0xC2, "BAD_POOL_CALLER", CrashFamily.Driver, "bug-check-0xc2--bad-pool-caller"),
        new(0xC4, "DRIVER_VERIFIER_DETECTED_VIOLATION", CrashFamily.Driver, "bug-check-0xc4--driver-verifier-detected-violation"),
        new(0xC5, "DRIVER_CORRUPTED_EXPOOL", CrashFamily.Driver, "bug-check-0xc5--driver-corrupted-expool"),
        new(0xD1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", CrashFamily.Driver, "bug-check-0xd1--driver-irql-not-less-or-equal"),
        new(0xE2, "MANUALLY_INITIATED_CRASH", CrashFamily.Manual, "bug-check-0xe2--manually-initiated-crash"),
        new(0xEF, "CRITICAL_PROCESS_DIED", CrashFamily.System, "bug-check-0xef--critical-process-died"),
        new(0xF4, "CRITICAL_OBJECT_TERMINATION", CrashFamily.System, "bug-check-0xf4--critical-object-termination"),
        new(0xF7, "DRIVER_OVERRAN_STACK_BUFFER", CrashFamily.Driver, "bug-check-0xf7--driver-overran-stack-buffer"),
        new(0x101, "CLOCK_WATCHDOG_TIMEOUT", CrashFamily.Hardware, "bug-check-0x101---clock-watchdog-timeout"),
        new(0x109, "CRITICAL_STRUCTURE_CORRUPTION", CrashFamily.Memory, "bug-check-0x109---critical-structure-corruption"),
        new(0x10D, "WDF_VIOLATION", CrashFamily.Driver, "bug-check-0x10d---wdf-violation"),
        new(0x10E, "VIDEO_MEMORY_MANAGEMENT_INTERNAL", CrashFamily.Graphics, "bug-check-0x10e---video-memory-management-internal"),
        new(0x113, "VIDEO_DXGKRNL_FATAL_ERROR", CrashFamily.Graphics, "bug-check-0x113---video-dxgkrnl-fatal-error"),
        new(0x116, "VIDEO_TDR_FAILURE", CrashFamily.Graphics, "bug-check-0x116---video-tdr-failure"),
        new(0x117, "VIDEO_TDR_TIMEOUT_DETECTED", CrashFamily.Graphics, "bug-check-0x117---video-tdr-timeout-detected"),
        new(0x119, "VIDEO_SCHEDULER_INTERNAL_ERROR", CrashFamily.Graphics, "bug-check-0x119---video-scheduler-internal-error"),
        new(0x124, "WHEA_UNCORRECTABLE_ERROR", CrashFamily.Hardware, "bug-check-0x124---whea-uncorrectable-error"),
        new(0x12B, "FAULTY_HARDWARE_CORRUPTED_PAGE", CrashFamily.Hardware, "bug-check-0x12b---faulty-hardware-corrupted-page"),
        new(0x133, "DPC_WATCHDOG_VIOLATION", CrashFamily.Driver, "bug-check-0x133-dpc-watchdog-violation"),
        new(0x139, "KERNEL_SECURITY_CHECK_FAILURE", CrashFamily.Memory, "bug-check-0x139--kernel-security-check-failure"),
        new(0x13A, "KERNEL_MODE_HEAP_CORRUPTION", CrashFamily.Memory, "bug-check-0x13a--kernel-mode-heap-corruption"),
        new(0x144, "BUGCODE_USB3_DRIVER", CrashFamily.Driver, "bug-check-0x144--bugcode-usb3-driver"),
        new(0x154, "UNEXPECTED_STORE_EXCEPTION", CrashFamily.Disk, "bug-check-0x154--unexpected-store-exception"),
        new(0x1000007E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED_M", CrashFamily.Driver, "bug-check-0x1000007e--system-thread-exception-not-handled-m"),
        new(0xC000021A, "WINLOGON_FATAL_ERROR", CrashFamily.System, "bug-check-0xc000021a--winlogin-fatal-error"),
    }.ToDictionary(c => c.Code);

    /// <summary>Rang du paramètre qui contient l'adresse du code fautif, quand la page officielle le dit.</summary>
    public static int? AddressParameter(uint code) => code switch
    {
        0x0A or 0xC5 or 0xD1 => 3,
        0x50 => 2,
        0x1E or 0x3B or 0x7E or 0x1000007E or 0x116 or 0x117 => 1,
        _ => null,
    };
}

/// <param name="Driver">Pilote nommé par le rapport de Windows, hors composants de Microsoft.</param>
/// <param name="Evidence">Faits directs, au moment de la panne.</param>
/// <param name="Nearby">Changements des jours précédents : une proximité, jamais une preuve.</param>
public sealed record CrashStory(PcEvent Crash, StopCode? Code, CrashFamily Family, Confidence Confidence, string? Driver,
    IReadOnlyList<PcEvent> Evidence, IReadOnlyList<PcEvent> Nearby)
{
    public static readonly TimeSpan NearbySpan = TimeSpan.FromDays(7);
    private static readonly TimeSpan Before = TimeSpan.FromHours(1), After = TimeSpan.FromMinutes(30);

    /// <param name="isMicrosoft">Windows détecte souvent l'erreur d'un autre : y trouver l'adresse n'accuse personne.</param>
    public static CrashStory Explain(PcEvent crash, IReadOnlyList<PcEvent> events, Func<string, bool> isMicrosoft)
    {
        var info = crash.Crash!;
        var code = StopCode.All.GetValueOrDefault(info.Code);
        var family = code?.Family ?? (info.Code != 0 ? CrashFamily.Unknown : info.PowerButton ? CrashFamily.PowerButton : info.Dump is not null ? CrashFamily.Panic : CrashFamily.Power);
        var driver = info.Driver is { } named && !isMicrosoft(named) ? named : null;
        var evidence = events.Where(e => e.Kind is EventKind.Hardware or EventKind.Disk or EventKind.Display or EventKind.Heat
            && e.Time >= crash.Time - Before && e.Time <= info.BootedAt + After).OrderBy(e => e.Time).ToList();
        var nearby = events.Where(e => e.IsChange && e.Time >= (e.DayOnly ? (crash.Time - NearbySpan).Date : crash.Time - NearbySpan) && e.Time <= (info.Exact ? crash.Time : info.BootedAt))
            .OrderByDescending(e => e.Time).ToList();

        // La confiance ne monte qu'avec une preuve directe. Un changement proche ne compte pas.
        bool Seen(EventKind kind) => evidence.Any(e => e.Kind == kind);
        var confidence = family switch
        {
            // Sous macOS, le rapport cite les extensions présentes sur le chemin de l'erreur, pas la coupable.
            CrashFamily.Panic => Confidence.Medium,
            _ when driver is not null => Confidence.High,
            CrashFamily.Manual or CrashFamily.PowerButton => Confidence.High,
            CrashFamily.Hardware => Seen(EventKind.Hardware) ? Confidence.High : Confidence.Medium,
            CrashFamily.Disk => Seen(EventKind.Disk) ? Confidence.High : Confidence.Medium,
            CrashFamily.Graphics => Seen(EventKind.Display) ? Confidence.High : Confidence.Medium,
            CrashFamily.Driver => Confidence.Medium,
            CrashFamily.Power => Seen(EventKind.Heat) || Seen(EventKind.Hardware) ? Confidence.Medium : Confidence.Low,
            _ => Confidence.Low,
        };
        return new(crash, code, family, confidence, driver, evidence, nearby);
    }

    /// <summary>Rattache chaque rapport à sa panne et retire les doublons entre sources.</summary>
    public static List<PcEvent> Tidy(IReadOnlyList<PcEvent> events)
    {
        var dumps = events.Where(e => e.Kind == EventKind.Dump).ToList();
        var result = new List<PcEvent>();
        foreach (var e in events.Where(e => e.Kind != EventKind.Dump))
        {
            if (e.Crash is { } crash)
            {
                // Windows n'a pas toujours fini d'écrire le journal : le rapport fait foi pour l'heure et le code.
                var dump = dumps.FirstOrDefault(d => (crash.Code == 0 || d.Crash!.Code == crash.Code)
                    && d.Time <= crash.BootedAt && d.Time >= e.Time.AddMinutes(-10) && crash.BootedAt - d.Time < TimeSpan.FromDays(1));
                if (dump is not null) dumps.Remove(dump);
                result.Add(dump is null ? e : e with
                {
                    Time = dump.Time, Proof = $"{e.Proof} · {dump.Title}",
                    Crash = crash with { Code = dump.Crash!.Code, Parameters = dump.Crash.Parameters, Driver = dump.Crash.Driver, Dump = dump.Title, Exact = true },
                });
                continue;
            }
            var fromMsi = e.Proof.StartsWith("MsiInstaller", StringComparison.Ordinal);
            if (fromMsi && events.Any(o => o != e && o.Subject == e.Subject && (
                // Même installation vue dans le registre, ou ancienne version retirée par une mise à jour.
                o.Kind is EventKind.Program or EventKind.ProgramUpdated && (o.Time - e.Time).Duration() < TimeSpan.FromMinutes(10) && (!o.Proof.StartsWith("MsiInstaller", StringComparison.Ordinal) || e.Kind == EventKind.ProgramRemoved)
                || o.Kind == e.Kind && o.Time.ToLocalTime().Date == e.Time.ToLocalTime().Date && !o.Proof.StartsWith("MsiInstaller", StringComparison.Ordinal)))) continue;
            result.Add(e);
        }
        result.AddRange(dumps.Select(d => d with { Kind = EventKind.Crash, Proof = d.Title })); // journal effacé, rapport encore là
        return [.. result.OrderByDescending(e => e.Time)];
    }
}

/// <param name="Before">null quand il n'y a pas assez de mesures.</param>
/// <param name="BeforeCount">Nombre de mesures derrière la valeur.</param>
public sealed record Comparison(double? Before, double? After, int BeforeCount, int AfterCount);

/// <summary>Compare des mesures réelles autour d'une date. Sans mesure des deux côtés, il n'y a pas de résultat.</summary>
public static class BeforeAfter
{
    public const int EnoughMinutes = 10;
    public static readonly (int From, int To)[] Loads = [(0, 10), (10, 30), (30, 60), (60, 101)];

    public static Comparison Compare(IEnumerable<PcEvent> values, DateTimeOffset at, TimeSpan span)
    {
        var all = values.Where(v => v.Value is not null && v.Time >= at - span && v.Time <= at + span).ToList();
        var (before, after) = (all.Where(v => v.Time < at).Select(v => v.Value!.Value).ToList(), all.Where(v => v.Time >= at).Select(v => v.Value!.Value).ToList());
        return new(Median(before), Median(after), before.Count, after.Count);
    }

    /// <summary>Espace libre : dernier relevé avant, premier relevé après. Une moyenne mélangerait d'autres changements.</summary>
    public static Comparison Nearest(IEnumerable<PcEvent> values, DateTimeOffset at, TimeSpan span)
    {
        var all = values.Where(v => v.Time >= at - span && v.Time <= at + span).OrderBy(v => v.Time).ToList();
        var (before, after) = (all.LastOrDefault(v => v.Time < at), all.FirstOrDefault(v => v.Time >= at));
        return new(before?.Value, after?.Value, before is null ? 0 : 1, after is null ? 0 : 1);
    }

    /// <summary>Températures moyennes par tranche de charge : un PC au repos ne se compare pas à un PC en plein jeu.</summary>
    public static List<((int From, int To) Load, Comparison Result)> Temperatures(IEnumerable<SeriesPoint> temperature, IEnumerable<SeriesPoint> load, DateTimeOffset at, TimeSpan span)
    {
        var loads = load.DistinctBy(p => p.Time).ToDictionary(p => p.Time, p => p.Average);
        var minutes = temperature.Where(t => t.Time >= at - span && t.Time <= at + span && loads.ContainsKey(t.Time)).ToList();
        return [.. Loads.Select(range =>
        {
            var inRange = minutes.Where(t => loads[t.Time] >= range.From && loads[t.Time] < range.To).ToList();
            var (before, after) = (inRange.Where(t => t.Time < at).ToList(), inRange.Where(t => t.Time >= at).ToList());
            double? Average(List<SeriesPoint> p) => p.Count < EnoughMinutes ? null : p.Average(x => x.Average);
            return (range, new Comparison(Average(before), Average(after), before.Count, after.Count));
        }).Where(r => r.Item2.BeforeCount + r.Item2.AfterCount > 0)];
    }

    private static double? Median(List<double> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}

/// <summary>Identité d'un pilote nommé par un rapport.</summary>
/// <param name="Company">null si le fichier n'est plus là.</param>
public sealed record DriverFile(string Name, string? Company, string? Description, string? Version)
{
    public bool IsMicrosoft => Company?.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) == true;
}
