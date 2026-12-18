namespace AxoLot.UI;

/// <summary>Menu déroulant de la barre latérale.</summary>
/// <param name="Heading">Titre écrit au-dessus, ou null.</param>
public sealed record PageMenu(string Name, string Icon, string? Heading = null);

/// <summary>Rangement des écrans, repris de KUDU (MIT). Un menu qui n'a qu'un écran dans ce programme laisse place à cet écran.</summary>
public static class Menus
{
    public static PageMenu Clean => new(Strings.MenuClean, Icons.Clean);
    public static PageMenu Protection => new(Strings.Protection, Icons.Shield);
    public static PageMenu Pulse => new(Strings.Pulse, Icons.Pulse);
    public static PageMenu Software => new(Strings.MenuSoftware, Icons.Package, Strings.MenuManage);
    public static PageMenu Storage => new(Strings.MenuStorage, Icons.Disk, Strings.MenuManage);
    public static PageMenu System => new(Strings.SystemTab, Icons.Expert, Strings.MenuManage);
    public static PageMenu Activity => new(Strings.MenuActivity, Icons.History, Strings.MenuManage);
    /// <summary>En bas de la barre.</summary>
    public static PageMenu Settings => new(Strings.Settings, Icons.Settings);

    internal static PageMenu[] All => [Clean, Protection, Pulse, Software, Storage, System, Activity, Settings];
}
