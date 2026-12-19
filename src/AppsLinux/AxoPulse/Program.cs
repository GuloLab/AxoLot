using AxoLot.Core;
using AxoLot.Linux;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoPulse.App;

internal static class Program
{
    private static int Main(string[] args)
    {
        Language.Use();
        PulseModule.Platform = LinuxPulse.Platform;
        // Aucune autorisation : ces relevés n'utilisent pas les droits root.
        return AxoApp.Run(args, "AxoPulse", () => { }, [.. PulseModule.Pages, .. PulseModule.Settings(AboutView.Language)]);
    }
}
