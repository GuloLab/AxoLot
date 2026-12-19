using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;
using Microsoft.Data.Sqlite;

namespace AxoLot.Care;

/// <summary>Machine à remonter : journal de toutes les actions, annulation et purge.</summary>
public sealed class HistoryView : DockPanel
{
    private const int MaxSessions = 50, MaxRows = 20;

    private sealed record Session(SessionSummary Summary, List<JournalEntry> Rows, bool Admin);
    private sealed record Row(string Id, long Size, DateTimeOffset CreatedAt, bool Admin);
    private sealed record Content(SafetyEngine Engine, List<Session> Sessions, List<Row> Quarantine, string? Notice);

    private readonly StackPanel _sessions = new() { Spacing = 12 };
    private readonly TextBlock _status = AxoTheme.Text("", 13);
    private readonly TextBlock _quarantineText = AxoTheme.Text("", 13);
    private readonly Button _purge = new();
    private SafetyEngine? _engine;
    private List<Row> _quarantine = [];

    public HistoryView()
    {
        _purge.Click += (_, _) => Run(PurgeAsync);
        var refresh = AxoTheme.Button(Strings.Refresh, Icons.Refresh);
        refresh.Click += (_, _) => Run(() => Task.FromResult<string?>(null));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        var header = AxoTheme.Header(new ScreenTitle(Strings.History, Strings.HistoryTitle),
            new StackPanel { Spacing = 6, Children = { AxoTheme.Text(Strings.HistoryIntro, 13, secondary: true), _quarantineText, _status } }, refresh, _purge);
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(AxoTheme.Scroll(_sessions));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run(() => Task.FromResult<string?>(null));
    }

    /// <summary>Exécute une opération, bloque l'écran pendant ce temps, puis relit le journal.</summary>
    private async void Run(Func<Task<string?>> operation)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        string? message;
        try { message = await operation(); }
        catch (Exception e) when (CareText.IsExpected(e)) { message = e.Message; }

