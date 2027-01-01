using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AxoLot.Core;

public enum EventKind
{
    // Changements
    Program, ProgramUpdated, ProgramRemoved, Driver, Update, Action,
    // Problèmes
    Crash, AppCrash, AppHang, Hardware, Disk, Display, Heat, UpdateFailed,
    // Mesures et pièces, hors chronologie
    Dump, Boot, Space,
}

/// <param name="Parameters">Les quatre paramètres du code d'arrêt, ou vide.</param>
/// <param name="BootedAt">Redémarrage qui a suivi.</param>
/// <param name="Exact">Heure notée au moment même de l'arrêt. Sinon, l'arrêt a eu lieu entre la date du fait et le redémarrage.</param>
public sealed record CrashInfo(uint Code, ulong[] Parameters, DateTimeOffset BootedAt, bool PowerButton = false, bool Asleep = false, string? Dump = null, string? Driver = null, bool Exact = false);

/// <summary>Un fait relevé sur le PC. Les phrases sont composées par l'interface, pas ici.</summary>
/// <param name="Key">Identité stable : relire le même fait ne l'ajoute pas deux fois.</param>
/// <param name="Title">Nom du programme, du pilote, de la mise à jour ou du composant.</param>
/// <param name="Proof">Où le fait a été lu.</param>
/// <param name="DayOnly">Windows n'a gardé que le jour.</param>
/// <param name="Subject">Nom sans version pour un programme, fichiers .sys pour un pilote.</param>
/// <param name="Value">Nombre d'occurrences, température, durée ou octets, selon la nature.</param>
public sealed record PcEvent(DateTimeOffset Time, EventKind Kind, string Key, string Title, string Detail, string Proof,
    bool DayOnly = false, string Subject = "", double? Value = null, CrashInfo? Crash = null)
{
    public bool IsChange => Kind <= EventKind.Action;
    public bool IsProblem => Kind is >= EventKind.Crash and <= EventKind.UpdateFailed;
}

/// <param name="Time">Date la plus précise connue.</param>
public sealed record InstalledItem(string Key, string Name, string ShortName, string Version, string Publisher, DateTimeOffset? Time, bool DayOnly);

/// <summary>Garde les faits au-delà de ce que Windows conserve : ses journaux effacent les plus anciens.</summary>
public sealed class EventStore : IDisposable
{
    private static readonly TimeSpan Age = TimeSpan.FromDays(730);
    private static readonly string Inventory = OperatingSystem.IsMacOS() ? "/Applications" : "Registre, Uninstall";
    private readonly SqliteConnection _db;

    public EventStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _db = new(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Run("""
            PRAGMA busy_timeout=5000;
            CREATE TABLE IF NOT EXISTS events (kind TEXT NOT NULL, key TEXT NOT NULL, time INTEGER NOT NULL, json TEXT NOT NULL, PRIMARY KEY(kind, key));
            CREATE TABLE IF NOT EXISTS programs (key TEXT PRIMARY KEY, name TEXT NOT NULL, short TEXT NOT NULL, version TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS meta (name TEXT PRIMARY KEY, value INTEGER NOT NULL);
            """);
    }

    public DateTimeOffset? LastCollect
    {
        get => Scalar("SELECT value FROM meta WHERE name='collect'") is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        private set => Run("INSERT OR REPLACE INTO meta VALUES ('collect', $0)", value!.Value.ToUnixTimeMilliseconds());
    }

    /// <summary>Tout ou rien : une collecte interrompue est reprise depuis le même point.</summary>
    /// <param name="complete">false si un journal n'a pas pu être lu : la collecte suivante repart de la même date.</param>
    public void Collect(IEnumerable<PcEvent> events, IReadOnlyList<InstalledItem> programs, DateTimeOffset now, bool complete = true)
    {
        using var transaction = _db.BeginTransaction();
        Write(events);
        Write(Compare(programs, LastCollect, now));
        Run("DELETE FROM programs");
        foreach (var p in programs) Run("INSERT OR REPLACE INTO programs VALUES ($0,$1,$2,$3)", p.Key, p.Name, p.ShortName, p.Version);
        Run("DELETE FROM events WHERE time < $0", (now - Age).ToUnixTimeMilliseconds());
        if (complete) LastCollect = now;
        transaction.Commit();
    }

