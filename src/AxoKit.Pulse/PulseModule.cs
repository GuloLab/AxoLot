using AxoKit.UI;

namespace AxoKit.Pulse;

public static class PulseModule
{
    private static readonly Lazy<PulseView> Shared = new(() => new());

    /// <summary>Un seul écran, donc un seul lecteur de capteurs, partagé par l'accueil, le monitoring et les réglages.</summary>
    public static PulseView View => Shared.Value;

    public static Module Create() => new(Strings.Pulse, () => View);

    public static Module CreateSettings() => new(Strings.Settings, () => new SettingsView(View.Monitor));
}
