using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="Version">« 26H2 ».</param>
public sealed record WindowsVersion(string Id, string Title, string Version);

/// <summary>Passage à une version plus récente de Windows, proposé par Windows Update pour ce PC. Aucune autre source.</summary>
public static partial class WindowsUpgrade
{
    public const string Source = "https://support.microsoft.com/windows/get-the-latest-windows-update-7d20e88c-0568-483a-37bc-c3885390d212";
    /// <summary>Page officielle de l'Assistant d'installation, quand Windows Update ne propose rien.</summary>
    public const string Assistant = "https://www.microsoft.com/software-download/windows11";

    /// <summary>Marge large pour une mise à niveau complète. Entre deux versions proches, Windows n'active souvent que quelques Mo.</summary>
    public const long Space = 20L * 1024 * 1024 * 1024;

    /// <summary>Catégorie « Upgrades » de Windows Update.</summary>
    private const string Upgrades = "3689bdc8-b205-4af4-8d4a-a63924c5e9d5";

    /// <summary>« 24H2 », ou vide si Windows ne le dit pas.</summary>
    public static string Current
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return key?.GetValue("DisplayVersion") as string ?? "";
        }
    }

    /// <summary>Accès réseau : à n'appeler que sur demande de l'utilisateur.</summary>
    public static List<WindowsVersion> Search() => DriverUpdates.SearchSoftware(update =>
    {
        var categories = new List<string>();
        foreach (var category in update.Child("Categories").Items()) categories.Add((string)category["CategoryID"]!);
        return Read((string)update["Title"]!, categories) is { } version && IsNewer(version, Current) ? new WindowsVersion((string)update.Child("Identity")["UpdateID"]!, (string)update["Title"]!, version) : null;
    });

    /// <returns>Version annoncée, ou null si ce n'est pas un passage de version : un correctif mensuel cite aussi la version, avec un numéro de KB.</returns>
    internal static string? Read(string title, IEnumerable<string> categories) =>
        Name().Match(title) is { Success: true } match && (categories.Contains(Upgrades, StringComparer.OrdinalIgnoreCase) || Whole().IsMatch(title)) ? match.Groups[1].Value : null;

    /// <summary>L'année puis le semestre : l'ordre des lettres suffit.</summary>
    public static bool IsNewer(string version, string current) => Version().IsMatch(current) && string.CompareOrdinal(version, current) > 0;

    internal static bool IsVersion(string? text) => text is not null && Version().IsMatch(text);

    [GeneratedRegex(@"\b(\d{2}H[12])\b")]
    private static partial Regex Name();

    [GeneratedRegex(@"^Windows 1[01][^()]*\b\d{2}H[12]$")]
    private static partial Regex Whole();

    [GeneratedRegex(@"^\d{2}H[12]\z")]
    private static partial Regex Version();

    /// <returns>Ce qui empêche de commencer, ou null.</returns>
    public static string? Obstacle()
    {
        if (DriverUpdates.RestartNeeded) return Messages.DriverRestartFirst;
        if (new DriveInfo(Environment.SystemDirectory[..1]).AvailableFreeSpace < Space) return Messages.UpgradeSpace;
        return GetSystemPowerStatus(out var power) && power.Plugged == 0 ? Messages.UpgradePower : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Power
    {
        /// <summary>0 : sur batterie. 255 : inconnu.</summary>
        public byte Plugged, Battery, Percent, Saver;
        public int Left, Full;
    }

    [DllImport("kernel32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetSystemPowerStatus(out Power power);
}

/// <summary>Installe une version de Windows proposée par Windows Update. Cible : identifiant de la mise à jour. Argument : version attendue.</summary>
internal sealed class WindowsUpgradeHandler(string data) : IActionHandler
{
    public ActionKind Kind => ActionKind.UpgradeWindows;
    public Reversibility Reversibility => Reversibility.None; // le retour, pendant dix jours, se fait dans les Paramètres de Windows

    public Snapshot Capture(ActionRequest request)
    {
        if (!Guid.TryParseExact(request.Target, "D", out _) || !WindowsUpgrade.IsVersion(request.Argument)) throw new SafetyException(Messages.TargetForbidden);
        if (!WindowsUpgrade.IsNewer(request.Argument!, WindowsUpgrade.Current)) throw new SafetyException(Messages.AlreadyDone);
        if (WindowsUpgrade.Obstacle() is { } obstacle) throw new SafetyException(obstacle);
        return new(WindowsUpgrade.Current, 0);
    }

    public string Prepare(string id, ActionRequest request)
    {
        Directory.CreateDirectory(Path.Combine(data, "reports"));
        using var report = Open(id);
        report.WriteLine($"{request.Description}, {DateTime.Now:g}");
        DriverHandler.EnsurePoint(report);
        return Report(id);
    }

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> progress)
    {
        using var report = Open(entry.Id);
        try
        {
            var restart = DriverUpdates.Install(Guid.ParseExact(entry.Request.Target, "D"), "Software", update =>
            {
                var categories = new List<string>();
                foreach (var category in update.Child("Categories").Items()) categories.Add((string)category["CategoryID"]!);
                // Ce que l'utilisateur a accepté et ce que Windows Update va installer doivent être la même version.
                if (WindowsUpgrade.Read((string)update["Title"]!, categories) != entry.Request.Argument) throw new SafetyException(Messages.TargetChanged);
            }, () => report.WriteLine(DriverHandler.Started), progress);
            if (restart) report.WriteLine(Messages.RestartToFinish);
            report.WriteLine(DriverHandler.Done);
        }
        catch (SafetyException e)
        {
            report.WriteLine(e.Message);
            throw;
        }
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.UpgradeNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) => DriverHandler.Inspect(File.Exists(Report(entry.Id)) ? File.ReadLines(Report(entry.Id)) : []);

    private string Report(string id) => Path.Combine(data, "reports", id + ".txt");

    private StreamWriter Open(string id) => new(Report(id), append: true, Encoding.UTF8) { AutoFlush = true };
}
