using AxoLot.Care;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (ElevatedServer.TryRun(args, actions: true, sensors: true, out var exitCode) || ScheduledScan.TryRun(args, out exitCode)) return exitCode;
        CareSettings.ShowNotice();
        return AxoApp.Run(args, "AxoLot",
            [HomeModule.Page, .. CareModule.Pages, .. PulseModule.Pages, .. HomeModule.Understand, PulseModule.Settings(CareSettings.Simulation, CareSettings.Schedule)]);
    }
}
