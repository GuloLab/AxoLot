using System.Globalization;

namespace AxoLot.Core;

/// <summary>Mode d'alimentation choisi dans les Paramètres de Windows.</summary>
public enum PowerMode { Unknown, Efficiency, Balanced, BetterPerformance, BestPerformance }

/// <param name="Values">Une valeur par sorte de cœurs, les plus économes d'abord. Vide : Windows ne l'a pas donnée.</param>
/// <param name="FromMode">Fixée par le mode d'alimentation, qui remplace alors la valeur du plan.</param>
public sealed record PowerValue(int[] Values, bool FromMode = false);

/// <summary>Réglages du processeur sur secteur, ou sur batterie.</summary>
/// <param name="Preference">EPP : 0 favorise la vitesse, 100 l'économie.</param>
/// <param name="Boost">0 : le processeur ne dépasse pas sa fréquence nominale.</param>
public sealed record PowerSide(PowerMode Mode, PowerValue Preference, PowerValue Minimum, PowerValue Maximum, PowerValue Boost);

/// <summary>Réglages d'alimentation qui s'appliquent vraiment, relus à chaque demande : un autre logiciel peut les changer.</summary>
/// <param name="ModeApplies">Faux si le plan n'est pas de type « Utilisation normale » : Windows n'y propose pas de mode.</param>
/// <param name="Battery">null pour un PC sans batterie.</param>
/// <param name="ThrottlingOff">Windows ne freine plus les programmes en arrière-plan (EcoQoS).</param>
public sealed record PowerState(string Plan, bool ModeApplies, bool OnBattery, PowerSide Mains, PowerSide? Battery, bool ThrottlingOff);

/// <summary>Liste fermée de ce qu'AxoLot sait changer.</summary>
public enum PowerSetting { Mode, Preference, Minimum, Maximum, Boost, Throttling }

/// <summary>Un réglage, pour une source d'énergie. Écrit « Battery|Mode », ou « Mains|Preference|plan » : le mode est commun à tous les plans.</summary>
public sealed record PowerTarget(PowerSetting Setting, bool Battery, Guid? Plan)
{
    /// <summary>Freinage des programmes en arrière-plan : un seul réglage pour tout le PC, écrit par le processus admin.</summary>
    public static readonly PowerTarget Throttling = new(PowerSetting.Throttling, false, null);

    /// <summary>Valeurs de <see cref="Throttling"/>, celles de la stratégie « PowerThrottlingTurnOff » : non configurée, ou 1 pour ne plus freiner. 0 vaut non configurée.</summary>
    public const string NotSet = "NotSet", TurnedOff = "1";

    public override string ToString() => $"{(Setting == PowerSetting.Throttling ? "Pc" : Battery ? "Battery" : "Mains")}|{Setting}{(Plan is { } plan ? $"|{plan}" : "")}";

    /// <returns>null pour toute cible hors de la liste.</returns>
    public static PowerTarget? Parse(string text)
    {
        var parts = text.Split('|');
        if (parts.Length < 2 || parts[0] is not ("Mains" or "Battery" or "Pc") || !Enum.TryParse<PowerSetting>(parts[1], out var setting)) return null;
        Guid? plan = parts.Length > 2 && Guid.TryParse(parts[2], out var id) ? id : null;
        var target = new PowerTarget(setting, parts[0] == "Battery", plan);
        return target.ToString() == text && setting is PowerSetting.Mode or PowerSetting.Throttling == plan is null ? target : null;
    }

    /// <summary>Bornes données par Microsoft pour chaque réglage, et seuls modes que sa fonction accepte.</summary>
    public bool Accepts(string? value) => Setting switch
    {
        PowerSetting.Mode => value is nameof(PowerMode.Efficiency) or nameof(PowerMode.Balanced) or nameof(PowerMode.BestPerformance),
        PowerSetting.Throttling => value is NotSet or "0" or TurnedOff,
        _ => Numbers(value) is { Length: > 0 and <= 3 } numbers && numbers.All(n => n >= 0 && n <= (Setting == PowerSetting.Boost ? 4 : 100)),
    };

