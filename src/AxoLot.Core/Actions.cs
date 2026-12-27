namespace AxoLot.Core;

public enum ActionKind
{
    QuarantineFile, SetRegistryValue, SetServiceStartMode, InstallPackage,
    UpgradePackage, UninstallProgram, RunTool, ResetUpdateCache, SetTaskEnabled, SetScanSchedule,
    /// <summary>Copie en trop d'un fichier personnel. Argument : la copie gardée, comparée octet par octet au moment de l'action.</summary>
    QuarantineDuplicate,
    /// <summary>Pilote proposé par Windows Update. Argument : matériel visé.</summary>
    UpdateDriver,
    /// <summary>Programme lancé à l'ouverture de session. Cible : sous Linux, sa copie dans le dossier de l'utilisateur ; sous macOS, son fichier launchd. Argument : « on » ou « off ».</summary>
    SetAutostart,
    /// <summary>Entrée du registre dont le fichier a disparu. Cible : la clé, ou « clé|valeur ».</summary>
    RemoveRegistryEntry,
    /// <summary>Fichier choisi par l'utilisateur, écrasé puis supprimé. Sans retour possible.</summary>
    ShredFile,
    /// <summary>Fichier ou contenu de dossier choisi par l'utilisateur, mis en quarantaine.</summary>
    QuarantineChosen,
    /// <summary>Branche de dossiers sans aucun fichier.</summary>
    RemoveEmptyFolder,
    /// <summary>Application livrée avec Windows. Cible : nom de famille du paquet, dans une liste fermée.</summary>
    RemoveStoreApp,
    /// <summary>Version de Windows proposée par Windows Update. Argument : la version, comme « 26H2 ».</summary>
    UpgradeWindows,
    /// <summary>Corbeille de l'utilisateur, tous disques réunis. Sans retour possible.</summary>
    EmptyRecycleBin,
    /// <summary>Raccourci dont la cible a disparu, mis en quarantaine.</summary>
    QuarantineShortcut,
    /// <summary>AxoLot lui-même, par son installateur publié sur GitHub. Cible : la version. Sans retour depuis AxoLot.</summary>
    UpdateAxoLot,
    /// <summary>Dossier entier d'un outil de développement, mis en quarantaine en un seul morceau.</summary>
    QuarantineFolder,
    /// <summary>Réglage d'alimentation, dans une liste fermée. Cible : <see cref="PowerTarget"/>. Argument : la valeur, dans ses bornes.</summary>
    SetPowerSetting,
}

public enum ActionPhase { Preparing, Downloading, Installing }

/// <param name="Percent">Donné par l'outil qui travaille, ou null s'il n'en donne pas : jamais estimé.</param>
public sealed record ActionProgress(int Index, int Total, string Description, ActionPhase Phase, int? Percent);

public enum Risk { Low, Medium, High }

public enum Reversibility { Full, Partial, None }

public enum ActionState
{
    /// <summary>Intention et sauvegarde écrites, résultat encore inconnu.</summary>
    Prepared,
    Verified,
    /// <summary>L'exécution a échoué et l'état d'origine est en place.</summary>
    Failed,
    /// <summary>Refusée ou interrompue avant toute modification.</summary>
    Abandoned,
    Undoing,
    Undone,
    Purging,
    Purged,
    /// <summary>L'état réel ne correspond ni à l'avant ni à l'après.</summary>
    Conflict,
}

/// <summary>État réel du système comparé à une action du journal.</summary>
public enum ActualState { Before, After, Unknown }

/// <param name="Target">Chemin, valeur du registre ou nom de service.</param>
/// <param name="Argument">Nouvelle valeur, selon le type d'action.</param>
/// <param name="Source">Règle et référence justifiant l'action.</param>
public sealed record ActionRequest(
    ActionKind Kind, string Target, string? Argument, string Description, Risk Risk, string Source);

/// <param name="Before">État complet avant modification, sous une forme comparable.</param>
public sealed record Snapshot(string Before, long Size);

/// <summary>Refus ou échec prévu, avec un message destiné à l'utilisateur.</summary>
public sealed class SafetyException(string message) : Exception(message);

public sealed record JournalEntry(
    string Id, string SessionId, DateTimeOffset CreatedAt, ActionRequest Request, Reversibility Reversibility,
    string Before, string? Backup, long Size, ActionState State, string? Error)
{
    public bool CanUndo => State == ActionState.Verified && Reversibility != Reversibility.None;
    public bool CanPurge => State == ActionState.Verified && Request.Kind is (ActionKind.QuarantineFile or ActionKind.QuarantineDuplicate or ActionKind.QuarantineChosen or ActionKind.QuarantineShortcut or ActionKind.QuarantineFolder or ActionKind.ResetUpdateCache);
}

public interface IActionHandler
{
    ActionKind Kind { get; }
    Reversibility Reversibility { get; }

    /// <summary>Valide la cible et lit son état, sans rien modifier.</summary>
    Snapshot Capture(ActionRequest request);

    /// <summary>Prépare la sauvegarde et renvoie son emplacement, ou null si le journal suffit.</summary>
    string? Prepare(string id, ActionRequest request);

    void Execute(JournalEntry entry);

    /// <summary>Pour les actions longues qui savent dire où elles en sont.</summary>
    void Execute(JournalEntry entry, Action<ActionPhase, int?> report) => Execute(entry);

    void Undo(JournalEntry entry);

    /// <summary>Détruit définitivement la sauvegarde.</summary>
    void Purge(JournalEntry entry);

    ActualState Inspect(JournalEntry entry);
}

public sealed record PlannedAction(ActionRequest Request, Reversibility Reversibility, Snapshot? Snapshot, string? Refusal);

/// <summary>Aperçu à montrer à l'utilisateur. Seul un plan confirmé peut être exécuté.</summary>
public sealed class Plan
{
    internal Plan(IReadOnlyList<PlannedAction> items) => Items = items;

    public IReadOnlyList<PlannedAction> Items { get; }

    /// <summary>Refuse les cibles dont l'état diffère de celui montré à l'utilisateur dans un aperçu antérieur.</summary>
    public Plan Expecting(IReadOnlyList<string> before) => new([.. Items.Zip(before, (item, expected) =>
        item.Snapshot is null || item.Snapshot.Before == expected
            ? item
            : item with { Snapshot = null, Refusal = Messages.TargetChanged })]);

    /// <summary>À appeler uniquement après l'accord explicite de l'utilisateur.</summary>
    public ConfirmedPlan Confirm() => new(Items);
}

public sealed class ConfirmedPlan
{
    internal ConfirmedPlan(IReadOnlyList<PlannedAction> items) => Items = items;

    internal IReadOnlyList<PlannedAction> Items { get; }
}
