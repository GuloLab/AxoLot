using AxoLot.Core;

namespace AxoLot.Home;

/// <summary>Ce que l'accueil et les écrans « Comprendre » demandent au système. Windows et Linux ont chacun le leur, choisi par le programme.</summary>
/// <param name="Events">Faits gardés par le système depuis une date. Le deuxième paramètre reçoit les journaux illisibles.</param>
/// <param name="Programs">Inventaire à comparer au précédent. Vide si le système date lui-même ses installations.</param>
/// <param name="AdminReports">Rapports réservés à l'administrateur, lus à la demande. null : tout est déjà dans Events.</param>
/// <param name="Drives">Disques du PC, sans les clés USB ni les volumes techniques.</param>
/// <param name="Checks">Constats propres au système, en plus des constats communs.</param>
/// <param name="CrashSource">Page officielle d'un arrêt sans code d'erreur.</param>
/// <param name="Quick">Quatrième accès rapide de l'accueil.</param>
public sealed record HomePlatform(Func<DateTimeOffset, ICollection<string>, List<PcEvent>> Events, Func<List<InstalledItem>> Programs,
    Func<Task<IReadOnlyList<PcEvent>>>? AdminReports, Func<string, DriverFile> Driver, Func<List<SsdHealth>> Ssds, Func<List<BatteryHealth>> Batteries,
    string BatterySource, Func<IEnumerable<DriveInfo>> Drives, IReadOnlyList<(string Name, Func<IEnumerable<Check>> Run)> Checks,
    string CrashSource, (string Icon, string Page) Quick, Action OpenUpdates);
