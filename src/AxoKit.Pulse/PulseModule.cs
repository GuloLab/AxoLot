using AxoKit.UI;

namespace AxoKit.Pulse;

public static class PulseModule
{
    public static Module Create() =>
        new(Strings.Pulse, () => new PulseView());
}
