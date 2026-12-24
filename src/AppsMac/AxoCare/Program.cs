using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Mac;
using AxoLot.UI;

namespace AxoCare.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        Language.Use();
        MacWording.Use();
        CareModule.Platform = MacSafety.Platform;
        CareSettings.ShowNotice();
        // Aucune autorisation : tout se passe dans le compte de l'utilisateur.
        return AxoApp.Run(args, "AxoCare", () => { },
        [
            new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
            new(Strings.QuarTab, Icons.Archive, Menus.Clean, () => new QuarantineView()),
            new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
            new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
            AboutView.Page(CareSettings.Simulation, AboutView.Language),
        ]);
    }
}
