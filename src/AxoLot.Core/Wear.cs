using System.Buffers.Binary;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AxoLot.Core;

public readonly record struct WearPoint(DateTimeOffset Time, double Value);

/// <param name="PerYear">Variation par an, d'après la droite la plus proche de tous les relevés.</param>
public sealed record WearTrend(double PerYear, double Last, DateTimeOffset From, DateTimeOffset To, int Count);

/// <summary>Tendances d'usure. Aucune tendance avant 60 jours et 4 relevés : sur moins, une droite n'apprend rien.</summary>
public static class Wear
{
    public static readonly TimeSpan Enough = TimeSpan.FromDays(60);
    public const int MinPoints = 4;

    /// <summary>Durée comparée au début et à la fin de l'historique des températures.</summary>
    public static readonly TimeSpan Month = TimeSpan.FromDays(30);

    /// <returns>null tant que l'historique est trop court.</returns>
    public static WearTrend? Trend(IEnumerable<WearPoint> values)
    {
        var points = values.OrderBy(p => p.Time).ToList();
        if (points.Count < MinPoints || points[^1].Time - points[0].Time < Enough) return null;
        var origin = points[0].Time;
        var xs = points.Select(p => (p.Time - origin).TotalDays / 365.25).ToList();
        var (meanX, meanY) = (xs.Average(), points.Average(p => p.Value));
        var slope = xs.Zip(points, (x, p) => (x - meanX) * (p.Value - meanY)).Sum() / xs.Sum(x => (x - meanX) * (x - meanX));
        return new(slope, points[^1].Value, origin, points[^1].Time, points.Count);
    }

    /// <summary>Date à partir de laquelle une tendance pourra être calculée, si les relevés continuent.</summary>
    public static DateTimeOffset ReadyOn(IEnumerable<WearPoint> values, DateTimeOffset now) =>
        (values.Select(p => (DateTimeOffset?)p.Time).Min() ?? now) + Enough;

    /// <summary>Température moyenne par tranche de charge : premier mois de l'historique face au dernier.</summary>
    /// <returns>null si l'historique couvre moins de 60 jours.</returns>
    public static List<((int From, int To) Load, Comparison Result)>? Cooling(IReadOnlyList<SeriesPoint> temperature, IReadOnlyList<SeriesPoint> load, DateTimeOffset now)
    {
        var loads = load.DistinctBy(p => p.Time).ToDictionary(p => p.Time, p => p.Average);
        var minutes = temperature.Where(t => loads.ContainsKey(t.Time)).ToList();
        if (minutes.Count == 0 || now - minutes.Min(t => t.Time) < Enough) return null;
        var first = minutes.Min(t => t.Time);
        return [.. BeforeAfter.Loads.Select(range =>
        {
            var inRange = minutes.Where(t => loads[t.Time] >= range.From && loads[t.Time] < range.To).ToList();
            var (early, late) = (inRange.Where(t => t.Time < first + Month).ToList(), inRange.Where(t => t.Time > now - Month).ToList());
            double? Average(List<SeriesPoint> p) => p.Count < BeforeAfter.EnoughMinutes ? null : p.Average(x => x.Average);
            return (range, new Comparison(Average(early), Average(late), early.Count, late.Count));
        }).Where(r => r.Item2.BeforeCount + r.Item2.AfterCount > 0)];
    }
}

/// <summary>Un relevé par jour et par mesure, gardé sans limite : quelques kilo-octets par an.</summary>
public sealed class WearLog : IDisposable
{
    private readonly SqliteConnection _db;

    public WearLog(string directory)
    {
        Directory.CreateDirectory(directory);
        _db = new(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "wear.db"), Pooling = false }.ToString());
        _db.Open();
        Run("PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL; CREATE TABLE IF NOT EXISTS wear (day TEXT NOT NULL, key TEXT NOT NULL, time INTEGER NOT NULL, value REAL NOT NULL, PRIMARY KEY (day, key))");
    }

    /// <summary>Le dernier relevé du jour remplace les précédents.</summary>
    public void Record(DateTimeOffset time, string key, double value)
    {
        if (!double.IsFinite(value)) return;
        Run("INSERT OR REPLACE INTO wear VALUES ($0,$1,$2,$3)", time.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), key, time.ToUnixTimeMilliseconds(), value);
    }

    public List<WearPoint> Read(string key)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT time, value FROM wear WHERE key = $0 ORDER BY time";
        cmd.Parameters.AddWithValue("$0", key);
        using var reader = cmd.ExecuteReader();
        var points = new List<WearPoint>();
        while (reader.Read()) points.Add(new(DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(0)), reader.GetDouble(1)));
        return points;
    }

    public void Dispose() => _db.Dispose();

    private void Run(string sql, params object[] args)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i.ToString(CultureInfo.InvariantCulture), args[i]);
        cmd.ExecuteNonQuery();
    }
}

/// <summary>Journal de santé NVMe (page 02h), tel que le SSD le donne.</summary>
/// <param name="Critical">Avertissements critiques, un bit par défaut. 0 : aucun.</param>
/// <param name="Used">Part de la durée de vie prévue par le fabricant déjà consommée. Peut dépasser 100.</param>
/// <param name="Spare">Réserve de cellules restante, et le seuil sous lequel le SSD se déclare en danger.</param>
public sealed record SsdHealth(string Name, string Serial, byte Critical, int Used, int Spare, int SpareThreshold, double WrittenTb, long Hours, long MediaErrors)
{
    public const string Source = "NVM Express Base Specification, SMART / Health Information (Log Page 02h)";

    /// <param name="log">Les 512 octets de la page.</param>
    internal static SsdHealth Parse(byte[] log, string name, string serial)
    {
        // Compteurs de 128 bits : les 64 bits bas suffisent pour des millions de To.
        long Counter(int at) => (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(log.AsSpan(at)), long.MaxValue);
        return new(name, serial, log[0], log[5], log[3], log[4], Counter(48) * 512_000.0 / 1e12, Counter(128), Counter(160));
    }
}

public sealed record BatteryWeek(DateTimeOffset Time, long Design, long Full);

/// <param name="Design">Capacité d'origine, en mWh.</param>
/// <param name="Full">Capacité à pleine charge aujourd'hui, en mWh.</param>
/// <param name="History">Une valeur par semaine, si le système les garde.</param>
public sealed record BatteryHealth(string Name, long Design, long Full, int? Cycles, List<BatteryWeek> History);
