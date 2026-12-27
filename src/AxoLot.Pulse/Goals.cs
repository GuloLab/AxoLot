using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Ce que veut l'utilisateur. Leurs noms sont dans les textes, sous « PowerGoal… ».</summary>
internal enum PowerGoal { Silence, Balance, Performance, Endurance, Custom }

/// <param name="Current">Valeur en cours, sous la forme du journal.</param>
internal sealed record PowerChange(PowerTarget Target, string Current, string Wanted)
{
    public string Title => $"{Goals.Name(Target.Setting)}{Strings.Colon}{Goals.Show(Target.Setting, Current)} → {Goals.Show(Target.Setting, Wanted)}";

    public string Side => Goals.Side(Target);

    /// <summary>Effet attendu et contrepartie : un sens, jamais un gain chiffré.</summary>
    public string Why => Strings.ResourceManager.GetString(Target.Setting == PowerSetting.Mode ? "PowerTo" + Wanted
        : Target.Setting == PowerSetting.Throttling ? Wanted == PowerTarget.TurnedOff ? "PowerDownThrottling" : "PowerUpThrottling"
        : (PowerTarget.Numbers(Wanted)!.Sum() > PowerTarget.Numbers(Current)!.Sum() ? "PowerUp" : "PowerDown") + Target.Setting)!;

    public ActionRequest Request => new(ActionKind.SetPowerSetting, Target.ToString(), Wanted, $"{Side} · {Title}", Risk.Low, Goals.Source(Target.Setting));
}

/// <summary>
/// Traduit un objectif en réglages. Aucune valeur inventée : les modes et les valeurs d'origine viennent de Windows, et le turbo n'est que coupé ou rendu.
/// </summary>
internal static class Goals
{
    /// <summary>Choix d'AxoLot : plus bas, le PC deviendrait pénible à utiliser, y compris pour revenir en arrière.</summary>
    internal const int LowestMaximum = 30;

    public static string Side(PowerTarget target) => target.Setting == PowerSetting.Throttling ? Strings.PowerWholePc : target.Battery ? Strings.AuditBattery : Strings.AuditMains;

    public static string Name(PowerSetting setting) => setting switch
    {
        PowerSetting.Mode => Strings.AuditMode, PowerSetting.Preference => Strings.PowerPreference, PowerSetting.Minimum => Strings.AuditMinimum,
        PowerSetting.Maximum => Strings.AuditMaximum, PowerSetting.Throttling => Strings.PowerThrottling, _ => Strings.AuditBoost,
    };

    public static string Source(PowerSetting setting) => setting switch
    {
        PowerSetting.Mode => "https://learn.microsoft.com/windows/win32/api/powrprof/nf-powrprof-powersetuserconfiguredacpowermode",
        PowerSetting.Preference => Audit.Engine + "perfenergypreference",
        PowerSetting.Minimum => Audit.Engine + "minperformance",
        PowerSetting.Maximum => Audit.Engine + "maxperformance",
        PowerSetting.Throttling => Audit.Throttling,
        _ => Audit.Engine + "perfboostmode",
    };

    public static string Show(PowerSetting setting, string? value) => value is null ? Strings.Unavailable
        : setting == PowerSetting.Mode ? Audit.Show(Enum.TryParse<PowerMode>(value, out var mode) ? mode : PowerMode.Unknown)
        : setting == PowerSetting.Throttling ? value == PowerTarget.TurnedOff ? Strings.AuditOff : Strings.AuditOn
        : new PowerValue(PowerTarget.Numbers(value) ?? []) is var numbers && setting == PowerSetting.Boost ? Audit.ShowBoost(numbers) : Audit.Show(numbers);

    /// <summary>Objectifs qui gagnent à laisser Windows freiner l'arrière-plan. Performance n'est pas concernée : d'après Microsoft, son mode ne freine déjà plus rien.</summary>
    public static bool Saves(PowerGoal? goal) => goal is PowerGoal.Silence or PowerGoal.Balance or PowerGoal.Endurance;

    public static List<PowerChange> Propose(PowerChoices choices, bool battery, PowerGoal goal)
    {
        var options = battery ? choices.Battery! : choices.Mains;
        var mode = goal switch { PowerGoal.Performance => PowerMode.BestPerformance, PowerGoal.Balance => PowerMode.Balanced, _ => PowerMode.Efficiency };
        var wanted = new Dictionary<PowerSetting, int[]>(options.Default);
        if (goal == PowerGoal.Silence) wanted[PowerSetting.Boost] = [0];
        else if (options.Plan.GetValueOrDefault(PowerSetting.Boost) is not [0]) wanted.Remove(PowerSetting.Boost); // d'après Microsoft, les autres valeurs se valent sur un processeur récent
        // Un plan sans mode ne peut suivre l'objectif que par la valeur que Windows donne à ce mode sur ce PC.
        if (!choices.State.ModeApplies && goal != PowerGoal.Balance)
        {
            if (options.ByMode.TryGetValue((mode, PowerSetting.Preference), out var preference)) wanted[PowerSetting.Preference] = preference;
            else wanted.Remove(PowerSetting.Preference);
        }
        return Changes(choices, battery, mode, wanted);
    }

