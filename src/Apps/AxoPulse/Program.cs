using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoPulse.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (ElevatedServer.TryRun(args, AdminScope.Power, sensors: true, out var exitCode)) return exitCode;
        Language.Use();
        PulseModule.Platform = WindowsPulse.Platform(Strings.PulseInstallDescription, Strings.PulseInstallSource);
        return AxoApp.Run(args, "AxoPulse", ElevatedClient.Authorize, [.. PulseModule.Pages, .. PulseModule.Settings(AboutView.Language)]);
    }
}
