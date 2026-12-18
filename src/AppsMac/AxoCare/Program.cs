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
        CareModule.Platform = MacSafety.Platform;
        CareSettings.ShowNotice();
        // Aucune autorisation : tout se passe dans le compte de l'utilisateur.
        return AxoApp.Run(args, "AxoCare", () => { },
        [
            new(Strings.CleanTab, Icons.Clean, Strings.Care, () => new CleaningView()),
            new(Strings.StartupTab, Icons.Startup, Strings.Care, () => new StartupView()),
            new(Strings.History, Icons.History, Strings.Care, () => new HistoryView()),
            AboutView.Page(CareSettings.Simulation, AboutView.Language),
        ]);
    }
}
