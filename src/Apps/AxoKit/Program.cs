using AxoKit.Care;
using AxoKit.Pulse;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        ElevatedServer.TryRun(args, actions: true, sensors: true, out var exitCode) ? exitCode : AxoApp.Run(args, "AxoKit",
            new Module(Strings.Home, () => new PlaceholderView("AxoKit", Strings.HomeText)),
            CareModule.Create(),
            PulseModule.Create(),
            HistoryModule.Create());
}
