using AxoKit.Pulse;
using AxoKit.UI;

namespace AxoKit.Home;

public static class HomeModule
{
    public static Page Page { get; } = new(Strings.Home, Icons.Home, null, () => new HomeView(PulseModule.Host));
}
