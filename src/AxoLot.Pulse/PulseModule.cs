using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using Page = AxoLot.UI.Page;

namespace AxoLot.Pulse;

public static class PulseModule
{
    private static readonly Lazy<PulseHost> Shared = new(() => new(Platform ?? throw new InvalidOperationException("PulseModule.Platform")));

    /// <summary>À choisir en tête du programme, avant tout écran.</summary>
    public static PulsePlatform? Platform { get; set; }

    /// <summary>D'où viennent les relevés, quand le système donne déjà tout ce qu'il peut.</summary>
    public static string Kernel => OperatingSystem.IsMacOS() ? Strings.PulseKernelMac : Strings.PulseKernel;

    /// <summary>Un seul lecteur de capteurs, partagé par l'accueil, le monitoring et les réglages.</summary>
    public static PulseHost Host => Shared.Value;

    public static Page[] Pages =>
    [
        new(Strings.PerformanceTab, Icons.Pulse, Menus.Pulse, () => new PerformanceView(Host)),
        .. Platform?.Power is null ? Array.Empty<Page>() : 
        [
            new(Strings.AuditTab, Icons.Gauge, Menus.Pulse, () => new AuditView(Host)),
            new(Strings.PowerTab, Icons.Power, Menus.Pulse, () => new PowerView(Host)),
        ],
        new(Strings.SensorsTab, Icons.Temperature, Menus.Pulse, () => new SensorsView(Host)),
    ];

    /// <param name="extra">Réglages des autres modules, dans la même fenêtre.</param>
    public static Page[] Settings(params Func<Control>[] extra) =>
        [new(Strings.SettingsTab, Icons.Settings, Menus.Settings, () => new SettingsView(Host.Monitor, [.. extra.Select(e => e())])), AboutView.Page()];
}
