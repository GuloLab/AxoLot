using AxoLot.Care;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoCare.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (ElevatedServer.TryRun(args, actions: true, sensors: false, out var exitCode)) return exitCode;
        Language.Use();
        CareModule.Platform = WindowsSafety.Platform;
        CareSettings.ShowNotice();
        SelfUpdate.CleanUp();
        if (SelfUpdate.IsInstalled) AboutView.InstallUpdate = version => new InstallUpdateView(version, Strings.UpdateInstallText, Strings.UpdateConfirm, admin: false);
        return AxoApp.Run(args, "AxoCare", () => ElevatedClient.Authorize(actions: true), [.. CareWindows.Pages(), AboutView.Page(CareSettings.Simulation, AboutView.Language)]);
    }
}
