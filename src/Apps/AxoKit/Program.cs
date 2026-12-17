using AxoKit.Care;
using AxoKit.Pulse;
using AxoKit.UI;

namespace AxoKit.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        AxoApp.Run(args, "AxoKit",
            new Module(Strings.Home, () => new PlaceholderView("AxoKit", Strings.HomeText)),
            CareModule.Create(),
            PulseModule.Create());
}
