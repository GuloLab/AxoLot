namespace AxoLot.Core;

/// <summary>
/// Point de passage unique de toute modification du système :
/// aperçu, confirmation, sauvegarde, action, vérification, journal.
/// </summary>
public sealed class SafetyEngine
{
    private const int BatchSize = 200;

    private readonly Dictionary<ActionKind, IActionHandler> _handlers;
    private readonly string _lockPath;

    public SafetyEngine(string dataDirectory, IEnumerable<IActionHandler> handlers)
    {
        Directory.CreateDirectory(dataDirectory);
        _handlers = handlers.ToDictionary(h => h.Kind);
        _lockPath = Path.Combine(dataDirectory, "engine.lock");
        Journal = new Journal(Path.Combine(dataDirectory, "journal.db"));
    }

    public Journal Journal { get; }

    /// <summary>Tests de coupure : appelé à chaque étape critique.</summary>
    internal Action<string>? Checkpoint { get; set; }

    /// <summary>Mode simulation : aperçu complet, mais aucune modification, annulation ni purge.</summary>
    public Func<bool> Simulated { get; init; } = () => false;

    public static string SimulationNotice(int count) => Plural.Format(Messages.Simulated, count);

    public Plan Preview(IEnumerable<ActionRequest> requests) => Preview(_handlers, requests);

    internal static Plan Preview(IReadOnlyDictionary<ActionKind, IActionHandler> handlers, IEnumerable<ActionRequest> requests)
    {
        var seen = new HashSet<(ActionKind, string)>();
        return new Plan([.. requests.Select(request =>
        {
            if (!handlers.TryGetValue(request.Kind, out var handler))
                return new PlannedAction(request, Reversibility.None, null, Messages.ActionForbidden);
            if (!seen.Add((request.Kind, OperatingSystem.IsWindows() ? request.Target.ToUpperInvariant() : request.Target)))
                return new PlannedAction(request, handler.Reversibility, null, Messages.TargetTwice);
            // Windows s'arrête de lire au caractère nul : le nom contrôlé ne serait pas le nom utilisé.
            if (request.Target.Contains('\0') || request.Argument?.Contains('\0') == true)
                return new PlannedAction(request, handler.Reversibility, null, Messages.TargetForbidden);
            try
            {
                return new PlannedAction(request, handler.Reversibility, handler.Capture(request), null);
            }
            catch (Exception e) when (IsExpected(e))
            {
                return new PlannedAction(request, handler.Reversibility, null, e.Message);
            }
        })]);
    }

    public IReadOnlyList<JournalEntry> Execute(ConfirmedPlan plan, IProgress<int>? progress = null, IProgress<ActionProgress>? steps = null)
    {
        if (Simulated()) throw new SafetyException(SimulationNotice(plan.Items.Count(i => i.Snapshot is not null)));
        using var guard = Lock();
        var session = NewId();
        var results = new List<JournalEntry>();
        var total = plan.Items.Count(i => i.Snapshot is not null);
        var (preparing, running) = (0, 0);
        foreach (var batch in plan.Items.Chunk(BatchSize))
        {
            var entries = batch.Select(item =>
            {
                if (item.Snapshot is not null) steps?.Report(new(++preparing, total, item.Request.Description, ActionPhase.Preparing, null));
                return Prepare(session, item);
            }).ToArray();
            Journal.Add(entries);
            Checkpoint?.Invoke("prepared");
            for (var i = 0; i < entries.Length; i++)
            {
                if (batch[i].Snapshot is not null) running++;
                if (entries[i].State != ActionState.Prepared) continue;
                var (index, description) = (running, entries[i].Request.Description);
                entries[i] = Run(entries[i], (phase, percent) => steps?.Report(new(index, total, description, phase, percent)));
                Checkpoint?.Invoke("executed");
            }
            Journal.SetState(entries);
            Checkpoint?.Invoke("recorded");
            results.AddRange(entries);
            progress?.Report(results.Count);
        }
        return results;
    }

    /// <summary>Annule les actions données, de la plus récente à la plus ancienne.</summary>
    public IReadOnlyList<JournalEntry> Undo(IEnumerable<string> ids, IProgress<int>? progress = null) =>
        Change(ids, progress, e => e.CanUndo, ActionState.Undoing, "undo", (handler, entry) =>
        {
            var error = Try(() => handler.Undo(entry));
            return handler.Inspect(entry) == ActualState.Before
                ? entry with { State = ActionState.Undone, Error = null }
                : entry with { State = ActionState.Verified, Error = error ?? Messages.UndoUnconfirmed };
        });

    /// <summary>Supprime définitivement des éléments en quarantaine.</summary>
    public IReadOnlyList<JournalEntry> Purge(IEnumerable<string> ids, IProgress<int>? progress = null) =>
        Change(ids, progress, e => e.CanPurge, ActionState.Purging, "purge", (handler, entry) =>
        {
            var error = Try(() => handler.Purge(entry));
            return handler.Inspect(entry) == ActualState.After
                ? entry with { State = ActionState.Verified, Error = error ?? Messages.PurgeIncomplete }
                : entry with { State = error is null ? ActionState.Purged : ActionState.Conflict, Error = error };
        });

