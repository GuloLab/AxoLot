using AxoKit.Care;
using AxoKit.Core;
using AxoKit.UI;

namespace AxoKit.Home;

/// <summary>Résumé des journaux, en lecture seule.</summary>
/// <param name="Freed">Octets réellement rendus au disque : seule une purge en libère.</param>
/// <param name="Kept">Octets encore en quarantaine.</param>
internal sealed record Activity(long Freed, long Kept, List<(DateTimeOffset Time, string Text, int Count)> Recent)
{
    public static Activity Read() => From(Checks.Journals());

    internal static Activity From(List<Journal> journals) => new(
        journals.SelectMany(j => j.WithStates(ActionState.Purged)).Sum(e => e.Size),
        journals.SelectMany(j => j.WithStates(ActionState.Verified)).Where(e => e.CanPurge).Sum(e => e.Size),
        [.. journals.SelectMany(j => j.Sessions(5).Select(s => (s.CreatedAt, j.InSession(s.Id, 1)[0].Request.Description, s.Count)))
            .OrderByDescending(s => s.CreatedAt).Take(5)]);

    public static string Ago(TimeSpan span) => span switch
    {
        { TotalMinutes: < 1 } => Strings.AgoNow,
        { TotalHours: < 1 } => CareText.Format(Strings.AgoMinutes, (int)span.TotalMinutes),
        { TotalDays: < 1 } => CareText.Format(Strings.AgoHours, (int)span.TotalHours),
        _ => CareText.Format(Strings.AgoDays, (int)span.TotalDays),
    };
}