        try
        {
            var engine = _engine;
            var loaded = await Task.Run(() => Load(engine));
            _engine = loaded.Engine;
            Show(loaded);
            message ??= loaded.Notice;
        }
        catch (Exception e) when (CareText.IsExpected(e)) { message = e.Message; }
        _status.Text = message;
        _status.IsVisible = message is not null;
        IsEnabled = true;
    }

    private static Content Load(SafetyEngine? engine)
    {
        string? notice = null;
        if (engine is null)
        {
            engine = CareModule.Platform.CreateUserEngine();
            try
            {
                // Une mise à jour d'AxoLot ferme AxoLot : réussie, elle n'a rien d'un arrêt inattendu.
                var recovered = engine.Recover().Count(e => e is not { Request.Kind: ActionKind.UpdateAxoLot, State: ActionState.Verified });
                if (recovered > 0) notice = CareText.Format(Strings.Recovered, recovered);
            }
            catch (SafetyException) { } // une autre fenêtre travaille : ses actions en cours ne sont pas interrompues
        }
        var sessions = new List<Session>();
        var kept = new List<Row>();
        Add(engine.Journal, false);
        try
        {
            if (CareModule.Platform.AdminJournal() is { } admin) Add(admin, true);
        }
        catch (Exception e) when (CareText.IsExpected(e)) { notice = CareText.Format(Strings.AdminUnreadable, e.Message); }
        return new(engine, [.. sessions.OrderByDescending(s => s.Summary.CreatedAt).Take(MaxSessions)], kept, notice);

        void Add(Journal journal, bool isAdmin)
        {
            sessions.AddRange(journal.Sessions(MaxSessions).Select(s => new Session(s, [.. journal.InSession(s.Id, MaxRows)], isAdmin)));
            kept.AddRange(journal.WithStates(ActionState.Verified).Where(e => e.CanPurge).Select(e => new Row(e.Id, e.Size, e.CreatedAt, isAdmin)));
        }
    }

    private void Show(Content loaded)
    {
        _quarantine = loaded.Quarantine;
        var old = _quarantine.Count(r => r.CreatedAt < DateTimeOffset.Now.AddDays(-7));
        _quarantineText.Text = _quarantine.Count == 0
            ? Strings.QuarantineEmpty
            : CareText.Format(Strings.QuarantineSize, _quarantine.Count, CareText.Size(_quarantine.Sum(r => r.Size)))
                + (old > 0 ? " " + CareText.Format(Strings.QuarantineOld, old) : "");
        AxoTheme.SetContent(_purge, CareText.Format(Strings.PurgeButton, _quarantine.Count), Icons.Trash);
        _purge.IsVisible = _quarantine.Count > 0;

        _sessions.Children.Clear();
        if (loaded.Sessions.Count == 0) _sessions.Children.Add(AxoTheme.Empty(Icons.History, Strings.HistoryEmpty, Strings.HistoryEmptyText));
        foreach (var session in loaded.Sessions) _sessions.Children.Add(BuildSession(session));
        if (loaded.Sessions.Count == MaxSessions)
            _sessions.Children.Add(AxoTheme.Text(CareText.Format(Strings.HistoryLimit, MaxSessions), secondary: true));
    }

    private Border BuildSession(Session session)
    {
        var summary = session.Summary;
        var date = summary.CreatedAt.LocalDateTime;
        var list = new StackPanel { Spacing = 10 };
        var title = AxoTheme.Text(CareText.Format(Strings.SessionHeader, date, summary.Count, session.Admin ? " · " + Strings.AdminTag : ""), weight: FontWeight.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        list.Children.Add(head);
        if (summary.Undoable > 1)
        {
            var all = AxoTheme.Button(CareText.Format(Strings.UndoSession, summary.Undoable), Icons.Undo);
            AutomationProperties.SetName(all, CareText.Format(Strings.UndoSessionOf, date.ToString("f")));
            all.Click += (_, _) => Run(() => UndoSessionAsync(session));
            SetDock(all, Dock.Right);
            head.Children.Add(all);
        }
        head.Children.Add(title);
        foreach (var entry in session.Rows) list.Children.Add(BuildRow(entry, session.Admin));
        if (summary.Count > session.Rows.Count)
            list.Children.Add(AxoTheme.Text(CareText.Format(Strings.HistoryMore, summary.Count - session.Rows.Count), 13, secondary: true));
        return AxoTheme.Card(list);
    }

    private DockPanel BuildRow(JournalEntry entry, bool admin)
    {
        var panel = new DockPanel();
        if (entry.CanUndo)
        {
            var undo = new Button { Content = Strings.Undo, Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(undo, CareText.Format(Strings.UndoOf, entry.Request.Target));
            undo.Click += (_, _) => Run(() => UndoAsync([entry.Id], admin));
            SetDock(undo, Dock.Right);
            panel.Children.Add(undo);
        }
        if (entry.Request.Kind is ActionKind.RunTool or ActionKind.UpdateDriver or ActionKind.UpgradeWindows or ActionKind.UpgradePackage && File.Exists(entry.Backup))
        {
            var report = AxoTheme.OpenButton(Strings.OpenReport, entry.Backup!);
            report.Classes.Add("link");
            report.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(report, $"{Strings.OpenReport}{Strings.Colon}{entry.Request.Description}");
            SetDock(report, Dock.Right);
            panel.Children.Add(report);
        }
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0), Spacing = 2 };
        var state = AxoTheme.Badge(CareText.Get("State" + entry.State), entry.State switch
        {
            ActionState.Verified => "AxoStatusReversible",
            ActionState.Conflict or ActionState.Failed => "AxoStatusPartial",
            ActionState.Purged => "AxoStatusIrreversible",
            _ => "AxoTextSecondary",
        });
        state.Margin = new Thickness(0, 0, 12, 0);
        SetDock(state, Dock.Left);
        panel.Children.Add(state);
        text.Children.Add(AxoTheme.Text(entry.Request.Description, 13));
        var target = AxoTheme.Text(entry.Request.Target, 12, secondary: true);
        target.FontFamily = AxoTheme.CodeFont;
        text.Children.Add(target);
        if (entry.Error is not null) text.Children.Add(AxoTheme.Text(entry.Error, 12));
        panel.Children.Add(text);
        return panel;
    }

    private async Task<string?> UndoSessionAsync(Session session)
    {
        // Relu en entier : l'écran ne montre que les premières actions.
        var ids = await Task.Run(() => (session.Admin ? CareModule.Platform.AdminJournal() : _engine!.Journal)?
            .InSession(session.Summary.Id).Where(e => e.CanUndo).Select(e => e.Id).ToList()) ?? [];
        return await UndoAsync(ids, session.Admin);
    }

    private async Task<string?> UndoAsync(List<string> ids, bool admin)
    {
        if (!await CareText.AskAsync(this, CareText.Format(Strings.ConfirmUndo, ids.Count) + (admin ? Strings.AdminNotice : ""))) return null;
        var results = admin ? await CareModule.Platform.UndoAdmin(ids) : await Task.Run(() => _engine!.Undo(ids));
        return CareText.Report(results, ids.Count, ActionState.Undone);
    }

    private async Task<string?> PurgeAsync()
    {
        var rows = _quarantine;
        var admin = rows.Where(r => r.Admin).Select(r => r.Id).ToList();
        var own = rows.Where(r => !r.Admin).Select(r => r.Id).ToList();
        if (!await CareText.AskAsync(this, CareText.Format(Strings.ConfirmPurge, rows.Count, CareText.Size(rows.Sum(r => r.Size)))
            + (admin.Count > 0 ? Strings.AdminNotice : ""))) return null;
        var results = new List<JournalEntry>();
        if (own.Count > 0) results.AddRange(await Task.Run(() => _engine!.Purge(own)));
        if (admin.Count > 0) results.AddRange(await CareModule.Platform.PurgeAdmin(admin));
        return CareText.Report(results, rows.Count, ActionState.Purged);
    }
}
