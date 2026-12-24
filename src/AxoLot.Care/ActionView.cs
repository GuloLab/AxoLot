using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Écran qui lit un état, propose des actions confirmées une à une, puis relit l'état réel.</summary>
public abstract class ActionView : DockPanel
{
    private readonly string _intro;
    private readonly TextBlock _status;
    private readonly Stopwatch _watch = new();
    private bool _running;

    protected StackPanel List { get; } = new() { Spacing = 8 };

    /// <summary>Sous le titre, visible seulement pendant un travail qui sait dire où il en est.</summary>
    private protected ProgressCard Progress { get; } = new();

    /// <summary>Ce qui a empêché la dernière lecture. L'écran l'affiche à la place de son introduction ; les tests le contrôlent.</summary>
    internal string? LoadError { get; private set; }

    /// <param name="title">Null quand la vue est une partie d'un autre écran.</param>
    protected ActionView(ScreenTitle? title, string intro, params Control[] actions)
    {
        _intro = intro;
        _status = AxoTheme.Text(intro, 13, secondary: true);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = title is { } name ? AxoTheme.Header(name, _status, actions) : _status;
        if (title is null) _status.Margin = new Thickness(0, 10, 0, 8);
        SetDock(header, Dock.Top);
        Children.Add(header);
        SetDock(Progress, Dock.Top);
        Children.Add(Progress);
    }

