using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using AxoLot.Core;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

public enum RepairTool { RestorePoint, WindowsImage, SystemFiles, DiskScan, DiskFix, Winsock, TcpIp, ExportDrivers }

/// <summary>
/// Lance un outil de Microsoft d'une liste fermée. Cible : nom de l'outil, suivi du lecteur pour un disque.
/// Le rapport complet est écrit à côté du journal et tient lieu de preuve.
/// </summary>
internal sealed class ToolHandler(string data) : IActionHandler
{
    private const string Done = "AxoLot : terminé", Failure = "AxoLot : erreur";
    private const long DriverSpace = 10L * 1024 * 1024 * 1024;

    public ActionKind Kind => ActionKind.RunTool;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        switch (Parse(request.Target).Tool)
        {
            case RepairTool.TcpIp when FixedAddresses() is { Length: > 0 } names:
                throw new SafetyException($"Adresse IP fixe ou carte virtuelle : {string.Join(", ", names)}. Cette configuration serait perdue, l'outil n'est donc pas lancé.");
            case RepairTool.ExportDrivers when new DriveInfo(data[..1]).AvailableFreeSpace < DriverSpace:
                throw new SafetyException("Il faut au moins 10 Go libres pour copier les pilotes.");
        }
        return new("", 0);
    }

    public string Prepare(string id, ActionRequest request)
    {
        Directory.CreateDirectory(Path.Combine(data, "reports"));
        return Report(id);
    }

    public void Execute(JournalEntry entry)
    {
        var (tool, drive) = Parse(entry.Request.Target);
        using var report = new StreamWriter(entry.Backup!, append: false, Encoding.UTF8) { AutoFlush = true };
        report.WriteLine($"{entry.Request.Description}, {DateTime.Now:g}");
        string? error;
        try { error = Run(tool, drive, entry.Id, report); }
        catch (SafetyException e) { error = e.Message; }
        report.WriteLine();
        if (error is not null) report.WriteLine(error);
        report.WriteLine(error is null ? Done : Failure);
        if (error is not null) throw new SafetyException(error);
    }

    public void Undo(JournalEntry entry) => throw new SafetyException("Cet outil ne s'annule pas.");

    public void Purge(JournalEntry entry) => throw new SafetyException("Rien à purger.");

    /// <summary>Sans dernière ligne « terminé », l'outil a signalé une erreur ou a été coupé : son effet exact est inconnu.</summary>
    public ActualState Inspect(JournalEntry entry)
    {
        var path = Report(entry.Id);
        if (!File.Exists(path)) return ActualState.Before;
        return File.ReadLines(path).LastOrDefault() switch
        {
            Done => ActualState.After,
            // Ces deux outils ne changent rien à Windows : un échec laisse le PC comme avant.
            Failure when Parse(entry.Request.Target).Tool is RepairTool.RestorePoint or RepairTool.ExportDrivers => ActualState.Before,
            _ => ActualState.Unknown,
        };
    }

    private string Report(string id) => Path.Combine(data, "reports", id + ".txt");

    internal static (RepairTool Tool, string Drive) Parse(string target)
    {
        var parts = target.Split(' ');
        if (!Enum.TryParse<RepairTool>(parts[0], out var tool) || tool.ToString() != parts[0]) throw new SafetyException("Outil non autorisé.");
        var needsDrive = tool is RepairTool.DiskScan or RepairTool.DiskFix;
        if (parts.Length != (needsDrive ? 2 : 1)) throw new SafetyException("Outil non autorisé.");
        if (!needsDrive) return (tool, "");
        if (parts[1] is not [>= 'A' and <= 'Z', ':']) throw new SafetyException("Lecteur invalide.");
        var drive = new DriveInfo(parts[1]);
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.DriveFormat != "NTFS") throw new SafetyException("Cet outil ne traite que les disques internes au format NTFS.");
        return (tool, parts[1]);
    }

    /// <returns>null si l'outil s'est terminé sans erreur.</returns>
    private string? Run(RepairTool tool, string drive, string id, TextWriter report)
    {
        switch (tool)
        {
            case RepairTool.WindowsImage:
                return Launch(report, "Dism.exe", "/Online", "/Cleanup-Image", "/RestoreHealth") switch
                {
                    0 => null,
                    3010 => Say(report, "Un redémarrage est nécessaire pour terminer."),
                    var code => $"DISM a signalé l'erreur 0x{code:X8}. Le rapport donne le détail.",
                };
            case RepairTool.SystemFiles:
                // Les codes de sortie de SFC ne sont pas documentés : son message, dans le rapport, fait foi.
                return Launch(report, "sfc.exe", "/scannow") is var sfc and not 0
                    ? $"SFC n'a pas tout vérifié ou réparé (code {sfc}). Lis le rapport, puis relance-le après « Image de Windows »." : null;
            case RepairTool.DiskScan:
                return Launch(report, "chkdsk.exe", drive, "/scan") switch
                {
                    0 or 1 => null,
                    2 => Say(report, "Aucune erreur. Un simple entretien est possible."),
                    var code => $"CHKDSK a trouvé des erreurs sur {drive} ou n'a pas pu le vérifier (code {code}). « Réparer au redémarrage » peut les corriger.",
                };
            case RepairTool.DiskFix:
                return ScheduleDisk(drive) switch
                {
                    0 => Say(report, $"{drive} a été vérifié et réparé."),
                    1 => Say(report, $"{drive} sera vérifié au prochain démarrage. Pour y renoncer avant : chkntfs /x {drive}"),
                    var code => $"Windows n'a pas programmé la vérification (code {code}).",
                };
            case RepairTool.Winsock:
                var winsock = Launch(report, "netsh.exe", "winsock", "reset");
                var dns = Launch(report, "ipconfig.exe", "/flushdns");
                return winsock + dns == 0 ? Say(report, "Redémarre le PC pour terminer.") : "Une partie de la réinitialisation a échoué. Le rapport donne le détail.";
            case RepairTool.TcpIp:
                return Launch(report, "netsh.exe", "int", "ip", "reset") == 0
                    ? Say(report, "Redémarre le PC pour terminer.")
                    : "Réinitialisation faite, sauf des réglages que Windows a refusé de toucher : le rapport les montre. Redémarre le PC, puis vérifie ta connexion.";
            case RepairTool.ExportDrivers:
                var folder = Path.Combine(data, "drivers", id);
                Directory.CreateDirectory(folder);
                if (Launch(report, "pnputil.exe", "/export-driver", "*", folder) is var export and not 0) return $"La copie des pilotes a échoué (code {export}).";
                return Say(report, $"Copie dans {folder}\nPour la réinstaller, en administrateur : pnputil /add-driver \"{folder}\\*.inf\" /subdirs /install");
            case RepairTool.RestorePoint: return RestorePoint(report);
            default: throw new SafetyException("Outil non autorisé.");
        }
    }

    private static string? Say(TextWriter report, string text)
    {
        report.WriteLine(text);
        return null;
    }

    private static int Launch(TextWriter report, string tool, params string[] arguments)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // Relevé sur Windows 10 et 11 : SFC écrit en UTF-16, PnPUtil en ANSI, CHKDSK aussi mais seulement sous Windows 11, les autres en OEM ou en UTF-8.
        var culture = CultureInfo.CurrentCulture.TextInfo;
        var fallback = Encoding.GetEncoding(tool == "pnputil.exe" || (tool == "chkdsk.exe" && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) ? culture.ANSICodePage : culture.OEMCodePage);
        var encoding = tool == "sfc.exe" ? Encoding.Unicode : Encoding.Latin1; // Latin1 garde chaque octet, décodé ensuite
        report.WriteLine();
        report.WriteLine($"> {tool} {string.Join(' ', arguments)}");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments)
        {
            CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = encoding, RedirectStandardInput = true, WorkingDirectory = Environment.SystemDirectory,
        };
        using var process = Process.Start(start)!;
        process.StandardInput.Close(); // aucune question ne reste sans réponse
        foreach (var line in Condense(Lines(process.StandardOutput))) report.WriteLine(tool == "sfc.exe" ? line : Decode(line, fallback));
        process.WaitForExit();
        return process.ExitCode;
    }

    private static IEnumerable<string> Lines(TextReader reader)
    {
        while (reader.ReadLine() is { } line) yield return line;
    }

    /// <summary>Retire les lignes vides et, d'une progression qui répète la même phrase, ne garde que la dernière.</summary>
    internal static IEnumerable<string> Condense(IEnumerable<string> lines)
    {
        string? last = null;
        foreach (var line in lines.Select(l => l.Trim('\0').TrimEnd(' ')).Where(l => l.Trim().Length > 0))
        {
            if (last is not null && !(last.Contains('%') && Shape(last) == Shape(line))) yield return last;
            last = line;
        }
        if (last is not null) yield return last;
    }

    internal static string Decode(string line, Encoding fallback)
    {
        var bytes = Encoding.Latin1.GetBytes(line);
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (DecoderFallbackException) { return fallback.GetString(bytes); }
    }

    private static string Shape(string line) => line.Contains('%') ? string.Concat(line.Where(char.IsLetter)) : line;

    /// <summary>Le disque système ne peut pas être réparé pendant qu'il sert : Windows le fait au démarrage suivant.</summary>
    private static uint ScheduleDisk(string drive)
    {
        using var volumes = new ManagementObjectSearcher($"SELECT * FROM Win32_Volume WHERE DriveLetter = '{drive}'");
        using var volume = volumes.Get().Cast<ManagementObject>().SingleOrDefault() ?? throw new SafetyException("Lecteur introuvable.");
        return Manage(() => (uint)volume.InvokeMethod("Chkdsk", [true, true, false, false, false, true]));
    }

    private static string? RestorePoint(TextWriter report)
    {
        using var restore = new ManagementClass(@"root\default:SystemRestore");
        uint Last() => restore.GetInstances().Cast<ManagementBaseObject>().Select(p => (uint)p["SequenceNumber"]).DefaultIfEmpty().Max();
        var before = Manage(Last);
        var code = Manage(() =>
        {
            try { return Convert.ToUInt32(restore.InvokeMethod("CreateRestorePoint", ["AxoLot", 12u, 100u]), CultureInfo.InvariantCulture); }
            catch (COMException e) when ((uint)e.HResult == 0x80070422) { return 1058u; } // même refus, sous une autre forme
        });
        if (code == 1058) return "La protection du système est désactivée sur ce PC : aucun point de restauration n'a été créé.";
        if (code != 0) return $"Windows n'a pas créé de point de restauration (code {code}).";
        // Windows ne liste le nouveau point qu'après quelques secondes.
        for (var i = 0; i < 20 && Manage(Last) <= before; i++) Thread.Sleep(1000);
        return Manage(Last) > before
            ? Say(report, "Point de restauration créé.")
            : "Windows n'a pas créé de nouveau point : il en garde déjà un de moins de 24 heures.";
    }

    /// <summary>Cartes dont les réglages seraient effacés. Les adresses fixes des machines virtuelles comptent aussi.</summary>
    private static string[] FixedAddresses() => [.. NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && n.OperationalStatus == OperationalStatus.Up
            && n.Supports(NetworkInterfaceComponent.IPv4) && !n.GetIPProperties().GetIPv4Properties().IsDhcpEnabled)
        .Select(n => n.Name)];

    internal static T Manage<T>(Func<T> action)
    {
        try { return action(); }
        catch (ManagementException e) { throw new SafetyException($"Windows a refusé la demande : {e.Message.Trim()}"); }
        catch (COMException e) { throw new SafetyException($"Windows a refusé la demande (0x{e.HResult:X8}). {e.Message}".Trim()); }
    }
}

