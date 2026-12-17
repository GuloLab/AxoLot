using AxoKit.Pulse;
using AxoKit.UI;

namespace AxoKit.Home;

public static class HomeModule
{
    public static Module Create() => new(Strings.Home, () => new HomeView(PulseModule.View));
}