    /// <summary>
    /// Après une coupure, aligne le journal sur l'état réel. Ne modifie jamais le système :
    /// une action aboutie reste annulable par l'utilisateur.
    /// </summary>
    public IReadOnlyList<JournalEntry> Recover()
    {
        using var guard = Lock();
        var pending = Journal.WithStates(ActionState.Prepared, ActionState.Undoing, ActionState.Purging);
        var results = new List<JournalEntry>();
        foreach (var entry in pending)
        {
            if (!_handlers.TryGetValue(entry.Request.Kind, out var handler)) continue;
            ActualState actual;
            try { actual = handler.Inspect(entry); }
            catch (Exception e) when (IsExpected(e)) { continue; } // lecture impossible : nouvel essai au prochain démarrage

            results.Add((entry.State, actual) switch
            {
                (ActionState.Prepared, ActualState.Before) =>
                    entry with { State = ActionState.Abandoned, Error = Messages.InterruptedBefore },
                (ActionState.Undoing, ActualState.Before) => entry with { State = ActionState.Undone, Error = null },
                (_, ActualState.After) => entry with { State = ActionState.Verified, Error = null },
                (ActionState.Purging, _) => entry with { State = ActionState.Purged, Error = null },
                _ => entry with { State = ActionState.Conflict, Error = Messages.InterruptedChanged },
            });
        }
        if (results.Count > 0) Journal.SetState(results);
        return results;
    }

    private JournalEntry Prepare(string session, PlannedAction item)
    {
        var entry = new JournalEntry(NewId(), session, DateTimeOffset.Now, item.Request, item.Reversibility,
            item.Snapshot?.Before ?? "", null, item.Snapshot?.Size ?? 0, ActionState.Abandoned, item.Refusal);
        if (item.Snapshot is null) return entry;
        string? backup = null;
        var error = Try(() =>
        {
            var handler = _handlers[item.Request.Kind];
            if (handler.Capture(item.Request).Before != item.Snapshot.Before)
                throw new SafetyException(Messages.TargetChanged);
            backup = handler.Prepare(entry.Id, item.Request);
        });
        return error is null
            ? entry with { State = ActionState.Prepared, Backup = backup }
            : entry with { Error = error };
    }

    private JournalEntry Run(JournalEntry entry, Action<ActionPhase, int?> report)
    {
        var handler = _handlers[entry.Request.Kind];
        var error = Try(() => handler.Execute(entry, report));
        var actual = Inspect(handler, entry);
        if (error is null && actual == ActualState.After) return entry with { State = ActionState.Verified };

        error ??= actual == ActualState.Before ? Messages.ResultUnchanged : Messages.ResultUnconfirmed;
        if (actual == ActualState.After)
        {
            Try(() => handler.Undo(entry));
            actual = Inspect(handler, entry);
        }
        return entry with
        {
            State = actual switch
            {
                ActualState.Before => ActionState.Failed,
                ActualState.After => ActionState.Verified, // restauration impossible : reste annulable
                _ => ActionState.Conflict,
            },
            Error = error,
        };
    }

    private List<JournalEntry> Change(IEnumerable<string> ids, IProgress<int>? progress, Func<JournalEntry, bool> allowed, ActionState during,
        string step, Func<IActionHandler, JournalEntry, JournalEntry> change)
    {
        if (Simulated()) throw new SafetyException(SimulationNotice(ids.Count()));
        using var guard = Lock();
        // Relecture sous verrou : une autre fenêtre a pu traiter ces actions entre-temps.
        var entries = Journal.Find(ids)
            .Where(e => allowed(e) && _handlers.ContainsKey(e.Request.Kind))
            .OrderByDescending(e => e.CreatedAt).ToList();
        var results = new List<JournalEntry>();
        foreach (var batch in entries.Chunk(BatchSize))
        {
            Journal.SetState(batch.Select(e => e with { State = during }));
            Checkpoint?.Invoke(step + "-prepared");
            var done = new List<JournalEntry>();
            foreach (var entry in batch)
            {
                try { done.Add(change(_handlers[entry.Request.Kind], entry)); }
                catch (Exception e) when (IsExpected(e)) { continue; } // reste en cours : traité par Recover
                Checkpoint?.Invoke(step + "-executed");
            }
            Journal.SetState(done);
            results.AddRange(done);
            progress?.Report(results.Count);
        }
        return results;
    }

    private static ActualState Inspect(IActionHandler handler, JournalEntry entry)
    {
        var actual = ActualState.Unknown;
        Try(() => actual = handler.Inspect(entry));
        return actual;
    }

    private static string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception e) when (IsExpected(e))
        {
            return e.Message;
        }
    }

    private static bool IsExpected(Exception e) =>
        e is SafetyException or IOException or UnauthorizedAccessException or System.Security.SecurityException
            or System.ComponentModel.Win32Exception;

    /// <summary>Verrou entre processus, libéré par Windows même après un arrêt brutal.</summary>
    private FileStream Lock()
    {
        try
        {
            return new FileStream(_lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new SafetyException(Messages.Busy);
        }
    }

    private static string NewId() => Guid.NewGuid().ToString("N");
}
