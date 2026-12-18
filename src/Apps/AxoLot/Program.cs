using AxoLot.Care;
using AxoLot.Core;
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
        if (ElevatedServer.TryRun(args, actions: true, sensors: true, out var exitCode)) return exitCode;
        Language.Use();
        PulseModule.Platform = WindowsPulse.Platform(Strings.PulseInstallDescription, Strings.PulseInstallSource);
        if (ScheduledScan.TryRun(args, out exitCode)) return exitCode;
        CareModule.Platform = WindowsSafety.Platform;
        CareSettings.ShowNotice();
        return AxoApp.Run(args, "AxoLot", () => ElevatedClient.Authorize(actions: true),
            [HomeModule.Page, .. CareWindows.Pages, .. PulseModule.Pages, .. HomeModule.Understand, PulseModule.Settings(CareSettings.Simulation, ScheduleSettings.Schedule, AboutView.Language)]);
    }
}
