using System.Buffers.Binary;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AxoLot.Core;

/// <summary>
/// Historique local : chaque relevé pendant 24 h, puis min, moyenne et max par minute pendant 90 jours.
/// Un relevé est une seule ligne compacte, pour écrire le moins possible sur le SSD.
/// </summary>
public sealed class SensorHistory : IDisposable
{
    private static readonly TimeSpan RawAge = TimeSpan.FromHours(24), MinuteAge = TimeSpan.FromDays(90), FlushEvery = TimeSpan.FromSeconds(30), BlackBoxEvery = TimeSpan.FromSeconds(5);

    /// <summary>Durée gardée avant un arrêt brutal.</summary>
    public static readonly TimeSpan BlackBoxSpan = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private readonly SqliteConnection _db;
    private readonly FileStream _ownership;
    private readonly Dictionary<string, ushort> _index = [];
    private readonly List<(long Time, byte[] Data)> _pending = [];
    private readonly Dictionary<ushort, (float Min, float Max, double Sum, int Count)> _minute = [];
    private long _minuteStart;
    private DateTimeOffset _lastFlush, _lastPrune;

    private bool _blackBox;

    /// <summary>Boîte noire : chaque écriture attend que le disque l'ait reçue, toutes les 5 s au lieu de 30.</summary>
    public bool BlackBox
    {
        get => _blackBox;
        set
        {
            lock (_gate)
            {
                if (_blackBox == value) return;
                _blackBox = value;
                Run(value ? "PRAGMA synchronous=FULL" : "PRAGMA synchronous=NORMAL");
            }
        }
    }