/// <summary>Met de côté le cache de Windows Update, que Windows recrée. Le dossier d'origine sert de sauvegarde.</summary>
internal sealed class UpdateCacheHandler : IActionHandler
{
    private static readonly string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SoftwareDistribution");

    public const string Target = "Windows Update";

    public ActionKind Kind => ActionKind.ResetUpdateCache;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        if (request.Target != Target) throw new SafetyException("Cible non autorisée.");
        var folder = new DirectoryInfo(Cache);
        if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new SafetyException("Le cache de Windows Update est introuvable.");
        return new(Cache, CleaningScanner.Files(Cache).Sum(f => f.Size));
    }

    public string Prepare(string id, ActionRequest request) => Backup(id);

    public void Execute(JournalEntry entry) => WithoutServices(() => Move(Cache, Backup(entry.Id)));

    public void Undo(JournalEntry entry) => WithoutServices(() =>
    {
        if (!Directory.Exists(Backup(entry.Id))) throw new SafetyException("La purge a commencé : l'ancien cache n'est plus complet.");
        var replaced = Backup(entry.Id) + "-remplace";
        if (Directory.Exists(Cache)) Move(Cache, replaced);
        try { Move(Backup(entry.Id), Cache); }
        catch when (Directory.Exists(replaced) && !Directory.Exists(Cache)) { Move(replaced, Cache); throw; }
        Delete(replaced); // recréé par Windows depuis : il n'a rien que l'original ne puisse retrouver
    });

    /// <summary>Renommé d'abord : un cache à moitié effacé ne peut plus être remis en place, mais la purge peut reprendre.</summary>
    public void Purge(JournalEntry entry)
    {
        if (Directory.Exists(Backup(entry.Id))) Directory.Move(Backup(entry.Id), Purging(entry.Id));
        Delete(Purging(entry.Id));
    }

    public ActualState Inspect(JournalEntry entry) => Directory.Exists(Backup(entry.Id)) || Directory.Exists(Purging(entry.Id)) ? ActualState.After
        : Directory.Exists(Cache) ? ActualState.Before : ActualState.Unknown;

    private static string Backup(string id) => $"{Cache}.axolot-{id}";

    private static string Purging(string id) => Backup(id) + "-purge";

    private static void Delete(string folder)
    {
        if (!Directory.Exists(folder)) return;
        // Une partie de ces fichiers appartient à Windows : un administrateur ne peut les effacer qu'avec ces droits.
        using var rights = new TemporaryPrivileges("SeBackupPrivilege", "SeRestorePrivilege");
        foreach (var file in CleaningScanner.Files(folder)) File.SetAttributes(file.Path, FileAttributes.Normal);
        Directory.Delete(folder, recursive: true); // ne suit pas les jonctions
    }

    private static void Move(string from, string to)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Move(from, to); return; }
            catch (IOException) when (attempt < 15) { Thread.Sleep(1000); } // un service qui s'arrête garde ses fichiers un instant
        }
    }

    /// <summary>Arrête les services qui utilisent le cache, puis relance ceux qui tournaient, même après un échec.</summary>
    private static void WithoutServices(Action action)
    {
        var stopped = new List<ManagementObject>();
        try
        {
            foreach (var name in new[] { "wuauserv", "bits", "UsoSvc", "DoSvc" })
            {
                var service = new ManagementObject($"Win32_Service.Name='{name}'");
                if ((string)ToolHandler.Manage(() => service["State"]) == "Stopped") { service.Dispose(); continue; }
                stopped.Add(service);
                ToolHandler.Manage(() => service.InvokeMethod("StopService", null));
                for (var i = 0; i < 60 && State(service) != "Stopped"; i++) Thread.Sleep(500);
            }
            action();
        }
        finally
        {
            foreach (var service in stopped)
            {
                try { ToolHandler.Manage(() => service.InvokeMethod("StartService", null)); }
                catch (SafetyException) { } // à démarrage manuel : Windows les relance au besoin
                service.Dispose();
            }
        }
    }

    private static string State(ManagementObject service)
    {
        ToolHandler.Manage(() => { service.Get(); return 0; });
        return (string)service["State"];
    }
}

/// <summary>Active des droits que le compte administrateur possède déjà, puis les coupe.</summary>
internal sealed class TemporaryPrivileges : IDisposable
{
    private readonly SafeAccessTokenHandle _token;
    private readonly string[] _names;

    public TemporaryPrivileges(params string[] names)
    {
        const uint adjustAndQuery = 0x28;
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, adjustAndQuery, out _token)) throw new Win32Exception();
        _names = names;
        Set(true);
    }

    public void Dispose()
    {
        Set(false);
        _token.Dispose();
    }

    private void Set(bool enabled)
    {
        foreach (var name in _names)
        {
            var state = new State { Count = 1, Attributes = enabled ? 2u : 0 };
            // Un droit absent n'est pas une erreur ici : l'effacement échouera de lui-même, avec son propre message.
            if (LookupPrivilegeValueW(null, name, out state.Luid)) AdjustTokenPrivileges(_token, false, ref state, 0, 0, 0);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct State
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [DllImport("advapi32", SetLastError = true)]
    private static extern bool OpenProcessToken(nint process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupPrivilegeValueW(string? system, string name, out long luid);

    [DllImport("advapi32", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, bool disableAll, ref State state, uint size, nint previous, nint returned);
}
