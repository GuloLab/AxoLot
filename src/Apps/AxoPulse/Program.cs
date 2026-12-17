using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoPulse.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        ElevatedServer.TryRun(args, actions: false, sensors: true, out var exitCode) ? exitCode : AxoApp.Run(args, "AxoPulse",
            [.. PulseModule.Pages, PulseModule.Settings()]);
}
