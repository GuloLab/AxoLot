using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AxoLot.Core;

/// <param name="Undoable">Actions encore annulables.</param>
public sealed record SessionSummary(string Id, DateTimeOffset CreatedAt, int Count, int Undoable, long Size);

/// <summary>Journal durable des actions. Chaque écriture est sur le disque avant de rendre la main.</summary>
public sealed class Journal
{
    private const int SchemaVersion = 1;
    private const string Columns =
        "id, session, created, kind, target, argument, description, risk, source, reversibility, before, backup, size, state, error";

    private readonly string _connectionString;

    public Journal(string path, bool readOnly = false)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();

        using var db = Open();
        var version = Convert.ToInt32(Scalar(db, "PRAGMA user_version"), CultureInfo.InvariantCulture);
        if (version > SchemaVersion)
            throw new SafetyException(Messages.JournalNewer);
        if (version == 0 && !readOnly)
            Run(db, $"""
                BEGIN IMMEDIATE;
                CREATE TABLE IF NOT EXISTS actions (
                    seq INTEGER PRIMARY KEY AUTOINCREMENT,
                    id TEXT NOT NULL UNIQUE, session TEXT NOT NULL, created TEXT NOT NULL,
                    kind TEXT NOT NULL, target TEXT NOT NULL, argument TEXT, description TEXT NOT NULL,
                    risk TEXT NOT NULL, source TEXT NOT NULL, reversibility TEXT NOT NULL,
                    before TEXT NOT NULL, backup TEXT, size INTEGER NOT NULL, state TEXT NOT NULL, error TEXT);
                CREATE INDEX IF NOT EXISTS actions_state ON actions(state);
                CREATE INDEX IF NOT EXISTS actions_session ON actions(session);
                PRAGMA user_version = {SchemaVersion};
                COMMIT;
                """);
    }

    public void Add(IEnumerable<JournalEntry> entries)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"INSERT INTO actions ({Columns}) VALUES ($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14)";
        foreach (var e in entries)
        {
            object?[] values =
            [
                e.Id, e.SessionId, e.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
                e.Request.Kind.ToString(), e.Request.Target, e.Request.Argument, e.Request.Description,
                e.Request.Risk.ToString(), e.Request.Source, e.Reversibility.ToString(),
                e.Before, e.Backup, e.Size, e.State.ToString(), e.Error,
            ];
            cmd.Parameters.Clear();
            for (var i = 0; i < values.Length; i++)
                cmd.Parameters.AddWithValue("$" + i.ToString(CultureInfo.InvariantCulture), values[i] ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void SetState(IEnumerable<JournalEntry> entries)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE actions SET state=$state, error=$error WHERE id=$id";
        foreach (var e in entries)
        {
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$state", e.State.ToString());
            cmd.Parameters.AddWithValue("$error", (object?)e.Error ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", e.Id);
            if (cmd.ExecuteNonQuery() != 1) throw new SafetyException(Messages.JournalMissing);
        }
        tx.Commit();
    }

    public JournalEntry? Find(string id) => Query("WHERE id=$0", id).SingleOrDefault();

    /// <summary>Une connexion par paquet, et non par action : une purge peut en demander des milliers.</summary>
    public IReadOnlyList<JournalEntry> Find(IEnumerable<string> ids) => [.. ids.Distinct().Chunk(500).SelectMany(part =>
        Query($"WHERE id IN ({string.Join(',', part.Select((_, i) => "$" + i))})", [.. part]))];

    public IReadOnlyList<JournalEntry> WithStates(params ActionState[] states) =>
        Query($"WHERE state IN ({string.Join(',', states.Select((_, i) => "$" + i))}) ORDER BY seq",
            [.. states.Select(s => (object)s.ToString())]);

    /// <summary>De la plus ancienne à la plus récente.</summary>
    public IReadOnlyList<JournalEntry> OfKind(ActionKind kind) => Query("WHERE kind=$0 ORDER BY seq", kind.ToString());

    /// <summary>Actions les plus récentes d'abord.</summary>
    public IReadOnlyList<JournalEntry> Recent(int limit) => Query("ORDER BY seq DESC LIMIT $0", limit);

    public IReadOnlyList<JournalEntry> InSession(string session, int limit = int.MaxValue) =>
        Query("WHERE session=$0 ORDER BY seq LIMIT $1", session, limit);

    /// <summary>Résumés des opérations, les plus récentes d'abord : un nettoyage peut compter des milliers de fichiers.</summary>
    public IReadOnlyList<SessionSummary> Sessions(int limit)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"""
            SELECT session, MIN(created), COUNT(*), SUM(state='{ActionState.Verified}' AND reversibility<>'{Reversibility.None}' AND kind IN ('{string.Join("','", Enum.GetNames<ActionKind>())}')), SUM(size)
            FROM actions GROUP BY session ORDER BY MAX(seq) DESC LIMIT $0
            """;
        cmd.Parameters.AddWithValue("$0", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<SessionSummary>();
        while (r.Read())
            list.Add(new(r.GetString(0), DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                r.GetInt32(2), r.GetInt32(3), r.GetInt64(4)));
        return list;
    }

    private List<JournalEntry> Query(string clause, params object[] args)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM actions {clause}";
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i, args[i]);
        using var r = cmd.ExecuteReader();
        var list = new List<JournalEntry>();
        while (r.Read())
        {
            // Action d'une version plus récente : montrée sans pouvoir être annulée ici, au lieu d'empêcher AxoLot de s'ouvrir.
            var known = Enum.TryParse<ActionKind>(r.GetString(3), out var kind) && Enum.IsDefined(kind);
            list.Add(new(
                r.GetString(0), r.GetString(1),
                DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                new(known ? kind : (ActionKind)(-1), r.GetString(4), Text(r, 5), r.GetString(6),
                    Enum.Parse<Risk>(r.GetString(7)), r.GetString(8)),
                known ? Enum.Parse<Reversibility>(r.GetString(9)) : Reversibility.None, r.GetString(10), Text(r, 11), r.GetInt64(12),
                Enum.Parse<ActionState>(r.GetString(13)), Text(r, 14)));
        }
        return list;
    }

    private static string? Text(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        try
        {
            db.Open();
            // Mode DELETE : le journal admin reste lisible par l'interface non élevée, ce que WAL ne permet pas.
            Run(db, "PRAGMA busy_timeout=5000; PRAGMA synchronous=FULL;");
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static void Run(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }
}
