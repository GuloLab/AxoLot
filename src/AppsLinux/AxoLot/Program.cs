using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Linux;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (LinuxElevatedServer.TryRun(args, out var exitCode)) return exitCode;
        Language.Use();
        PulseModule.Platform = LinuxPulse.Platform;
        CareModule.Platform = LinuxSafety.Platform;
        HomeModule.Platform = LinuxHome.Platform;
        CareSettings.ShowNotice();
        if (LinuxSelfUpdate.IsInstalled) AboutView.InstallUpdate = version => new InstallUpdateView(version, Strings.UpdateInstallTextLinux, Strings.UpdateConfirmLinux, admin: true, CareLinux.Reopen);
        return AxoApp.Run(args, "AxoLot", LinuxElevatedClient.Authorize,
            [HomeModule.Page, .. CareLinux.Pages, .. PulseModule.Pages, .. HomeModule.Understand, .. PulseModule.Settings(CareSettings.Simulation, AboutView.Language)]);
    }
}
