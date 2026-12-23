using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Mac;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        Language.Use();
        MacWording.Use();
        PulseModule.Platform = MacPulse.Platform;
        CareModule.Platform = MacSafety.Platform;
        HomeModule.Platform = MacHome.Platform;
        CareSettings.ShowNotice();
        // Aucune autorisation : tout se passe dans le compte de l'utilisateur.
        return AxoApp.Run(args, "AxoLot", () => { },
        [
            HomeModule.Page,
            new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
            new(Strings.QuarTab, Icons.Archive, Menus.Clean, () => new QuarantineView()),
            new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
            new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
            .. PulseModule.Pages, .. HomeModule.Understand, .. PulseModule.Settings(CareSettings.Simulation, AboutView.Language),
        ]);
    }
}
