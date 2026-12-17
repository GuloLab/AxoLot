using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

public static class HomeModule
{
    public static Page Page { get; } = new(Strings.Home, Icons.Home, null, () => new HomeView(PulseModule.Host));
}
