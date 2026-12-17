using AxoKit.UI;

namespace AxoKit.Pulse;

public static class PulseModule
{
    private static readonly Lazy<PulseHost> Shared = new(() => new());

    /// <summary>Un seul lecteur de capteurs, partagé par l'accueil, le monitoring et les réglages.</summary>
    public static PulseHost Host => Shared.Value;

    public static Page[] Pages { get; } =
    [
        new(Strings.PerformanceTab, Icons.Pulse, Strings.Pulse, () => new PerformanceView(Host)),
        new(Strings.SensorsTab, Icons.Temperature, Strings.Pulse, () => new SensorsView(Host)),
    ];

    public static Page Settings { get; } = new(Strings.Settings, Icons.Settings, null, () => new SettingsView(Host.Monitor), AtBottom: true);
}
