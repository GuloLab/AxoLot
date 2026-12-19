using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="End">Dernier jour de mises à jour de sécurité, ou null si cette version est inconnue d'AxoLot.</param>
public sealed record WindowsSupport(string Name, int Build, DateOnly? End)
{
    public const string Source = "https://learn.microsoft.com/windows/release-health/";

    /// <summary>Dernière version ouverte à tous les PC. 26H1, réservée à certains PC neufs, n'est pas une mise à niveau.</summary>
    public const string Newest = "26H2";

    /// <summary>Windows 10 22H2 : fin des mises à jour étendues pour les particuliers inscrits.</summary>
    public static readonly DateOnly ExtendedEnd = new(2027, 10, 12);

    /// <summary>Dates relevées le 17 décembre 2026 sur la page de Microsoft : Famille et Pro, puis Entreprise et Éducation.</summary>
    private static readonly Dictionary<int, (string Version, DateOnly Consumer, DateOnly Business)> Dates = new()
    {
        [19045] = ("22H2", new(2025, 10, 14), new(2025, 10, 14)),
        [22000] = ("21H2", new(2023, 10, 10), new(2024, 10, 8)),
        [22621] = ("22H2", new(2024, 10, 8), new(2025, 10, 14)),
        [22631] = ("23H2", new(2025, 11, 11), new(2026, 11, 10)),
        [26100] = ("24H2", new(2026, 10, 13), new(2027, 10, 12)),
        [26200] = ("25H2", new(2027, 10, 12), new(2028, 10, 10)),
        [28000] = ("26H1", new(2028, 3, 14), new(2029, 3, 13)),
        [26300] = ("26H2", new(2028, 10, 10), new(2029, 10, 9)),
    };

    /// <summary>Page « Récupération » masquée par une stratégie : Windows ne l'ouvrira pas. https://learn.microsoft.com/windows/configuration/settings/page-visibility</summary>
    public static bool IsRecoveryHidden
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer");
            return IsHidden(key?.GetValue("SettingsPageVisibility") as string, "recovery");
        }
    }

    internal static bool IsHidden(string? policy, string page) => policy?.Split(':', 2) is [var mode, var pages]
        && pages.Split(';', StringSplitOptions.TrimEntries).Contains(page, StringComparer.OrdinalIgnoreCase) == mode.Trim().Equals("hide", StringComparison.OrdinalIgnoreCase);

    public bool IsWindows10 => Build < 22000;

    public static WindowsSupport Current()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return For(Environment.OSVersion.Version.Build, key?.GetValue("EditionID") as string ?? "");
    }

    /// <summary>Version à laquelle une stratégie retient ce PC, ou null.
    /// https://learn.microsoft.com/windows/client-management/mdm/policy-csp-update#targetreleaseversion</summary>
    public static string? PinnedVersion()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
        return Pinned(key?.GetValue("TargetReleaseVersion"), key?.GetValue("TargetReleaseVersionInfo"));
    }

    /// <summary>Forme documentée : 1 et la version à côté. Des outils écrivent la version directement à la place du 1 : signalée aussi.</summary>
    internal static string? Pinned(object? enabled, object? info) => enabled switch
    {
        1 => info is string { Length: > 0 } version ? version : null,
        string { Length: > 1 } version => version,
        _ => null,
    };

    internal static WindowsSupport For(int build, string edition)
    {
        // ProductName annonce encore « Windows 10 » sous Windows 11 : seul le numéro de build est fiable.
        var name = build >= 22000 ? "Windows 11" : "Windows 10";
        if (!Dates.TryGetValue(build, out var dates)) return new($"{name} (build {build})", build, null);
        bool Is(string prefix) => edition.StartsWith(prefix, StringComparison.Ordinal);
        // Éditions longue durée (EnterpriseS, IoTEnterpriseS) : autre calendrier, non suivi ici.
        DateOnly? end = Is("EnterpriseS") ? null : Is("Enterprise") || Is("Education") ? dates.Business : Is("Core") || Is("Professional") ? dates.Consumer : null;
        return new($"{name} {dates.Version}", build, end);
    }
}
