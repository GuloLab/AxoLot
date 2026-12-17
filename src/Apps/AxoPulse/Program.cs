using AxoKit.Pulse;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoPulse.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        ElevatedServer.TryRun(args, actions: false, sensors: true, out var exitCode) ? exitCode : AxoApp.Run(args, "AxoPulse",
            PulseModule.Create(),
            PulseModule.CreateSettings());
}