    private SensorHistory(SqliteConnection db, FileStream ownership)
    {
        (_db, _ownership) = (db, ownership);
        Run("""
            PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;
            CREATE TABLE IF NOT EXISTS sensors (idx INTEGER PRIMARY KEY, id TEXT NOT NULL UNIQUE, hardware TEXT NOT NULL, name TEXT NOT NULL, unit TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS raw (time INTEGER PRIMARY KEY, data BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS minute (time INTEGER PRIMARY KEY, data BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS blackbox (time INTEGER PRIMARY KEY, data BLOB NOT NULL);
            """);
        // user_version vaut 1 tant que la boîte noire enregistre. Le retrouver à l'ouverture signale un arrêt brutal.
        using (var dirty = Command("PRAGMA user_version"))
            if (dirty.ExecuteScalar() is 1L)
                Run("INSERT OR IGNORE INTO blackbox SELECT time, data FROM raw WHERE time > (SELECT MAX(time) FROM raw) - $0; PRAGMA user_version=0;", (long)BlackBoxSpan.TotalMilliseconds);
        using var cmd = Command("SELECT idx, id FROM sensors");
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) _index[reader.GetString(1)] = (ushort)reader.GetInt32(0);
    }

    /// <returns>null si une autre fenêtre AxoLot enregistre déjà.</returns>
    public static SensorHistory? TryOpen(string directory)
    {
        Directory.CreateDirectory(directory);
        FileStream ownership;
        try { ownership = new(Path.Combine(directory, "pulse.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return null; }
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "pulse.db"), Pooling = false }.ToString());
        try
        {
            db.Open();
            return new(db, ownership);
        }
        catch
        {
            db.Dispose();
            ownership.Dispose();
            throw;
        }
    }

    public void Add(DateTimeOffset time, IEnumerable<Reading> readings)
    {
        lock (_gate)
        {
            var ms = time.ToUnixTimeMilliseconds();
            var minute = ms / 60_000 * 60_000;
            if (minute != _minuteStart && _minute.Count > 0) WriteMinute();
            _minuteStart = minute;

            var values = new List<(ushort Index, float Value)>();
            foreach (var r in readings)
            {
                if (r.IsDetail || r.Value is not { } v) continue;
                var i = IndexOf(r);
                values.Add((i, v));
                var m = _minute.GetValueOrDefault(i, (v, v, 0, 0));
                _minute[i] = (Math.Min(m.Min, v), Math.Max(m.Max, v), m.Sum + v, m.Count + 1);
            }
            var data = new byte[values.Count * 6];
            for (var k = 0; k < values.Count; k++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(k * 6), values[k].Index);
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(k * 6 + 2), values[k].Value);
            }
            _pending.Add((ms, data));
            if (time - _lastFlush < (_blackBox ? BlackBoxEvery : FlushEvery) && time >= _lastFlush) return;
            Flush();
            _lastFlush = time;
            if (time - _lastPrune < TimeSpan.FromHours(1) && time >= _lastPrune) return;
            Run("DELETE FROM raw WHERE time < $0", (time - RawAge).ToUnixTimeMilliseconds());
            Run("DELETE FROM minute WHERE time < $0", (time - MinuteAge).ToUnixTimeMilliseconds());
            Run("DELETE FROM blackbox WHERE time < $0", (time - MinuteAge).ToUnixTimeMilliseconds());
            _lastPrune = time;
        }
    }

    /// <summary>Relevés bruts jusqu'à 24 h, moyennes par minute au-delà.</summary>
    public List<SeriesPoint> Read(string sensorId, DateTimeOffset from, DateTimeOffset to)
    {
        lock (_gate)
        {
            Flush();
            var points = new List<SeriesPoint>();
            if (!_index.TryGetValue(sensorId, out var wanted)) return points;
            var raw = to - from <= RawAge;
            var size = raw ? 6 : 14;
            using var cmd = Command($"SELECT time, data FROM {(raw ? "raw" : "minute")} WHERE time BETWEEN $0 AND $1 ORDER BY time",
                from.ToUnixTimeMilliseconds(), to.ToUnixTimeMilliseconds());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var data = (byte[])reader[1];
                for (var i = 0; i + size <= data.Length; i += size)
                {
                    if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i)) != wanted) continue;
                    var time = DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(0));
                    float At(int offset) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i + offset));
                    points.Add(raw ? new(time, At(2), At(2), At(2)) : new(time, At(2), At(6), At(10)));
                    break;
                }
            }
            return points;
        }
    }

    /// <summary>Dernières 24 h, une colonne par capteur, au format lu directement par Excel en français.</summary>
    /// <param name="title">Titre de colonne à partir du matériel, du nom et de l'unité.</param>
    public int ExportCsv(TextWriter output, DateTimeOffset now, Func<string, string, SensorUnit, string> title)
    {
        lock (_gate)
        {
            Flush();
            var columns = new Dictionary<ushort, int>();
            var header = new List<string> { "Date" };
            using (var cmd = Command("SELECT idx, hardware, name, unit FROM sensors ORDER BY idx"))
            using (var reader = cmd.ExecuteReader())
                while (reader.Read())
                {
                    columns[(ushort)reader.GetInt32(0)] = header.Count;
                    header.Add(title(reader.GetString(1), reader.GetString(2), Enum.Parse<SensorUnit>(reader.GetString(3))));
                }
            var region = Language.Region; // celle de Windows, donc celle du tableur
            var separator = region.NumberFormat.NumberDecimalSeparator == "," ? ";" : ",";
            output.WriteLine(string.Join(separator, header.Select(Quote)));
            var rows = 0;
            using var query = Command("SELECT time, data FROM raw WHERE time >= $0 ORDER BY time", (now - RawAge).ToUnixTimeMilliseconds());
            using var data = query.ExecuteReader();
            while (data.Read())
            {
                var line = new string[header.Count];
                line[0] = DateTimeOffset.FromUnixTimeMilliseconds(data.GetInt64(0)).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                var blob = (byte[])data[1];
                for (var i = 0; i + 6 <= blob.Length; i += 6)
                    if (columns.TryGetValue(BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(i)), out var c))
                        line[c] = BinaryPrimitives.ReadSingleLittleEndian(blob.AsSpan(i + 2)).ToString("0.###", region);
                output.WriteLine(string.Join(separator, line));
                rows++;
            }
            return rows;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            try
            {
                if (_minute.Count > 0) WriteMinute();
                Flush();
                Run("PRAGMA user_version=0");
            }
            finally
            {
                _db.Dispose();
                _ownership.Dispose();
            }
        }
    }

    // Un tableur exécute une cellule qui commence par =, +, - ou @.
    private static string Quote(string text) =>
        '"' + (text.Length > 0 && "=+-@\t\r".Contains(text[0]) ? "'" : "") + text.Replace("\"", "\"\"") + '"';

    private ushort IndexOf(Reading r)
    {
        if (_index.TryGetValue(r.Id, out var i)) return i;
        i = checked((ushort)(_index.Count == 0 ? 0 : _index.Values.Max() + 1));
        Run("INSERT INTO sensors VALUES ($0,$1,$2,$3,$4)", (int)i, r.Id, r.Hardware, r.Name, r.Unit.ToString());
        return _index[r.Id] = i;
    }

    private void WriteMinute()
    {
        var data = new byte[_minute.Count * 14];
        var i = 0;
        foreach (var (index, m) in _minute)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i), index);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i + 2), m.Min);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i + 6), (float)(m.Sum / m.Count));
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i + 10), m.Max);
            i += 14;
        }
        Run("INSERT OR REPLACE INTO minute VALUES ($0,$1)", _minuteStart, data);
        _minute.Clear();
    }

    private void Flush()
    {
        if (_pending.Count == 0) return;
        Run("BEGIN");
        try
        {
            Run(_blackBox ? "PRAGMA user_version=1" : "PRAGMA user_version=0");
            foreach (var (time, data) in _pending) Run("INSERT OR REPLACE INTO raw VALUES ($0,$1)", time, data);
            Run("COMMIT");
        }
        catch
        {
            Run("ROLLBACK");
            throw;
        }
        _pending.Clear();
    }

    private SqliteCommand Command(string sql, params object[] args)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i.ToString(CultureInfo.InvariantCulture), args[i]);
        return cmd;
    }

    private void Run(string sql, params object[] args)
    {
        using var cmd = Command(sql, args);
        cmd.ExecuteNonQuery();
    }
}
