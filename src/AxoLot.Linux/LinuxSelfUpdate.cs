using System.Runtime.InteropServices;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>AxoLot installé par son paquet deb ou rpm.</summary>
public static class LinuxSelfUpdate
{
    private const string Place = "/usr/lib/axolot";

    /// <summary>Lu par le prerm du deb et le %pre du rpm : seuls ces processus peuvent rester ouverts pendant que leur paquet est remplacé. /run n'est modifiable que par root.</summary>
    internal const string Allowed = "/run/axolot-update";

    /// <summary>Faux pour l'archive portable : elle se remplace à la main.</summary>
    public static bool IsInstalled => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory) == Place && Version() is not null;

    private static string Id => PackageManager.Current == "dnf" ? "axolot.x86_64" : "axolot";

    /// <returns>Version du paquet installé, écrite comme sur GitHub, ou null.</returns>
    internal static string? Version() => PackageManager.Current is { } tool && PackageManager.Installed([Id]).GetValueOrDefault(Id) is [.., var version]
        ? FromPackage(version, tool == "dnf") : null;

    /// <summary>« 2.0.0~beta.7 » (deb) ou « 2.0.0~beta.7-1 » (rpm, avec son numéro de publication) donnent « 2.0.0-beta.7 ».</summary>
    internal static string FromPackage(string version, bool rpm) => (rpm && version.LastIndexOf('-') is > 0 and var dash ? version[..dash] : version).Replace('~', '-');

    /// <summary>Noms des fichiers publiés, fixés par installer/linux/package.sh.</summary>
    internal static string FileOf(string version) => PackageManager.Current == "dnf" ? $"axolot-{version}-1.x86_64.rpm" : $"axolot_{version}_amd64.deb";
}

/// <summary>
/// Met AxoLot à jour avec son paquet publié sur GitHub, dans le processus admin. Cible : la version.
/// Le paquet est téléchargé dans un dossier de root, contrôlé, puis installé par apt ou dnf comme les autres mises à jour.
/// </summary>
/// <param name="installed">Version installée, ou null.</param>
internal sealed class LinuxSelfUpdateHandler(string data, Func<string?> installed) : IActionHandler
{
    private readonly string _folder = Path.Combine(data, "update");

    public ActionKind Kind => ActionKind.UpdateAxoLot;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        if (!Releases.IsVersion(request.Target) || request.Argument is not null) throw new SafetyException(Messages.TargetForbidden);
        var current = installed() ?? throw new SafetyException(Messages.UpdatePortable);
        return Releases.Compare(request.Target, current) > 0 ? new(current, 0) : throw new SafetyException(Messages.AlreadyDone);
    }

    public string Prepare(string id, ActionRequest request) => LinuxToolHandler.Report(data, id);

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> report)
    {
        report(ActionPhase.Downloading, null);
        var file = LinuxSelfUpdate.FileOf(entry.Request.Target);
        var package = Releases.InstallerAsync(entry.Request.Target, file).GetAwaiter().GetResult();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        Directory.CreateDirectory(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var path = Path.Combine(_folder, file);
        try
        {
            using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                Releases.DownloadAsync(package, target, p => report(ActionPhase.Downloading, p)).GetAwaiter().GetResult();
            using (var check = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) Releases.Check(package, check);

            // La fenêtre et ce processus restent ouverts : ce processus ne fait rien d'autre, et la fenêtre se relance ensuite.
            File.WriteAllText(LinuxSelfUpdate.Allowed, $"{Environment.ProcessId} {getppid()}");
            report(ActionPhase.Installing, null);
            var progress = new PackageProgress(report);
            var (code, _, errors) = PackageManager.Current == "dnf"
                ? LinuxTool.Run("/usr/bin/dnf5", ["-y", "upgrade", path], entry.Backup, progress.Add)
                : LinuxTool.Run("/usr/bin/apt-get", ["install", "-y", "-q", "--no-remove", "-o", "Dpkg::Options::=--force-confdef", "-o", "Dpkg::Options::=--force-confold",
                    "-o", "APT::Status-Fd=1", "-o", "DPkg::Lock::Timeout=60", path], entry.Backup, progress.Add);
            if (code != 0) throw LinuxTool.Failed(PackageManager.Current ?? "", code, errors);
        }
        finally
        {
            File.Delete(LinuxSelfUpdate.Allowed);
            Directory.Delete(_folder, true);
        }
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.UpdateNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) => installed() is not { } version ? ActualState.Unknown
        : Releases.Compare(version, entry.Request.Target) >= 0 ? ActualState.After : version == entry.Before ? ActualState.Before : ActualState.Unknown;

    [DllImport("libc")]
    private static extern int getppid();
}
