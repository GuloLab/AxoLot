namespace AxoLot.Core;

/// <summary><c>NotApplicable</c> : Linux contrôle la signature du paquet à son installation, pas celle de chaque programme.</summary>
public enum SignatureState { Unknown, Valid, Missing, Invalid, NotApplicable }

/// <param name="Admin">Concerne tous les comptes : la changer demande une autorisation.</param>
/// <param name="File">Programme lancé, ou null s'il n'a pas pu être identifié.</param>
/// <param name="Publisher">Éditeur certifié si la signature est valide, sinon celui que le fichier déclare. Sous Linux, la description du programme ; sous macOS, l'application qui le contient.</param>
/// <param name="Title">Nom lisible lu dans le fichier, s'il diffère du nom technique.</param>
public sealed record StartupProgram(string Name, string Command, string? File, bool FileExists, string? Publisher,
    SignatureState Signature, bool Enabled, bool Admin, string StateTarget, string? Title = null)
{
    public string Label => Title ?? Name;
}

/// <summary>Réglage commun à toutes les fenêtres, relu à chaque action : un fichier vide, présent quand la simulation est active.</summary>
public sealed class SimulationSwitch(string folder)
{
    private readonly string _file = Path.Combine(folder, "simulation");

    public bool On
    {
        get => File.Exists(_file);
        set
        {
            Directory.CreateDirectory(folder);
            if (value) File.WriteAllBytes(_file, []);
            else File.Delete(_file);
        }
    }
}

/// <summary>Ce que les écrans communs de maintenance demandent au système. Chaque système a le sien, choisi par le programme.</summary>
/// <param name="PreviewAdmin">Aperçu, sans droits, d'actions que le processus élevé contrôlera à nouveau.</param>
/// <param name="AdminJournal">Journal admin en lecture seule, ou null s'il n'existe pas encore.</param>
public sealed record CarePlatform(SimulationSwitch Simulation, Func<SafetyEngine> CreateUserEngine,
    Func<IEnumerable<ActionRequest>, Plan> PreviewAdmin, Func<Journal?> AdminJournal,
    Func<Plan, IProgress<ActionProgress>?, Task<IReadOnlyList<JournalEntry>>> ExecuteAdmin,
    Func<IReadOnlyCollection<string>, Task<IReadOnlyList<JournalEntry>>> UndoAdmin,
    Func<IReadOnlyCollection<string>, Task<IReadOnlyList<JournalEntry>>> PurgeAdmin,
    IReadOnlyList<CleaningRule> Rules, Func<CleaningRule, List<FoundFile>> Scan,
    Func<List<StartupProgram>> Startup, Func<StartupProgram, string, string, ActionRequest> ToggleStartup,
    RecycleBinAccess? Bin = null);

public readonly record struct BinContent(long Size, long Items);

/// <param name="Target">Cible attendue par le moteur de sécurité.</param>
public sealed record RecycleBinAccess(Func<BinContent> Read, string Target, string Source);
