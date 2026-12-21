using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Moteurs de sécurité prêts à l'emploi sous Linux, avec leurs zones autorisées.</summary>
public static class LinuxSafety
{
    internal const string AdminData = "/var/lib/axolot";

    private static readonly SimulationSwitch Switch = new(LinuxPulse.UserData);

    internal static bool Simulation => Switch.On;

    public static CarePlatform Platform { get; } = new(Switch, CreateUserEngine, PreviewAdmin, OpenAdminJournal,
        LinuxElevatedClient.ExecuteAsync, LinuxElevatedClient.UndoAsync, LinuxElevatedClient.PurgeAsync, LinuxRules.All, LinuxRules.Scan, Autostart.Current.Read, Autostart.Toggle);

    private static SafetyEngine CreateUserEngine()
    {
        LinuxPulse.UseSqlite();
        return new(LinuxPulse.UserData, [new UnixQuarantine<LinuxFile>(LinuxRules.Zones, Path.Combine(LinuxPulse.UserData, "quarantine")), new AutostartHandler(Autostart.Current)])
        {
            Simulated = () => Simulation,
        };
    }

    private static IActionHandler[] AdminHandlers() => [new LinuxToolHandler(AdminData), new LinuxUpgradeHandler(AdminData), new LinuxSelfUpdateHandler(AdminData, LinuxSelfUpdate.Version)];

    private static Plan PreviewAdmin(IEnumerable<ActionRequest> requests) => SafetyEngine.Preview(AdminHandlers().ToDictionary(h => h.Kind), requests);

    /// <summary>Actions admin. Liste fermée, à n'utiliser que dans le processus élevé. /var/lib n'est modifiable que par root : personne n'a pu y préparer ce dossier.</summary>
    internal static SafetyEngine CreateAdminEngine()
    {
        LinuxPulse.UseSqlite();
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        Directory.CreateDirectory(AdminData, owner | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        // Verrou illisible pour les autres comptes : en le tenant, ils bloqueraient toute action.
        new FileStream(Path.Combine(AdminData, "engine.lock"), new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.Write, Share = FileShare.ReadWrite, UnixCreateMode = owner }).Dispose();
        return new(AdminData, AdminHandlers());
    }

    private static Journal? OpenAdminJournal()
    {
        LinuxPulse.UseSqlite();
        var path = Path.Combine(AdminData, "journal.db");
        return File.Exists(path) ? new Journal(path, readOnly: true) : null;
    }
}
