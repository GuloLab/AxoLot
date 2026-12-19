using System.Diagnostics;
using System.Runtime.InteropServices;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Family">Nom de famille du paquet, stable d'une version à l'autre.</param>
/// <param name="Package">Nom complet du paquet installé pour ce compte.</param>
public sealed record StoreApp(string Family, string Package)
{
    /// <summary>Clé de son nom dans les textes.</summary>
    public string Id => Family[..Family.IndexOf('_')].Replace('.', '_');

    public string StorePage => "ms-windows-store://pdp/?PFN=" + Family;
}

/// <summary>
/// Applications livrées avec Windows dont on peut se passer. Liste fermée, d'après KUDU (MIT) : ni composant de Windows,
/// ni application dont les données n'existent que sur ce PC, comme Pense-bêtes ou l'Enregistreur vocal.
/// </summary>
public static class StoreApps
{
    public const string Source = "https://learn.microsoft.com/powershell/module/appx/remove-appxpackage";

    internal static readonly string[] Known =
    [
        "Clipchamp.Clipchamp_yxz26nhyzhsrt", "MicrosoftWindows.Client.WebExperience_cw5n1h2txyewy", "Microsoft.SkypeApp_kzf8qxf38zg5c",
        .. new[]
        {
            "Microsoft.BingNews", "Microsoft.BingWeather", "Microsoft.BingSearch", "Microsoft.Copilot", "Microsoft.GetHelp", "Microsoft.Getstarted", "Microsoft.MicrosoftSolitaireCollection",
            "Microsoft.MicrosoftOfficeHub", "Microsoft.OutlookForWindows", "Microsoft.PowerAutomateDesktop", "Microsoft.Todos", "Microsoft.Windows.DevHome", "Microsoft.WindowsFeedbackHub",
            "Microsoft.YourPhone", "Microsoft.GamingApp", "Microsoft.XboxGamingOverlay", "Microsoft.XboxApp", "Microsoft.Edge.GameAssist", "MSTeams", "MicrosoftCorporationII.QuickAssist",
            "MicrosoftCorporationII.MicrosoftFamily", "Microsoft.549981C3F5F10", "Microsoft.WindowsMaps", "Microsoft.People", "Microsoft.Office.OneNote", "Microsoft.Microsoft3DViewer",
            "Microsoft.MixedReality.Portal", "Microsoft.MSPaint", "Microsoft.ZuneVideo",
        }.Select(n => n + "_8wekyb3d8bbwe"),
    ];

    /// <summary>Présentes pour ce compte.</summary>
    public static List<StoreApp> Read() => [.. Known.SelectMany(f => Packages(f).Take(1).Select(p => new StoreApp(f, p)))];

    internal static string[] Packages(string family)
    {
        uint count = 0, length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, null) != 122 || count == 0) return []; // 122, « mémoire trop petite » : il y a une réponse
        var (names, buffer) = (new nint[count], new char[length]);
        return GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) == 0 ? new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] nint[]? names, ref uint length, [Out] char[]? buffer);
}

/// <summary>Retire une application de la liste fermée, pour ce compte seulement. Cible : nom de famille. Le Store permet de la remettre, sans ses données.</summary>
internal sealed class StoreAppHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.RemoveStoreApp;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request) => new(Installed(request.Target), 0);

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry)
    {
        var package = Installed(entry.Request.Target);
        if (package != entry.Before) throw new SafetyException(Messages.TargetChanged);
        // Nom donné par Windows, contrôlé quand même avant d'entrer dans une commande.
        if (!package.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '~')) throw new SafetyException(Messages.TargetForbidden);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-Command", $"$ProgressPreference='SilentlyContinue'; Remove-AppxPackage -Package '{package}' -ErrorAction Stop"])
        {
            CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
        };
        using var process = Process.Start(start)!;
        process.WaitForExit();
        if (StoreApps.Packages(entry.Request.Target).Length > 0) throw new SafetyException(string.Format(Messages.AppNotRemoved, process.ExitCode));
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.AppNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) => StoreApps.Packages(entry.Request.Target).Length == 0 ? ActualState.After : ActualState.Before;

    private static string Installed(string family) => !StoreApps.Known.Contains(family) ? throw new SafetyException(Messages.TargetForbidden)
        : StoreApps.Packages(family) is [var package, ..] ? package : throw new SafetyException(Messages.ProgramGone);
}
