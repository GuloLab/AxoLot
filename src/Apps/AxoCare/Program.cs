using AxoLot.Care;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoCare.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (ElevatedServer.TryRun(args, actions: true, sensors: false, out var exitCode)) return exitCode;
        CareSettings.ShowNotice();
        return AxoApp.Run(args, "AxoCare", [.. CareModule.Pages, AboutView.Page(CareSettings.Simulation)]);
    }
}
