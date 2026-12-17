using AxoKit.UI;

namespace AxoKit.Pulse;

public static class PulseModule
{
    public static Module Create() =>
        new(Strings.Pulse, () => new PlaceholderView("AxoPulse", Strings.PulseText));
}
