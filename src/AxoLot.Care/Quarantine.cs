using Avalonia;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Propose de rendre tout de suite la place d'un nettoyage. Sans accord, les fichiers restent en quarantaine.</summary>
internal static class Quarantine
{
    /// <returns>Le message à afficher, ou null si rien n'a été supprimé.</returns>
    public static async Task<string?> OfferAsync(Visual view, SafetyEngine engine, IEnumerable<JournalEntry> results, Action<string> status)
    {
        var kept = results.Where(r => r.CanPurge).ToList();
        if (kept.Count == 0) return null;
        var size = CareText.Size(kept.Sum(r => r.Size));
        if (!await CareText.AskAsync(view, CareText.Format(Strings.FreeConfirm, size, kept.Count), CareText.Format(Strings.FreeYes, size), Strings.FreeNo)) return null;
        status(Strings.FreeRunning);
        var freed = await Task.Run(() => engine.Purge(kept.Select(r => r.Id)).Where(r => r.State == ActionState.Purged).ToList());
        return CareText.Format(Strings.FreeDone, CareText.Size(freed.Sum(r => r.Size)), freed.Count)
            + (freed.Count < kept.Count ? " " + CareText.Format(Strings.FreeLeft, kept.Count - freed.Count) : "");
    }
}
