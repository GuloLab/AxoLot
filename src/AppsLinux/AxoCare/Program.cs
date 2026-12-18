using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Linux;
using AxoLot.UI;

namespace AxoCare.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (LinuxElevatedServer.TryRun(args, out var exitCode)) return exitCode;
        Language.Use();
        CareModule.Platform = LinuxSafety.Platform;
        CareSettings.ShowNotice();
        return AxoApp.Run(args, "AxoCare", LinuxElevatedClient.Authorize, [.. CareLinux.Pages, AboutView.Page(CareSettings.Simulation, AboutView.Language)]);
    }
}
