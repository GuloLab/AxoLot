using System.Buffers.Binary;
using Microsoft.Data.Sqlite;

namespace AxoLot.Core;

public sealed record ArchiveSeries(string Id, string Hardware, string Name, SensorUnit Unit, List<SeriesPoint> Points);

/// <summary>Lecture seule de l'historique des capteurs, même quand une autre fenêtre l'enregistre.</summary>
public static class SensorArchive
{
    /// <summary>Moyennes par minute, gardées 90 jours.</summary>
    public static List<ArchiveSeries> Minutes(string directory, DateTimeOffset from, DateTimeOffset to, Func<SensorUnit, string, bool> wanted) =>
        Read(directory, from, to, wanted, raw: false);

    /// <summary>Dernières minutes avant un arrêt brutal, si un relevé les couvre.</summary>
    public static List<ArchiveSeries> LastMinutes(string directory, DateTimeOffset end, Func<SensorUnit, string, bool> wanted) =>
        Read(directory, end - SensorHistory.BlackBoxSpan, end, wanted, raw: true);

    /// <summary>Dernier relevé écrit avant une date, ou null.</summary>
    public static DateTimeOffset? LastTime(string directory, DateTimeOffset before)
    {
        if (Open(directory) is not { } opened) return null;
        using var db = opened;
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT MAX(time) FROM (SELECT time FROM raw UNION ALL SELECT time FROM blackbox) WHERE time <= $0";
        cmd.Parameters.AddWithValue("$0", before.ToUnixTimeMilliseconds());
        return cmd.ExecuteScalar() is long time ? DateTimeOffset.FromUnixTimeMilliseconds(time) : null;
    }

    /// <returns>null tant que cette version n'a rien enregistré : la table de la boîte noire date du lot 6.</returns>
    private static SqliteConnection? Open(string directory)
    {
        var path = Path.Combine(directory, "pulse.db");
        if (!File.Exists(path)) return null;
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name='blackbox'";
        if (cmd.ExecuteScalar() is 1L) return db;
        db.Dispose();
        return null;
    }

    private static List<ArchiveSeries> Read(string directory, DateTimeOffset from, DateTimeOffset to, Func<SensorUnit, string, bool> wanted, bool raw)
    {
        if (Open(directory) is not { } opened) return [];
        using var db = opened;
        var series = new Dictionary<ushort, ArchiveSeries>();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT idx, id, hardware, name, unit FROM sensors ORDER BY idx";
        using (var reader = cmd.ExecuteReader())
            while (reader.Read())
                if (Enum.TryParse<SensorUnit>(reader.GetString(4), out var unit) && wanted(unit, reader.GetString(3)))
                    series[(ushort)reader.GetInt32(0)] = new(reader.GetString(1), reader.GetString(2), reader.GetString(3), unit, []);

        cmd.CommandText = raw
            ? "SELECT time, data FROM raw WHERE time BETWEEN $0 AND $1 UNION SELECT time, data FROM blackbox WHERE time BETWEEN $0 AND $1 ORDER BY time"
            : "SELECT time, data FROM minute WHERE time BETWEEN $0 AND $1 ORDER BY time";
        cmd.Parameters.AddWithValue("$0", from.ToUnixTimeMilliseconds());
        cmd.Parameters.AddWithValue("$1", to.ToUnixTimeMilliseconds());
        var size = raw ? 6 : 14;
        using var rows = cmd.ExecuteReader();
        while (rows.Read())
        {
            var time = DateTimeOffset.FromUnixTimeMilliseconds(rows.GetInt64(0));
            var data = (byte[])rows[1];
            for (var i = 0; i + size <= data.Length; i += size)
            {
                if (!series.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i)), out var s)) continue;
                float At(int offset) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i + offset));
                s.Points.Add(raw ? new(time, At(2), At(2), At(2)) : new(time, At(2), At(6), At(10)));
            }
        }
        return [.. series.Values.Where(s => s.Points.Count > 0)];
    }
}