    public void Add(IEnumerable<PcEvent> events)
    {
        using var transaction = _db.BeginTransaction();
        Write(events);
        transaction.Commit();
    }

    public List<PcEvent> Read(DateTimeOffset from)
    {
        using var cmd = Command("SELECT json FROM events WHERE time >= $0 ORDER BY time DESC", from.ToUnixTimeMilliseconds());
        using var reader = cmd.ExecuteReader();
        var events = new List<PcEvent>();
        while (reader.Read()) events.Add(JsonSerializer.Deserialize(reader.GetString(0), EventJson.Default.PcEvent)!);
        return events;
    }

    public void Dispose() => _db.Dispose();

    /// <summary>Premier passage : les dates d'installation de Windows. Ensuite : les différences entre deux inventaires.</summary>
    private List<PcEvent> Compare(IReadOnlyList<InstalledItem> programs, DateTimeOffset? previous, DateTimeOffset now)
    {
        var known = new Dictionary<string, (string Name, string Short, string Version)>();
        using (var cmd = Command("SELECT key, name, short, version FROM programs"))
        using (var reader = cmd.ExecuteReader())
            while (reader.Read()) known[reader.GetString(0)] = (reader.GetString(1), reader.GetString(2), reader.GetString(3));

        var events = new List<PcEvent>();
        foreach (var p in programs)
        {
            var found = known.Remove(p.Key, out var old);
            if (found && old.Version == p.Version || previous is null && p.Time is null) continue;
            // La date de Windows ne sert que si elle tombe entre les deux inventaires, au jour près.
            var dated = previous is null || p.Time >= previous.Value.AddDays(-1) && p.Time <= now;
            events.Add(new(dated ? p.Time!.Value : now, found ? EventKind.ProgramUpdated : EventKind.Program, $"{p.Key}|{p.Version}", p.Name,
                found ? $"{old.Version} > {p.Version}" : string.Join(" · ", new[] { p.Version, p.Publisher }.Where(t => t.Length > 0)),
                Inventory, dated && p.DayOnly, p.ShortName));
        }
        // Un inventaire vide est une lecture ratée, pas un PC sans programme.
        if (previous is not null && programs.Count > 0)
            foreach (var (key, (name, shortName, version)) in known)
                events.Add(new(now, EventKind.ProgramRemoved, $"{key}|{version}|{now:yyyyMMdd}", name, version, Inventory, DayOnly: true, Subject: shortName));
        return events;
    }

    private void Write(IEnumerable<PcEvent> events)
    {
        foreach (var e in events)
        {
            // Un pilote garde sa première date : rebrancher l'appareil n'est pas une installation.
            // Une panne garde la plus tardive : c'est la dernière trace connue avant l'arrêt, et les relevés bruts s'effacent en 24 h.
            var keep = e.Kind switch { EventKind.Driver => "excluded.time < events.time", EventKind.Crash => "excluded.time >= events.time", _ => "true" };
            Run($"INSERT INTO events VALUES ($0,$1,$2,$3) ON CONFLICT(kind, key) DO UPDATE SET time=excluded.time, json=excluded.json WHERE {keep}", e.Kind.ToString(), e.Key, e.Time.ToUnixTimeMilliseconds(), JsonSerializer.Serialize(e, EventJson.Default.PcEvent));
        }
    }

    private SqliteCommand Command(string sql, params object[] args)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i.ToString(CultureInfo.InvariantCulture), args[i]);
        return cmd;
    }

    private object? Scalar(string sql) { using var cmd = Command(sql); return cmd.ExecuteScalar(); }
    private void Run(string sql, params object[] args) { using var cmd = Command(sql, args); cmd.ExecuteNonQuery(); }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(PcEvent))]
internal sealed partial class EventJson : System.Text.Json.Serialization.JsonSerializerContext;
