using AxoLot.Core;
using AxoLot.Mac;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoPulse.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        Language.Use();
        MacWording.Use();
        PulseModule.Platform = MacPulse.Platform;
        // Aucune autorisation : macOS donne ces relevés à tout programme.
        return AxoApp.Run(args, "AxoPulse", () => { }, [.. PulseModule.Pages, .. PulseModule.Settings(AboutView.Language)]);
    }
}