    /// <summary>« 33/40 » : une valeur par sorte de cœurs.</summary>
    public static string Text(IEnumerable<int> values) => string.Join('/', values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    /// <returns>null si ce n'est pas exactement la forme écrite par <see cref="Text"/>.</returns>
    public static int[]? Numbers(string? value)
    {
        var numbers = (value ?? "").Split('/').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).ToArray();
        return Text(numbers) == value ? numbers : null;
    }
}

/// <summary>De quoi proposer un réglage, pour une source d'énergie.</summary>
/// <param name="Plan">Valeurs écrites dans le plan, même si un mode les remplace. Un réglage illisible n'y est pas.</param>
/// <param name="Default">Valeurs d'origine de Windows sur ce PC, pour un plan « Utilisation normale ».</param>
/// <param name="ByMode">Valeurs que fixe chaque mode sur ce PC : elles remplacent celles du plan.</param>
/// <param name="CanSetMode">Windows permet de changer le mode en cours, et de le remettre ensuite.</param>
public sealed record PowerOptions(IReadOnlyDictionary<PowerSetting, int[]> Plan, IReadOnlyDictionary<PowerSetting, int[]> Default,
    IReadOnlyDictionary<(PowerMode Mode, PowerSetting Setting), int[]> ByMode, bool CanSetMode);

/// <param name="Battery">null pour un PC sans batterie.</param>
public sealed record PowerChoices(Guid Plan, PowerState State, PowerOptions Mains, PowerOptions? Battery);

/// <summary>Réglages d'alimentation d'un système : lecture, puis modification par le moteur de sécurité.</summary>
/// <param name="Current">Valeur en cours d'une cible, sous la forme du journal, ou null si elle est illisible.</param>
/// <param name="PreviewAdmin">Aperçu, sans droits, d'actions que le processus élevé contrôlera à nouveau.</param>
/// <param name="AdminJournal">Journal admin en lecture seule, ou null s'il n'existe pas encore.</param>
public sealed record PowerControl(Func<PowerState?> Read, Func<PowerChoices?> Choices, Func<string, string?> Current, Func<SafetyEngine> CreateEngine,
    Func<IEnumerable<ActionRequest>, Plan> PreviewAdmin, Func<Plan, IProgress<ActionProgress>?, Task<IReadOnlyList<JournalEntry>>> ExecuteAdmin, Func<Journal?> AdminJournal);

/// <summary>Réglage changé par AxoLot et pas encore revenu à l'origine.</summary>
/// <param name="Origin">Valeur trouvée avant la première modification d'AxoLot.</param>
/// <param name="Set">Dernière valeur posée par AxoLot.</param>
/// <param name="Current">Valeur en cours, ou null si elle est illisible, par exemple si le plan a été supprimé.</param>
public sealed record PowerMark(ActionRequest Request, string Origin, string Set, string? Current)
{
    /// <summary>Un autre programme, Windows ou l'utilisateur a changé la valeur depuis.</summary>
    public bool Drifted => Current != Set;

    /// <param name="entries">Actions du journal, de la plus ancienne à la plus récente.</param>
    public static List<PowerMark> Read(IEnumerable<JournalEntry> entries, Func<string, string?> current)
    {
        var open = new Dictionary<string, (JournalEntry Last, string Origin)>();
        foreach (var entry in entries.Where(e => e.State == ActionState.Verified && e.Request is { Kind: ActionKind.SetPowerSetting, Argument: not null }))
        {
            var origin = open.TryGetValue(entry.Request.Target, out var mark) ? mark.Origin : entry.Before;
            // Revenu à la valeur d'origine : plus rien à rendre. Une modification suivante aura sa propre origine.
            if (entry.Request.Argument == origin) open.Remove(entry.Request.Target);
            else open[entry.Request.Target] = (entry, origin);
        }
        return [.. open.Values.Select(m => new PowerMark(m.Last.Request, m.Origin, m.Last.Request.Argument!, current(m.Last.Request.Target)))];
    }
}
