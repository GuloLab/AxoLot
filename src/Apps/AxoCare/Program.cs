using AxoKit.Care;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoCare.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        ElevatedServer.TryRun(args, actions: true, sensors: false, out var exitCode) ? exitCode : AxoApp.Run(args, "AxoCare",
            CareModule.Create(),
            HistoryModule.Create());
}
