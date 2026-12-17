using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoKit.Core;
using AxoKit.UI;
using AxoKit.Windows;
using Microsoft.Data.Sqlite;

namespace AxoKit.Care;

/// <summary>Machine à remonter : journal de toutes les actions, annulation et purge.</summary>
public sealed class HistoryView : DockPanel
{
    // ponytail: liste simple et plafonnée ; ajouter une pagination si un nettoyage réel la dépasse au lot 3.
    private const int MaxShown = 500;
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    private sealed record Row(JournalEntry Entry, bool Admin);
    private sealed record Content(SafetyEngine Engine, List<Row> Rows, List<Row> Quarantine, string? Notice);

    private readonly StackPanel _sessions = new() { Spacing = 12 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _quarantineText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _purge = new();
    private SafetyEngine? _engine;
    private List<Row> _quarantine = [];
    private bool _started;

    public HistoryView()
    {
        Margin = new Thickness(24);
        _purge.Click += (_, _) => Run(PurgeAsync);
        var trial = new Button { Content = Strings.Trial };
        trial.Click += (_, _) => Run(TrialAsync);
        var refresh = new Button { Content = Strings.Refresh };
        refresh.Click += (_, _) => Run(() => Task.FromResult<string?>(null));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 16),
            Children =
            {
                new TextBlock { Text = Strings.HistoryTitle, FontSize = 26, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = Strings.HistoryIntro, Opacity = 0.8, TextWrapping = TextWrapping.Wrap },
                _quarantineText,
                new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { trial, refresh, _purge } },
                _status,
            },
        };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _sessions });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_started) return;
        _started = true;
        Run(() => Task.FromResult<string?>(null));
    }

    /// <summary>Exécute une opération, bloque l'écran pendant ce temps, puis relit le journal.</summary>
    private async void Run(Func<Task<string?>> operation)
    {
        IsEnabled = false;
        string? message;
        try { message = await operation(); }
        catch (Exception e) when (IsExpected(e)) { message = e.Message; }

        try
        {
            var engine = _engine;
            var loaded = await Task.Run(() => Load(engine));
            _engine = loaded.Engine;
            Show(loaded);
            message ??= loaded.Notice;
        }
        catch (Exception e) when (IsExpected(e)) { message = e.Message; }
        _status.Text = message;
        _status.IsVisible = message is not null;
        IsEnabled = true;
    }

    private static Content Load(SafetyEngine? engine)
    {
        string? notice = null;
        if (engine is null)
        {
            engine = WindowsSafety.CreateUserEngine();
            try
            {
                var recovered = engine.Recover().Count;
                if (recovered > 0) notice = Text(Strings.Recovered, recovered);
            }
            catch (SafetyException) { } // une autre fenêtre travaille : ses actions en cours ne sont pas interrompues
        }
        var rows = engine.Journal.Recent(MaxShown).Select(e => new Row(e, false)).ToList();
        var kept = engine.Journal.WithStates(ActionState.Verified).Select(e => new Row(e, false)).ToList();
        try
        {
            if (WindowsSafety.OpenAdminJournal() is { } admin)
            {
                rows.AddRange(admin.Recent(MaxShown).Select(e => new Row(e, true)));
                kept.AddRange(admin.WithStates(ActionState.Verified).Select(e => new Row(e, true)));
            }
        }
        catch (Exception e) when (IsExpected(e)) { notice = Text(Strings.AdminUnreadable, e.Message); }
        return new(engine, [.. rows.OrderByDescending(r => r.Entry.CreatedAt).Take(MaxShown)], [.. kept.Where(r => r.Entry.CanPurge)], notice);
    }

    private void Show(Content loaded)
    {
        _quarantine = loaded.Quarantine;
        var old = _quarantine.Count(r => r.Entry.CreatedAt < DateTimeOffset.Now.AddDays(-7));
        _quarantineText.Text = _quarantine.Count == 0
            ? Strings.QuarantineEmpty
            : Text(Strings.QuarantineSize, _quarantine.Count, Size(_quarantine.Sum(r => r.Entry.Size)))
                + (old > 0 ? " " + Text(Strings.QuarantineOld, old) : "");
        _purge.Content = Text(Strings.PurgeButton, _quarantine.Count);
        _purge.IsVisible = _quarantine.Count > 0;

        _sessions.Children.Clear();
        if (loaded.Rows.Count == 0) _sessions.Children.Add(new TextBlock { Text = Strings.HistoryEmpty, Opacity = 0.8 });
        foreach (var session in loaded.Rows.GroupBy(r => (r.Entry.SessionId, r.Admin)))
            _sessions.Children.Add(BuildSession([.. session]));
        if (loaded.Rows.Count == MaxShown)
            _sessions.Children.Add(new TextBlock { Text = Text(Strings.HistoryLimit, MaxShown), Opacity = 0.8 });
    }

    private Border BuildSession(List<Row> rows)
    {
        var date = rows[^1].Entry.CreatedAt.LocalDateTime;
        var list = new StackPanel { Spacing = 10 };
        list.Children.Add(new TextBlock
        {
            Text = Text(Strings.SessionHeader, date, rows.Count, rows[0].Admin ? " · " + Strings.AdminTag : ""),
            FontWeight = FontWeight.SemiBold,
        });
        foreach (var row in rows) list.Children.Add(BuildRow(row));

        var undoable = rows.Where(r => r.Entry.CanUndo).ToList();
        if (undoable.Count > 1)
        {
            var all = new Button { Content = Text(Strings.UndoSession, undoable.Count) };
            AutomationProperties.SetName(all, Text(Strings.UndoSessionOf, date.ToString("f", French)));
            all.Click += (_, _) => Run(() => UndoAsync(undoable));
            list.Children.Add(all);
        }
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16),
            Child = list,
        };
    }

    private DockPanel BuildRow(Row row)
    {
        var entry = row.Entry;
        var panel = new DockPanel();
        if (entry.CanUndo)
        {
            var undo = new Button { Content = Strings.Undo, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(undo, Text(Strings.UndoOf, entry.Request.Target));
            undo.Click += (_, _) => Run(() => UndoAsync([row]));
            SetDock(undo, Dock.Right);
            panel.Children.Add(undo);
        }
        var state = Strings.ResourceManager.GetString("State" + entry.State, French);
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(new TextBlock { Text = $"{state} · {entry.Request.Description}", TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = entry.Request.Target, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
        if (entry.Error is not null)
            text.Children.Add(new TextBlock { Text = entry.Error, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(text);
        return panel;
    }

    private async Task<string?> TrialAsync()
    {
        if (_engine is not { } engine) return null;
        var plan = await Task.Run(() =>
        {
            Directory.CreateDirectory(WindowsSafety.TrialFolder);
            var file = Path.Combine(WindowsSafety.TrialFolder, $"essai-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
            File.WriteAllText(file, Strings.TrialDescription);
            return engine.Preview([new(ActionKind.QuarantineFile, file, null, Strings.TrialDescription, Risk.Low, Strings.TrialSource)]);
        });
        var item = plan.Items[0];
        if (item.Refusal is not null) return item.Refusal;
        var question = Text(Strings.ConfirmPreview, item.Request.Description, item.Request.Target, Size(item.Snapshot!.Size),
            Strings.ResourceManager.GetString("Risk" + item.Request.Risk, French)!,
            Strings.ResourceManager.GetString("Reversibility" + item.Reversibility, French)!, item.Request.Source);
        return await AskAsync(question) ? Report(await Task.Run(() => engine.Execute(plan.Confirm())), 1, ActionState.Verified) : null;
    }

    private async Task<string?> UndoAsync(List<Row> rows)
    {
        if (!await AskAsync(Text(Strings.ConfirmUndo, rows.Count) + Notice(rows))) return null;
        return Report(await ApplyAsync(rows, e => e.Undo, ElevatedClient.UndoAsync), rows.Count, ActionState.Undone);
    }

    private async Task<string?> PurgeAsync()
    {
        var rows = _quarantine;
        var size = Size(rows.Sum(r => r.Entry.Size));
        if (!await AskAsync(Text(Strings.ConfirmPurge, rows.Count, size) + Notice(rows))) return null;
        return Report(await ApplyAsync(rows, e => e.Purge, ElevatedClient.PurgeAsync), rows.Count, ActionState.Purged);
    }

    private async Task<List<JournalEntry>> ApplyAsync(List<Row> rows,
        Func<SafetyEngine, Func<IEnumerable<string>, IReadOnlyList<JournalEntry>>> local,
        Func<IEnumerable<string>, Task<IReadOnlyList<JournalEntry>>> elevated)
    {
        var results = new List<JournalEntry>();
        var own = rows.Where(r => !r.Admin).Select(r => r.Entry.Id).ToList();
        var admin = rows.Where(r => r.Admin).Select(r => r.Entry.Id).ToList();
        if (own.Count > 0) results.AddRange(await Task.Run(() => local(_engine!)(own)));
        if (admin.Count > 0) results.AddRange(await elevated(admin));
        return results;
    }

    private Task<bool> AskAsync(string message) =>
        TopLevel.GetTopLevel(this) is Window owner ? ConfirmDialog.AskAsync(owner, message) : Task.FromResult(false);

    private static string Notice(List<Row> rows) => rows.Any(r => r.Admin) ? Strings.AdminNotice : "";

    private static string Report(IReadOnlyCollection<JournalEntry> results, int expected, ActionState success)
    {
        var ok = results.Count(r => r.State == success);
        return ok == expected ? Text(Strings.ResultOk, ok) : Text(Strings.ResultPartial, ok, expected - ok);
    }

    private static string Text(string format, params object[] values) => string.Format(French, format, values);

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => Text(Strings.Bytes, bytes),
        < 1024 * 1024 => Text("{0:0.#} Ko", bytes / 1024d),
        < 1024L * 1024 * 1024 => Text("{0:0.#} Mo", bytes / 1048576d),
        _ => Text("{0:0.##} Go", bytes / 1073741824d),
    };

    private static bool IsExpected(Exception e) =>
        e is SafetyException or IOException or UnauthorizedAccessException or Win32Exception or SqliteException;
}
