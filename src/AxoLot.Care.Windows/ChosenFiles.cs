using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Quarantaine de fichiers personnels cochés un par un : aperçu, accord, puis action.</summary>
internal static class ChosenFiles
{
    private const int MaxNames = 12;

    /// <param name="confirm">Question, avec le nombre et la taille.</param>
    /// <returns>Les résultats, ou la raison pour laquelle rien n'a été lancé.</returns>
    public static async Task<(IReadOnlyList<JournalEntry> Results, string? Stopped)> QuarantineAsync(Control view, TextBlock status, ActionRequest[] requests, string confirm)
    {
        status.Text = Strings.CleanChecking;
        var (engine, plan) = await Task.Run(() =>
        {
            var e = CareModule.Platform.CreateUserEngine();
            e.Recover();
            return (e, e.Preview(requests));
        });
        var ready = plan.Items.Where(i => i.Snapshot is not null).ToList();
        var refused = plan.Items.Count - ready.Count;
        if (ready.Count == 0) return ([], plan.Items.FirstOrDefault()?.Refusal ?? Strings.AlreadyDone);
        var parts = new List<string>
        {
            CareText.Format(confirm, ready.Count, CareText.Size(ready.Sum(i => i.Snapshot!.Size))),
            string.Join("\n", ready.Take(MaxNames).Select(i => "• " + Path.GetFileName(i.Request.Target))) + (ready.Count > MaxNames ? "\n…" : ""),
        };
        if (ready.Exists(i => Duplicates.InOneDrive(i.Request.Target))) parts.Add(Strings.OneDriveNote);
        if (refused > 0) parts.Add(CareText.Format(Strings.CleanRefused, refused));
        if (!await CareText.AskAsync(view, string.Join("\n\n", parts), Strings.CleanRun)) return ([], Strings.CleanCancelled);

        var progress = new Progress<int>(done => status.Text = CareText.Format(Strings.CleanProgress, done, plan.Items.Count));
        return (await Task.Run(() => engine.Execute(plan.Confirm(), progress)), null);
    }
}
