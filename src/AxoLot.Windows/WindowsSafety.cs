using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using AxoLot.Core;
using SQLitePCL;

namespace AxoLot.Windows;

/// <summary>Moteurs de sécurité prêts à l'emploi, avec leurs zones autorisées.</summary>
public static class WindowsSafety
{
    public static string UserData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxoLot");

    public static string AdminData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AxoLot");

    /// <summary>SQLite fourni et mis à jour par Windows : aucune bibliothèque native à embarquer.</summary>
    public static void UseWindowsSqlite() => raw.SetProvider(new SQLite3Provider_winsqlite3());

    private static readonly SimulationSwitch Switch = new(UserData);

    public static bool Simulation { get => Switch.On; set => Switch.On = value; }

    /// <summary>Pour les écrans de maintenance communs à Windows et Linux.</summary>
    public static CarePlatform Platform { get; } = new(Switch, () => CreateUserEngine(), PreviewAdmin, OpenAdminJournal,
        ElevatedClient.ExecuteAsync, ElevatedClient.UndoAsync, ElevatedClient.PurgeAsync, CleaningRules.All, CleaningRules.Scan, StartupPrograms.Read, StartupPrograms.Toggle,
        new(RecycleBin.Read, RecycleBin.Target, RecycleBin.Source), PersonalFiles.Read,
        // Page « Stockage » des Paramètres : https://learn.microsoft.com/windows/apps/develop/launch/launch-settings
        new(() => Directory.Exists(DiskUsage.OldWindows), cancel => DiskUsage.Measure(DiskUsage.OldWindows, cancel: cancel).Root.Size, () => Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true })?.Dispose()), DiskUsage.Reveal, ElevatedClient.ReadSpaceAsync);

    /// <summary>Actions sans droits admin, dans le profil de l'utilisateur.</summary>
    /// <param name="leftovers">Dossiers d'un programme désinstallé, choisis un par un par l'utilisateur.</param>
    public static SafetyEngine CreateUserEngine(params string[] leftovers)
    {
        UseWindowsSqlite();
        return new(UserData,
        [
            new QuarantineHandler([.. CleaningRules.Zones, .. leftovers.Where(Leftovers.IsAllowed)], Path.Combine(UserData, "quarantine")),
            new QuarantineHandler(Duplicates.Zones, Path.Combine(UserData, "quarantine"), kind: ActionKind.QuarantineDuplicate),
            new QuarantineHandler([.. CustomFolders.Read().Select(f => f.Path), .. Duplicates.Zones], Path.Combine(UserData, "quarantine"), kind: ActionKind.QuarantineChosen),
            new FolderQuarantineHandler(CleaningRules.Folders, Path.Combine(UserData, "quarantine")),
            ShortcutHandler(Shortcuts.UserZones, UserData),
            new EmptyFolderHandler(Duplicates.Zones),
            new StoreAppHandler(),
            new RegistryHandler([.. RegistryHandler.StartupKeys("HKCU"), .. PrivacySetting.Targets("HKCU")]) { Also = t => ContextMenus.IsTarget(t, "HKCU") },
            new PackageHandler(),
            new UpgradeHandler(),
            new UninstallHandler(),
            new ScanScheduleHandler(),
            new RegistryEntryHandler(admin: false),
            new ShredHandler(),
            new RecycleBinHandler(),
            new SelfUpdateHandler(UserData, SelfUpdate.Version),
            new PowerHandler(),
        ]) { Simulated = () => Simulation };
    }

    /// <summary>Aperçu, sans droits, d'actions qui seront contrôlées à nouveau puis exécutées par le processus élevé.</summary>
    /// <remarks>Les raccourcis sont contrôlés avec la quarantaine du compte : sans droits, celle des administrateurs ne peut pas être ouverte, et ne doit surtout pas être créée.</remarks>
    public static Plan PreviewAdmin(IEnumerable<ActionRequest> requests) =>
        SafetyEngine.Preview(AdminHandlers().Append(ShortcutHandler(Shortcuts.AdminZones, UserData)).ToDictionary(h => h.Kind), requests);

    private static IActionHandler[] AdminHandlers() =>
    [
        new RegistryHandler([.. RegistryHandler.StartupKeys("HKLM"), .. PrivacySetting.Targets("HKLM")]) { Also = t => ContextMenus.IsTarget(t, "HKLM") },
        new ServiceHandler(),
        new ToolHandler(AdminData),
        new UpdateCacheHandler(),
        new TaskHandler(),
        new DriverHandler(AdminData),
        new WindowsUpgradeHandler(AdminData),
        new RegistryEntryHandler(admin: true),
        new PowerHandler(admin: true),
    ];

    /// <summary>Actions admin. Liste fermée, à n'utiliser que dans le processus élevé.</summary>
    internal static SafetyEngine CreateAdminEngine() => CreateAdminEngine(() =>
    [
        new QuarantineHandler(
            [WindowsSpace.Temp],
            Path.Combine(AdminData, "quarantine")),
        ShortcutHandler(Shortcuts.AdminZones, AdminData),
        .. AdminHandlers(),
    ]);

    /// <summary>Processus élevé d'AxoPulse : le freinage en arrière-plan, et aucune des actions d'AxoCare.</summary>
    internal static SafetyEngine CreatePowerEngine() => CreateAdminEngine(PowerHandlers);

    internal static IActionHandler[] PowerHandlers() => [new PowerHandler(admin: true)];

    private static SafetyEngine CreateAdminEngine(Func<IActionHandler[]> handlers)
    {
        UseWindowsSqlite();
        SecureAdminData(AdminData);
        LockAdminFile(Path.Combine(AdminData, "engine.lock"));
        // DISM et d'autres outils lancent des fichiers depuis TEMP : pas depuis celui de l'utilisateur, modifiable par ses programmes.
        var temp = Path.Combine(AdminData, "temp");
        Directory.CreateDirectory(temp);
        Environment.SetEnvironmentVariable("TEMP", temp);
        Environment.SetEnvironmentVariable("TMP", temp);
        return new(AdminData, handlers());
    }

    internal static QuarantineHandler ShortcutHandler(string[] zones, string data) => new(zones, Path.Combine(data, "quarantine"), kind: ActionKind.QuarantineShortcut)
    {
        Refuse = path => Shortcuts.Missing(path) is null ? Messages.ShortcutUsed : null,
    };

    /// <summary>Journal admin en lecture seule, ou null s'il n'existe pas encore.</summary>
    public static Journal? OpenAdminJournal()
    {
        UseWindowsSqlite();
        var path = Path.Combine(AdminData, "journal.db");
        return File.Exists(path) ? new Journal(path, readOnly: true) : null;
    }

    /// <summary>Verrou illisible pour les autres comptes : en le tenant ouvert, ils bloqueraient toute action.</summary>
    private static void LockAdminFile(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            security.AddAccessRule(new(new SecurityIdentifier(sid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        try { using (File.Open(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite)) { } }
        catch (IOException) { throw new SafetyException(Messages.Busy); } // une action lancée avant la fermeture de la fenêtre tourne encore
        new FileInfo(path).SetAccessControl(security);
    }

    /// <summary>
    /// Réserve l'écriture aux administrateurs. Un dossier préparé d'avance par un autre compte est refusé :
    /// il permettrait de remplacer une sauvegarde puis de la faire restaurer dans Windows.
    /// </summary>
    internal static void SecureAdminData(string path)
    {
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

        var security = new DirectorySecurity();
        security.SetOwner(admins);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new(admins, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new(system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new(users, FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));

        var directory = new DirectoryInfo(path);
        if (!directory.Exists) directory.Create(security); // sans effet si un autre programme le crée au même instant
        directory.Refresh();

        var actual = directory.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        var owner = actual.GetOwner(typeof(SecurityIdentifier));
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint) || (!admins.Equals(owner) && !system.Equals(owner))
            || !actual.AreAccessRulesProtected)
            throw new SafetyException(string.Format(Messages.FolderNotOurs, path));
    }
}
