namespace AxoLot.Core;

public enum HardwareKind { Cpu, Gpu, Memory, Motherboard, Storage, Battery, Network, Cooling, Other }

public enum SensorUnit
{
    Temperature, Load, Clock, Voltage, Current, Power, Fan, Control, Level,
    /// <summary>Gigaoctets.</summary>
    Data,
    /// <summary>Mégaoctets.</summary>
    SmallData,
    /// <summary>Octets par seconde.</summary>
    Throughput,
    /// <summary>Milliwattheures.</summary>
    Energy,
    Count,
    /// <summary>Lectures ou écritures par seconde.</summary>
    Operations,
    Milliseconds,
    /// <summary>Gigatransferts par seconde et par ligne PCIe.</summary>
    LinkSpeed,
    /// <summary>0 : non. 1 : oui.</summary>
    Flag,
}

/// <param name="Value">null : capteur absent, bloqué ou incohérent. Jamais de valeur de remplacement.</param>
public sealed record Reading(string Id, string Hardware, HardwareKind Kind, string Name, SensorUnit Unit, float? Value)
{
    /// <summary>Écarte les valeurs qu'un capteur en défaut renvoie à la place de « inconnu ».</summary>
    /// <param name="maxPower">Puissance au-delà de laquelle la mesure est impossible pour ce composant, en watts.</param>
    public static float? Clean(HardwareKind kind, SensorUnit unit, float? value, float maxPower = 2000)
    {
        if (value is not { } v || !float.IsFinite(v)) return null;
        return unit switch
        {
            // 0 °C exactement, comme 127 ou 255, est la signature d'un capteur débranché.
            SensorUnit.Temperature when v is <= -40 or 0 or >= 127 => null,
            // Une puce en marche ne consomme jamais 0 W : c'est ainsi que la lecture échoue, par exemple sans droits admin.
            SensorUnit.Power when kind is HardwareKind.Cpu or HardwareKind.Gpu && v <= 0 => null,
            SensorUnit.Power when Math.Abs(v) > maxPower => null,
            SensorUnit.Voltage when v is <= 0 or > 60 => null,
            SensorUnit.Clock when v is <= 0 or > 20_000 => null,
            SensorUnit.Load or SensorUnit.Level or SensorUnit.Control when v is < 0 or > 100.5f => null,
            SensorUnit.Fan when v is < 0 or > 30_000 => null,
            SensorUnit.Data or SensorUnit.SmallData or SensorUnit.Throughput or SensorUnit.Energy or SensorUnit.Count
                or SensorUnit.Operations or SensorUnit.Milliseconds when v < 0 => null,
            _ => v,
        };
    }

    /// <summary>Le détail par cœur ou par moteur graphique reste en mémoire : l'enregistrer grossirait l'historique pour rien.</summary>
    public bool IsDetail => (Kind is HardwareKind.Cpu && Name.Contains("Core #", StringComparison.Ordinal))
        || Name.StartsWith("D3D ", StringComparison.Ordinal);
}

/// <param name="GpuPaused">Carte graphique dédiée non lue, car elle dort ou car le PC est sur batterie.</param>
public sealed record SensorFrame(DateTimeOffset Time, Reading[] Readings, bool GpuPaused);

public sealed class SensorStats
{
    private double _sum;
    private long _count;

    public float? Current { get; private set; }
    public float? Min { get; private set; }
    public float? Max { get; private set; }
    public float? Average => _count == 0 ? null : (float)(_sum / _count);

    public void Add(float? value)
    {
        Current = value;
        if (value is not { } v) return;
        Min = Min is { } min ? Math.Min(min, v) : v;
        Max = Max is { } max ? Math.Max(max, v) : v;
        _sum += v;
        _count++;
    }

    public void Reset()
    {
        (Min, Max, _sum, _count) = (null, null, 0, 0);
        Add(Current);
    }
}

/// <param name="Seconds">Durée continue au-delà du seuil avant d'alerter.</param>
public sealed record AlertRule(float? Above, float? Below, int Seconds)
{
    /// <summary>Seuils prudents proposés par AxoLot, modifiables par capteur.</summary>
    public static AlertRule? Default(Reading r) => Default(r.Unit, r.Name);

    /// <summary>Le nom suffit : aucun de ceux-ci n'existe sur deux sortes de matériel.</summary>
    public static AlertRule? Default(SensorUnit unit, string name) => (unit, name) switch
    {
        (SensorUnit.Temperature, "CPU Package" or "Core (Tctl/Tdie)") => new(95, null, 60),
        (SensorUnit.Temperature, "GPU Core") => new(87, null, 60),
        (SensorUnit.Temperature, "Composite Temperature") => new(75, null, 60),
        (SensorUnit.Level, "Life") => new(null, 10, 60),
        _ => null,
    };

    public bool IsBreached(float value) => value >= Above || value <= Below;
}

/// <summary>Une alerte par épisode : il faut un retour à la normale aussi long que le seuil pour réarmer.</summary>
public sealed class AlertTracker
{
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(15);

    private DateTimeOffset? _since;
    private DateTimeOffset _last;
    private bool _breaching;

    public bool Active { get; private set; }

    /// <returns>true au moment précis où l'alerte se déclenche.</returns>
    public bool Update(DateTimeOffset time, float? value, AlertRule? rule)
    {
        if (rule is null)
        {
            (Active, _since, _breaching) = (false, null, false);
            return false;
        }
        // Veille du PC ou capteur muet : la durée continue n'est plus prouvée.
        if (value is null || time - _last > MaxGap || time < _last) _since = null;
        _last = time;
        if (value is not { } v) return false;

        var breached = rule.IsBreached(v);
        if (_since is null || breached != _breaching) (_since, _breaching) = (time, breached);
        if (breached == Active || time - _since < TimeSpan.FromSeconds(rule.Seconds)) return false;
        Active = breached;
        return breached;
    }
}

public readonly record struct SeriesPoint(DateTimeOffset Time, float Min, float Average, float Max)
{
    /// <summary>Regroupe les points par tranche de temps égale, en gardant les extrêmes.</summary>
    public static List<SeriesPoint> Bucket(IReadOnlyList<SeriesPoint> points, DateTimeOffset from, DateTimeOffset to, int buckets)
    {
        if (points.Count <= buckets) return [.. points];
        var result = new List<SeriesPoint>();
        var width = (to - from).Ticks / (double)buckets;
        foreach (var group in points.GroupBy(p => (long)((p.Time - from).Ticks / width)))
        {
            var list = group.ToList();
            result.Add(new(from.AddTicks((long)list.Average(p => (p.Time - from).Ticks)),
                list.Min(p => p.Min), list.Average(p => p.Average), list.Max(p => p.Max)));
        }
        return result;
    }
}
