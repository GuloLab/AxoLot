using AxoLot.Care;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        ElevatedServer.TryRun(args, actions: true, sensors: true, out var exitCode) ? exitCode : AxoApp.Run(args, "AxoLot",
            [HomeModule.Page, .. CareModule.Pages, .. PulseModule.Pages, PulseModule.Settings]);
}
