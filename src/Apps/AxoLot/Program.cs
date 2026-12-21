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
        HomeModule.Platform = WindowsHome.Platform;
        PulseModule.Platform = WindowsPulse.Platform(Strings.PulseInstallDescription, Strings.PulseInstallSource);
        CareModule.Platform = WindowsSafety.Platform;
        if (ScheduledScan.TryRun(args, out exitCode)) return exitCode;
        CareSettings.ShowNotice();
        SelfUpdate.CleanUp();
        if (SelfUpdate.IsInstalled) AboutView.InstallUpdate = version => new InstallUpdateView(version, Strings.UpdateInstallText, Strings.UpdateConfirm, admin: false);
        return AxoApp.Run(args, "AxoLot", () => ElevatedClient.Authorize(actions: true),
            [HomeModule.Page, .. CareWindows.Pages(() => new StorageView(part: true)), .. PulseModule.Pages, .. HomeModule.Understand, .. PulseModule.Settings(ScheduleSettings.Schedule, CareSettings.Simulation, AboutView.Language)]);
    }
}
