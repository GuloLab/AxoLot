using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.RegularExpressions;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="Id">Identifiant de la mise à jour chez Microsoft.</param>
/// <param name="Current">Pilote en service, ou null si le périphérique n'a pas été reconnu.</param>
public sealed record DriverUpdate(string Id, string HardwareId, string Title, string? Provider, DateTime Date, long Size, InstalledDriver? Current)
{
    /// <summary>Windows Update propose parfois un pilote plus ancien que celui du fabricant.</summary>
    public bool IsOlder => Current?.Date > Date;
}

/// <param name="Inf">Fichier du pilote dans Windows : « oem12.inf » s'il a été ajouté, un autre nom s'il est livré avec Windows.</param>
/// <param name="Problem">Code d'erreur du Gestionnaire de périphériques, ou 0.</param>
public sealed record InstalledDriver(string Device, string Version, DateTime? Date, string Inf, uint Problem = 0);

/// <summary>Pilotes proposés par Windows Update pour ce PC. Aucune autre source.</summary>
public static partial class DriverUpdates
{
    public const string Source = "https://learn.microsoft.com/windows/win32/wua_sdk/portal-client";

    private const int Succeeded = 2; // OperationResultCode

    /// <summary>Choix fait dans Windows ou par un administrateur : ne pas recevoir de pilotes. AxoLot le respecte.</summary>
    public static bool IsDisabled
    {
        get
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = machine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
            return key?.GetValue("ExcludeWUDriversInQualityUpdate") is 1;
        }
    }

    public static bool RestartNeeded => Guard(() =>
    {
        using var info = ComObject.Create("Microsoft.Update.SystemInfo");
        return (bool)info["RebootRequired"]!;
    });

    /// <summary>Accès réseau : à n'appeler que sur demande de l'utilisateur. Dure souvent une demi-minute.</summary>
    /// <param name="firmware">Nombre de microprogrammes (BIOS…) écartés : une erreur y serait impossible à annuler.</param>
    public static List<DriverUpdate> Search(out int firmware)
    {
        var skipped = 0;
        var devices = Devices();
        var list = Guard(() =>
        {
            var found = new List<DriverUpdate>();
            using var session = ComObject.Create("Microsoft.Update.Session");
            foreach (var update in Find(session, "IsInstalled=0 and IsHidden=0 and Type='Driver'", online: true))
            {
                var hardware = update["DriverHardwareID"] as string ?? "";
                if (IsFirmware(hardware, update["DriverClass"] as string)) { skipped++; continue; }
                found.Add(new((string)update.Child("Identity")["UpdateID"]!, hardware, (string)update["Title"]!, update["DriverProvider"] as string,
                    (DateTime)update["DriverVerDate"]!, (long)(decimal)update["MaxDownloadSize"]!, Match(devices, hardware)));
            }
            return found;
        });
        firmware = skipped;
        return [.. list.OrderBy(u => u.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Accès réseau. Garde ce que « read » reconnaît.</summary>
    internal static List<T> SearchSoftware<T>(Func<ComObject, T?> read) where T : class => Guard(() =>
    {
        var found = new List<T>();
        using var session = ComObject.Create("Microsoft.Update.Session");
        foreach (var update in Find(session, "IsInstalled=0 and IsHidden=0 and Type='Software'", online: true))
            if (read(update) is T item) found.Add(item);
        return found;
    });

    internal static bool IsFirmware(string hardwareId, string? driverClass) =>
        hardwareId.StartsWith("UEFI\\", StringComparison.OrdinalIgnoreCase) || string.Equals(driverClass, "Firmware", StringComparison.OrdinalIgnoreCase);

    internal sealed record Device(string[] HardwareIds, string[] CompatibleIds, InstalledDriver Driver);

    /// <summary>Le nom exact du matériel d'abord, puis un nom plus général, comme Windows.</summary>
    internal static InstalledDriver? Match(IReadOnlyList<Device> devices, string hardwareId) =>
        (devices.FirstOrDefault(d => d.HardwareIds.Contains(hardwareId, StringComparer.OrdinalIgnoreCase))
            ?? devices.FirstOrDefault(d => d.CompatibleIds.Contains(hardwareId, StringComparer.OrdinalIgnoreCase)))?.Driver;

    /// <summary>Périphériques branchés. Le pilote vient du registre : WMI n'en donne aucun pour un périphérique en panne.</summary>
    internal static List<Device> Devices()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        return Inventory.Query("SELECT DeviceID, Name, HardwareID, CompatibleID, ConfigManagerErrorCode FROM Win32_PnPEntity", o =>
        {
            var id = (string)o["DeviceID"]!;
            using var device = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
            using var driver = device?.GetValue("Driver") is string key ? machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + key) : null;
            DateTime? date = DateTime.TryParseExact(driver?.GetValue("DriverDate") as string, "M-d-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
            return new Device(Texts(o["HardwareID"]), Texts(o["CompatibleID"]),
                new(o["Name"] as string ?? id, driver?.GetValue("DriverVersion") as string ?? "", date, driver?.GetValue("InfPath") as string ?? "", (uint)(o["ConfigManagerErrorCode"] as int? ?? 0)));
        });

        static string[] Texts(object? value) => value is object[] list ? [.. list.OfType<string>()] : [];
    }

    /// <summary>Télécharge puis installe une seule mise à jour. Windows contrôle lui-même la signature.</summary>
    /// <param name="type">« Driver », ou « Software » pour une version de Windows.</param>
    /// <param name="accept">Contrôle de la mise à jour trouvée, avant tout téléchargement.</param>
    /// <param name="starting">Appelé juste avant la première modification.</param>
    /// <returns>Vrai si un redémarrage est nécessaire.</returns>
    internal static bool Install(Guid id, string type, Action<ComObject> accept, Action starting, Action<ActionPhase, int?> report) => Guard(() =>
    {
        using var session = ComObject.Create("Microsoft.Update.Session");
        var query = $"IsInstalled=0 and Type='{type}' and UpdateID='{id:D}'";
        // La recherche faite pour l'utilisateur est encore en mémoire chez Windows : la refaire en ligne prendrait une demi-minute par pilote.
        var update = Find(session, query, online: false).FirstOrDefault() ?? Find(session, query, online: true).FirstOrDefault()
            ?? throw new SafetyException(Messages.DriverGone);
        accept(update);
        if (update["EulaAccepted"] is not true) throw new SafetyException(Messages.DriverLicence);

        using var updates = ComObject.Create("Microsoft.Update.UpdateColl");
        updates.Call("Add", update);
        if (update["IsDownloaded"] is not true)
        {
            var downloader = session.Child("CreateUpdateDownloader");
            downloader["Updates"] = updates;
            var download = downloader.Child("BeginDownload", NoCallback, NoCallback, null);
            Wait(download, ActionPhase.Downloading, report);
            var downloaded = downloader.Child("EndDownload", download);
            if (downloaded["ResultCode"] is not Succeeded) throw new SafetyException(string.Format(Messages.DriverNotDownloaded, Hex((int)downloaded.Child("GetUpdateResult", 0)["HResult"]!)));
        }

        var installer = session.Child("CreateUpdateInstaller");
        if (installer["IsBusy"] is true) throw new SafetyException(Messages.DriverBusy);
        installer["Updates"] = updates;
        installer["AllowSourcePrompts"] = false;
        installer["ForceQuiet"] = true; // aucune fenêtre : personne ne la verrait depuis ce processus
        starting();
        var job = installer.Child("BeginInstall", NoCallback, NoCallback, null);
        Wait(job, ActionPhase.Installing, report);
        var result = installer.Child("EndInstall", job).Child("GetUpdateResult", 0);
        return result["ResultCode"] is Succeeded ? (bool)result["RebootRequired"]!
            : throw new SafetyException(string.Format(Messages.DriverNotInstalled, Hex((int)result["HResult"]!)));
    });

    /// <summary>.NET traduit certains codes de Windows Update en exceptions variées : toutes deviennent un refus expliqué.</summary>
    private static T Guard<T>(Func<T> action)
    {
        try { return ToolHandler.Manage(action); }
        catch (Exception e) when (e is ArgumentException or InvalidCastException or InvalidOperationException or UnauthorizedAccessException or NotImplementedException or NullReferenceException)
        {
            throw new SafetyException(string.Format(Messages.WindowsRefusedCode, e.HResult, e.Message));
        }
    }

    private static string Hex(int code) => "0x" + code.ToString("X8", CultureInfo.InvariantCulture);

    private static void Wait(ComObject job, ActionPhase phase, Action<ActionPhase, int?> report)
    {
        report(phase, null);
        for (var last = 0; job["IsCompleted"] is not true; Thread.Sleep(300))
        {
            var percent = (int)job.Child("GetProgress")["PercentComplete"]!;
            if (percent > last) report(phase, last = percent);
        }
        job.Call("CleanUp");
    }

    private static List<ComObject> Find(ComObject session, string query, bool online)
    {
        session["ClientApplicationID"] = "AxoLot";
        var searcher = session.Child("CreateUpdateSearcher");
        searcher["Online"] = online;
        var result = searcher.Child("Search", query);
        return result["ResultCode"] is Succeeded ? result.Child("Updates").Items() : throw new SafetyException(Messages.DriverSearchFailed);
    }

    private static readonly nint NoCallback = new StrategyBasedComWrappers().GetOrCreateComInterfaceForObject(new Callback(), CreateComInterfaceFlags.None);

    /// <summary>Windows exige ces objets, même quand l'avancement est lu autrement.</summary>
    [GeneratedComClass]
    internal sealed partial class Callback : IDownloadProgress, IDownloadCompleted, IInstallProgress, IInstallCompleted
    {
        void IDownloadProgress.Invoke(nint job, nint arguments) { }
        void IDownloadCompleted.Invoke(nint job, nint arguments) { }
        void IInstallProgress.Invoke(nint job, nint arguments) { }
        void IInstallCompleted.Invoke(nint job, nint arguments) { }
    }

    [GeneratedComInterface, Guid("8C3F1CDD-6173-4591-AEBD-A56A53CA77C1")]
    internal partial interface IDownloadProgress { void Invoke(nint job, nint arguments); }

    [GeneratedComInterface, Guid("77254866-9F5B-4C8E-B9E2-C77A8530D64B")]
    internal partial interface IDownloadCompleted { void Invoke(nint job, nint arguments); }

    [GeneratedComInterface, Guid("E01402D5-F8DA-43BA-A012-38894BD048F1")]
    internal partial interface IInstallProgress { void Invoke(nint job, nint arguments); }

    [GeneratedComInterface, Guid("45F4F6F3-D602-4F98-9A8A-3EFA152AD2D3")]
    internal partial interface IInstallCompleted { void Invoke(nint job, nint arguments); }
}

/// <summary>
/// Installe un pilote de Windows Update. Cible : identifiant de la mise à jour. Argument : matériel visé.
/// Avant toute installation : copie du pilote en service et point de restauration. Le rapport garde les deux.
/// </summary>
internal sealed partial class DriverHandler(string data) : IActionHandler
{
    internal const string Done = "AxoLot: OK", Started = "AxoLot: installation";

    public ActionKind Kind => ActionKind.UpdateDriver;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        if (!Guid.TryParseExact(request.Target, "D", out _) || string.IsNullOrEmpty(request.Argument) || DriverUpdates.IsFirmware(request.Argument, null))
            throw new SafetyException(Messages.TargetForbidden);
        if (DriverUpdates.IsDisabled) throw new SafetyException(Messages.DriversOff);
        if (DriverUpdates.RestartNeeded) throw new SafetyException(Messages.DriverRestartFirst);
        var driver = DriverUpdates.Match(DriverUpdates.Devices(), request.Argument) ?? throw new SafetyException(Messages.DriverNoDevice);
        return new($"{driver.Inf} {driver.Version}".Trim(), 0);
    }

    public string Prepare(string id, ActionRequest request)
    {
        Directory.CreateDirectory(Path.Combine(data, "reports"));
        using var report = Open(id);
        report.WriteLine($"{request.Description}, {DateTime.Now:g}");
        var driver = DriverUpdates.Match(DriverUpdates.Devices(), request.Argument!) ?? throw new SafetyException(Messages.DriverNoDevice);
        // Les autres pilotes sont livrés avec Windows, qui les garde.
        if (Added().IsMatch(driver.Inf))
        {
            var folder = Path.Combine(data, "drivers", id);
            Directory.CreateDirectory(folder);
            if (ToolHandler.Launch(report, "pnputil.exe", "/export-driver", driver.Inf, folder) is var code and not 0) throw new SafetyException(string.Format(Messages.DriversFailed, code));
            report.WriteLine(string.Format(Messages.DriversCopied, folder, folder));
        }
        EnsurePoint(report);
        return Report(id);
    }

    /// <summary>Crée un point de restauration, ou refuse. Protection coupée, un ancien point peut rester dans la liste sans être utilisable.</summary>
    internal static void EnsurePoint(TextWriter report)
    {
        if (!IsProtected()) throw new SafetyException(Messages.RestoreOff);
        if (RecentPoint() is { } date) report.WriteLine(string.Format(Messages.RestoreReused, date));
        else if (ToolHandler.RestorePoint(report, ToolHandler.DriverInstall) is { } error) throw new SafetyException(error);
    }

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> progress)
    {
        using var report = Open(entry.Id);
        try
        {
            var restart = DriverUpdates.Install(Guid.ParseExact(entry.Request.Target, "D"), "Driver", update =>
            {
                // Le matériel montré à l'utilisateur et celui de la mise à jour doivent être les mêmes.
                if (!string.Equals(update["DriverHardwareID"] as string, entry.Request.Argument, StringComparison.OrdinalIgnoreCase)
                    || DriverUpdates.IsFirmware(entry.Request.Argument!, update["DriverClass"] as string)) throw new SafetyException(Messages.TargetChanged);
            }, () => report.WriteLine(Started), progress);
            if (DriverUpdates.Match(DriverUpdates.Devices(), entry.Request.Argument!) is { } now)
            {
                report.WriteLine($"{entry.Before} → {now.Inf} {now.Version}");
                // « Réussi » pour Windows Update ne dit pas que le matériel marche.
                if (now.Problem != 0 && !restart) throw new SafetyException(string.Format(Messages.DriverProblem, now.Device, now.Problem));
            }
            if (restart) report.WriteLine(Messages.RestartToFinish);
            report.WriteLine(Done);
        }
        catch (SafetyException e)
        {
            report.WriteLine(e.Message);
            throw;
        }
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.DriverNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    /// <summary>Une installation commencée sans ligne finale « OK » a pu changer quelque chose.</summary>
    public ActualState Inspect(JournalEntry entry) => Inspect(File.Exists(Report(entry.Id)) ? File.ReadLines(Report(entry.Id)) : []);

    internal static ActualState Inspect(IEnumerable<string> report)
    {
        var lines = report.ToList();
        return lines.LastOrDefault() == Done ? ActualState.After : lines.Contains(Started) ? ActualState.Unknown : ActualState.Before;
    }

    private string Report(string id) => Path.Combine(data, "reports", id + ".txt");

    private StreamWriter Open(string id) => new(Report(id), append: true, Encoding.UTF8) { AutoFlush = true };

    private static bool IsProtected()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore");
        return key?.GetValue("RPSessionInterval") is 1;
    }

    /// <summary>Windows ne crée pas plus d'un point par jour : celui de moins de 24 heures sert alors de sauvegarde.</summary>
    private static DateTime? RecentPoint() => ToolHandler.Manage(() =>
    {
        using var wmi = ComObject.Wmi(@"root\default");
        var last = wmi.Child("InstancesOf", "SystemRestore").Items().Select(p => ManagementDateTimeConverter.ToDateTime((string)p["CreationTime"]!)).DefaultIfEmpty().Max();
        return last > DateTime.Now.AddHours(-24) ? last : (DateTime?)null;
    });

    [GeneratedRegex(@"^oem\d+\.inf$", RegexOptions.IgnoreCase)]
    private static partial Regex Added();
}
