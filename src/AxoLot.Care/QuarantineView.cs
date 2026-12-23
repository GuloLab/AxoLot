using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Ce qui est mis de côté, à cocher pour le remettre en place ou le supprimer définitivement. Rien n'est coché d'office ni purgé seul.</summary>
public sealed class QuarantineView : DockPanel
{
    internal const int OldDays = 7;

    private readonly TextBlock _status = AxoTheme.Text(Strings.QuarIntro, 13, secondary: true);
    private readonly Button _restore = AxoTheme.Button(Strings.QuarRestore, Icons.Undo), _purge = AxoTheme.Button(Strings.QuarPurge, Icons.Trash);
    private readonly PickList _list;
    private readonly HashSet<string> _admin = [];

    public QuarantineView()
    {
        var refresh = AxoTheme.Button(Strings.Refresh, Icons.Refresh);
        refresh.Click += (_, _) => Run(null);
        _restore.Click += (_, _) => Run(RestoreAsync);
        _purge.Click += (_, _) => Run(PurgeAsync);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(Strings.QuarTab, _status, refresh);
        SetDock(header, Dock.Top);
        _list = new PickList(_restore, _purge);
        _list.Changed += () => _restore.IsEnabled = _purge.IsEnabled = _list.Groups.Any(g => g.Selected.Count > 0);
        Children.AddRange([header, _list]);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run(null);
    }

    /// <summary>Exécute une opération, puis relit la quarantaine : l'état réel fait foi.</summary>
    private async void Run(Func<Task<string?>>? operation)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        string? message = null;
        try { message = operation is null ? null : await operation(); }
        catch (Exception e) when (CareText.IsExpected(e)) { message = e.Message; }
        try
        {
            var (entries, notice) = await Task.Run(Read);
            _admin.Clear();
            _admin.UnionWith(entries.Where(e => e.Admin).Select(e => e.Entry.Id));
            _list.Show(Sections(entries, DateTimeOffset.Now));
            message ??= notice ?? (entries.Count == 0 ? Strings.QuarantineEmpty : null);
        }
        catch (Exception e) when (CareText.IsExpected(e)) { message = e.Message; }
        _status.Text = message ?? Strings.QuarIntro;
        IsEnabled = true;
    }

    private static (List<(JournalEntry Entry, bool Admin)> Entries, string? Notice) Read()
    {
        static IEnumerable<(JournalEntry, bool)> Kept(Journal journal, bool admin) => journal.WithStates(ActionState.Verified).Where(e => e.CanPurge).Select(e => (e, admin));
        var entries = Kept(CareModule.Platform.CreateUserEngine().Journal, false).ToList();
        try { if (CareModule.Platform.AdminJournal() is { } journal) entries.AddRange(Kept(journal, true)); }
        catch (Exception e) when (CareText.IsExpected(e)) { return (entries, CareText.Format(Strings.AdminUnreadable, e.Message)); }
        return (entries, null);
    }

    /// <summary>Un groupe par opération et par source. Les plus anciens d'abord : la purge leur est proposée après sept jours.</summary>
    internal static List<PickSection> Sections(IEnumerable<(JournalEntry Entry, bool Admin)> entries, DateTimeOffset now)
    {
        var groups = entries.GroupBy(e => (e.Entry.SessionId, e.Entry.Request.Kind, Title(e.Entry), e.Admin)).Select(g => (g.First().Entry.CreatedAt, Group: new PickGroup(g.Key.Item3,
            CareText.Format(Strings.QuarDate, g.First().Entry.CreatedAt.LocalDateTime) + (g.Key.Admin ? " · " + Strings.AdminTag : ""), Icons.Archive,
            [.. g.Select(e => new PickItem(e.Entry.Request.Target, e.Entry.Request.Target, e.Entry.Size, e.Entry.CreatedAt.LocalDateTime, [e.Entry.Id]))]))).ToList();
        var limit = now.AddDays(-OldDays);
        return
        [
            new(Strings.QuarOld, Strings.QuarOldNote, [.. groups.Where(g => g.CreatedAt < limit).Select(g => g.Group)]),
            new(Strings.QuarRecent, Strings.QuarRecentNote, [.. groups.Where(g => g.CreatedAt >= limit).Select(g => g.Group)]),
        ];
    }

    /// <summary>Un nettoyage porte le nom de sa règle. Les autres actions nomment chaque fichier : leur type les réunit.</summary>
    private static string Title(JournalEntry entry) => entry.Request.Kind switch
    {
        ActionKind.QuarantineDuplicate => Strings.DupTab,
        ActionKind.QuarantineChosen => Strings.QuarChosen,
        ActionKind.QuarantineShortcut => Strings.QuarShortcuts,
        _ => entry.Request.Description,
    };

    private (List<string> Own, List<string> Admin, long Size) Chosen()
    {
        var items = _list.Groups.SelectMany(g => g.Chosen).ToList();
        var ids = items.SelectMany(i => i.Targets).ToLookup(_admin.Contains);
        return ([.. ids[false]], [.. ids[true]], items.Sum(i => i.Size));
    }

    private async Task<string?> RestoreAsync()
    {
        var (own, admin, _) = Chosen();
        var count = own.Count + admin.Count;
        if (!await CareText.AskAsync(this, CareText.Format(Strings.ConfirmUndo, count) + (admin.Count > 0 ? Strings.AdminNotice : ""), Strings.QuarRestore)) return Strings.CleanCancelled;
        var results = new List<JournalEntry>();
        var progress = Progress(count);
        if (own.Count > 0) results.AddRange(await Task.Run(() => CareModule.Platform.CreateUserEngine().Undo(own, progress)));
        if (admin.Count > 0) results.AddRange(await CareModule.Platform.UndoAdmin(admin));
        return Report(results, count, ActionState.Undone);
    }

    private async Task<string?> PurgeAsync()
    {
        var (own, admin, size) = Chosen();
        var count = own.Count + admin.Count;
        if (!await CareText.AskAsync(this, CareText.Format(Strings.ConfirmPurge, count, CareText.Size(size)) + (admin.Count > 0 ? Strings.AdminNotice : ""), Strings.QuarPurge)) return Strings.CleanCancelled;
        var results = new List<JournalEntry>();
        var progress = Progress(count);
        if (own.Count > 0) results.AddRange(await Task.Run(() => CareModule.Platform.CreateUserEngine().Purge(own, progress)));
        if (admin.Count > 0) results.AddRange(await CareModule.Platform.PurgeAdmin(admin));
        return Report(results, count, ActionState.Purged);
    }

    private Progress<int> Progress(int total) => new(done => _status.Text = CareText.Format(Strings.CleanProgress, done, total));

    private static string Report(List<JournalEntry> results, int expected, ActionState success)
    {
        var done = results.Where(r => r.State == success).ToList();
        var errors = results.Where(r => r.State != success && r.Error is not null).Select(r => r.Error!).Distinct().Take(3);
        return string.Join("\n", errors.Prepend(CareText.Report(results, expected, success) + (success == ActionState.Purged && done.Count > 0 ? " " + CareText.Format(Strings.QuarFreed, CareText.Size(done.Sum(r => r.Size))) : "")));
    }
}