    /// <summary>Lit l'état hors du fil d'affichage, puis met l'écran à jour.</summary>
    protected abstract Task LoadAsync();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run();
    }

    protected async void Run(Func<Task<string?>>? operation = null)
    {
        if (_running) return;
        _running = true;
        IsEnabled = false;
        _watch.Restart();
        // Certains outils durent plus de dix minutes : le temps écoulé montre que rien n'est figé.
        var timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => _status.Text = _watch.IsRunning ? CareText.Format(Strings.Working, _watch.Elapsed.ToString(@"m\:ss", null)) : Strings.WaitingConsent);
        timer.Start();
        string? message = LoadError = null;
        try { message = operation is null ? null : await operation(); }
        catch (Exception e) when (CareText.IsExpected(e)) { message = e.Message; }
        try { await LoadAsync(); }
        catch (Exception e) when (CareText.IsExpected(e)) { message ??= LoadError = e.Message; }
        timer.Stop();
        Progress.IsVisible = false;
        _status.Text = message ?? _intro;
        IsEnabled = true;
        _running = false;
    }

    /// <summary>Aperçu, accord, exécution. L'annulation éventuelle se fait ensuite depuis l'historique.</summary>
    /// <param name="details">Ce que l'utilisateur doit savoir avant d'accepter.</param>
    /// <param name="report">Reçoit le message à afficher.</param>
    /// <returns>Résultats, ou null si rien n'a été lancé.</returns>
    protected async Task<IReadOnlyList<JournalEntry>?> ApplyAsync(IReadOnlyList<ActionRequest> requests, bool admin, string details, Action<string> report)
    {
        var engine = admin ? null : await Task.Run(() => CareModule.Platform.CreateUserEngine());
        return await ApplyAsync(await Task.Run(() => engine?.Preview(requests) ?? CareModule.Platform.PreviewAdmin(requests)), engine, details, report);
    }

    /// <param name="plan">Aperçu déjà fait, par exemple par le processus admin quand lui seul peut lire les cibles.</param>
    /// <param name="engine">Null pour le processus admin.</param>
    private protected async Task<IReadOnlyList<JournalEntry>?> ApplyAsync(Plan plan, SafetyEngine? engine, string details, Action<string> report)
    {
        var ready = plan.Items.Where(i => i.Refusal is null).ToList();
        if (ready.Count == 0)
        {
            report(plan.Items.Count == 0 ? Strings.AlreadyDone : plan.Items[0].Refusal!);
            return null;
        }
        var refused = string.Concat(plan.Items.Where(i => i.Refusal is not null).Select(i => $"\n• {i.Request.Description}{Strings.Colon}{i.Refusal}"));
        var question = details + "\n\n" + CareText.Format(Strings.ActionFacts, CareText.Get("Risk" + ready.Max(i => i.Request.Risk)),
                CareText.Get("Reversibility" + ready.Max(i => i.Reversibility)), string.Join("\n", ready.Select(i => i.Request.Source).Distinct()))
            + (refused.Length > 0 ? "\n\n" + Strings.ActionRefused + refused : "") + (engine is null ? Strings.AdminNotice : "");
        _watch.Reset(); // rien ne tourne tant que l'utilisateur n'a pas répondu
        var agreed = await CareText.AskAsync(this, question);
        _watch.Start();
        if (!agreed) return null;

        // Les autres actions sont courtes, ou lancent un outil qui ne dit pas où il en est.
        var finished = false;
        var steps = ready[0].Request.Kind is ActionKind.UpgradePackage or ActionKind.UpdateDriver or ActionKind.UpgradeWindows or ActionKind.ShredFile or ActionKind.UpdateAxoLot
            ? new Progress<ActionProgress>(step => { if (!finished) Progress.Show(step); }) : null;
        IReadOnlyList<JournalEntry> results;
        try { results = engine is null ? await CareModule.Platform.ExecuteAdmin(plan, steps) : await ToTheEnd(() => engine.Execute(plan.Confirm(), steps: steps), ready[0].Request.Kind == ActionKind.UpdateAxoLot); }
        finally { finished = true; }
        var failed = results.Where(r => r.State != ActionState.Verified && r.Error is not null).ToList();
        var summary = CareText.Report(results, results.Count, ActionState.Verified);
        report(failed.Count == 0 ? summary : results.Count == 1 ? failed[0].Error!
            : summary + "\n" + string.Join("\n", failed.Select(f => $"{f.Request.Description}{Strings.Colon}{f.Error}")));
        return results;
    }

    /// <summary>Fermer la fenêtre n'interrompt pas une installation : le processus attend ce fil, puis s'arrête.</summary>
    /// <param name="self">Mise à jour d'AxoLot : son installateur attend au contraire la fin de ce processus pour le remplacer. L'historique conclut à la réouverture.</param>
    private static Task<T> ToTheEnd<T>(Func<T> action, bool self)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try { result.SetResult(action()); }
            catch (Exception e) { result.SetException(e); }
        }) { IsBackground = self }.Start();
        return result.Task;
    }

    /// <summary>Raccourci quand seul le message compte.</summary>
    protected async Task<string?> ApplyAsync(IReadOnlyList<ActionRequest> requests, bool admin, string details)
    {
        string? message = null;
        await ApplyAsync(requests, admin, details, text => message = text);
        return message;
    }

    /// <summary>Ligne commune : icône, titre, détails, puis étiquettes et commandes à droite.</summary>
    protected static Border Row(string icon, string color, string title, string? details, params Control[] right)
    {
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { AxoTheme.Text(title, 14, weight: FontWeight.SemiBold) } };
        if (!string.IsNullOrEmpty(details)) text.Children.Add(AxoTheme.Text(details, 12, secondary: true));
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        foreach (var control in right) control.VerticalAlignment = VerticalAlignment.Center;
        side.Children.AddRange(right);
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 14, Children = { AxoTheme.IconTile(icon, color), text, side } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(side, 2);
        var card = AxoTheme.Card(row);
        card.Padding = new Thickness(16, 10);
        return card;
    }

    /// <summary>Titre de section dans une liste de lignes.</summary>
    protected static TextBlock Section(string title)
    {
        var heading = AxoTheme.Heading(title);
        heading.Margin = new Thickness(0, 10, 0, 0);
        return heading;
    }

    protected static Button Action(string text, string target, Action run)
    {
        var button = new Button { Content = text };
        AutomationProperties.SetName(button, $"{text}{Strings.Colon}{target}");
        button.Click += (_, _) => run();
        return button;
    }

    /// <summary>Ouvre une page de Windows ou un site officiel, à la demande.</summary>
    protected static void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    protected static bool Contains(string? search, params string?[] texts) =>
        string.IsNullOrWhiteSpace(search) || texts.Any(t => t?.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);

    protected void Header(string title, Control? action)
    {
        var header = new DockPanel();
        if (action is not null)
        {
            DockPanel.SetDock(action, Dock.Right);
            header.Children.Add(action);
        }
        header.Children.Add(Section(title));
        List.Children.Add(header);
    }

    protected static Border Nothing(string? error, string title, string text) =>
        error is null ? Row(Icons.Ok, "AxoStatusReversible", title, text) : Row(Icons.Warning, "AxoStatusPartial", Strings.UpdatesFailed, error);

    protected static HashSet<string> Done(IReadOnlyList<JournalEntry>? results, params ActionState[] states) =>
        results?.Where(r => states.Contains(r.State)).Select(r => r.Request.Target).ToHashSet() ?? [];
}