    /// <summary>Ce qui diffère vraiment. Une valeur que le mode remplacerait n'est pas proposée : elle serait sans effet.</summary>
    public static List<PowerChange> Changes(PowerChoices choices, bool battery, PowerMode mode, IReadOnlyDictionary<PowerSetting, int[]> wanted)
    {
        var (side, options) = battery ? (choices.State.Battery!, choices.Battery!) : (choices.State.Mains, choices.Mains);
        var changes = new List<PowerChange>();
        if (!CanSetMode(choices, battery)) mode = side.Mode;
        else if (mode != side.Mode) changes.Add(new(new(PowerSetting.Mode, battery, null), side.Mode.ToString(), mode.ToString()));
        foreach (var (setting, values) in wanted.OrderBy(w => w.Key))
        {
            if (!options.Plan.TryGetValue(setting, out var current) || current.Length != values.Length || current.SequenceEqual(values) || Overridden(choices, battery, mode, setting)) continue;
            changes.Add(new(new(setting, battery, choices.Plan), PowerTarget.Text(current), PowerTarget.Text(values)));
        }
        return changes;
    }

    public static bool CanSetMode(PowerChoices choices, bool battery) => choices.State.ModeApplies && (battery ? choices.Battery! : choices.Mains).CanSetMode;

    public static bool Overridden(PowerChoices choices, bool battery, PowerMode mode, PowerSetting setting) =>
        choices.State.ModeApplies && (battery ? choices.Battery! : choices.Mains).ByMode.ContainsKey((mode, setting));
}

internal enum Verdict { Better, Worse, Unclear }

/// <summary>Bilan de deux mesures : chaleur, consommation et ventilateurs. La vitesse du PC n'est pas mesurée.</summary>
/// <param name="Rows">Mesure, avant, après.</param>
internal sealed record Outcome(Verdict Verdict, string Reason, List<string[]> Rows)
{
    /// <summary>Choix d'AxoLot, écrits au bas de l'écran : écart de charge admis, en points, puis écart qui compte, en degrés et en pour cent.</summary>
    internal const int SameLoad = 5, Degrees = 3, Percent = 10;

    public static Outcome Compare(Session before, Session after)
    {
        var rows = new List<string[]>();
        void Row(SessionValue b, SessionValue a) => rows.Add([$"{SensorText.Kind(b.Kind)} · {SensorText.Name(b.Name)}", SensorText.Value(b.Unit, b.Average), SensorText.Value(a.Unit, a.Average)]);
        static SessionValue? Same(Session session, SessionValue v) => session.Values.FirstOrDefault(x => (x.Kind, x.Hardware, x.Name, x.Unit) == (v.Kind, v.Hardware, v.Name, v.Unit));

        var (lower, higher) = (0, 0);
        SessionValue? cpu = null, cpuAfter = null;
        foreach (var b in before.Values)
        {
            if (Same(after, b) is not { } a) continue;
            if (b is { Kind: HardwareKind.Cpu, Unit: SensorUnit.Load }) (cpu, cpuAfter) = (b, a);
            else if (b.Unit is not (SensorUnit.Temperature or SensorUnit.Power or SensorUnit.Fan) || b.Kind == HardwareKind.Battery && before.OnBattery != true) continue;
            Row(b, a);
            if (b.Unit == SensorUnit.Load) continue;
            var (was, now) = (Math.Abs(b.Average), Math.Abs(a.Average)); // une décharge se lit parfois en négatif
            var margin = b.Unit == SensorUnit.Temperature ? Degrees : Math.Max(1, was * Percent / 100);
            if (now < was - margin) lower++;
            else if (now > was + margin) higher++;
        }

        // Une carte graphique absente d'une des deux mesures y dormait : sa charge y était nulle.
        var gpu = before.Values.Concat(after.Values).Where(v => v is { Kind: HardwareKind.Gpu, Unit: SensorUnit.Load })
            .Select(v => Math.Abs((Same(before, v)?.Average ?? 0) - (Same(after, v)?.Average ?? 0))).DefaultIfEmpty(0).Max();
        string? unclear = before.OnBattery is null || before.OnBattery != after.OnBattery ? Strings.PowerVsSource
            : cpu is null || Math.Abs(cpu.Average - cpuAfter!.Average) > SameLoad || gpu > SameLoad ? Strings.PowerVsLoad
            : rows.Count < 2 ? Strings.PowerVsNothing
            : lower > 0 && higher > 0 ? Strings.PowerVsMixed
            : lower + higher == 0 ? Strings.PowerVsSame : null;
        return unclear is not null ? new(Verdict.Unclear, unclear, rows) : lower > 0 ? new(Verdict.Better, Strings.PowerVsLower, rows) : new(Verdict.Worse, Strings.PowerVsHigher, rows);
    }
}
