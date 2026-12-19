using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

public static class HomeModule
{
    private static HomePlatform? _platform;

    /// <summary>À choisir en tête du programme, avant tout écran.</summary>
    public static HomePlatform Platform { get => _platform ?? throw new InvalidOperationException("HomeModule.Platform"); set => _platform = value; }

    /// <summary>« /Volumes/Macintosh HD » s'affiche comme dans le Finder.</summary>
    internal static string Label(DriveInfo drive) => drive.Name.StartsWith("/Volumes/", StringComparison.Ordinal) ? Path.GetFileName(drive.Name) : drive.Name;

    internal static string UserData => PulseModule.Platform!.UserData;

    /// <summary>Écrans qui croisent maintenance et monitoring : ils n'existent que dans AxoLot.</summary>
    public static Page[] Understand =>
    [
        new(Strings.TimelineTab, Icons.Clock, Menus.Activity, () => new TimelineView()),
        new(Strings.CrashTab, Icons.Warning, Menus.Activity, () => new CrashView(PulseModule.Host)),
        new(Strings.CompareTab, Icons.Gauge, Menus.Activity, () => new CompareView()),
        new(Strings.WearTab, Icons.Trend, Menus.Storage, () => new WearView()),
        // Sous Windows, elle fait partie d'Espace disque.
        .. OperatingSystem.IsWindows() ? (Page[])[] : [new(Strings.StorageTab, Icons.Counter, Menus.Storage, () => new StorageView())],
        new(Strings.ReportTab, Icons.File, Menus.Activity, () => new HealthReportView(PulseModule.Host)),
    ];

    public static Page Page => new(Strings.Home, Icons.Home, null, () => new HomeView(PulseModule.Host));
}
