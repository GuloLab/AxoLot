using AxoKit.Pulse;
using AxoKit.UI;

namespace AxoPulse.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        AxoApp.Run(args, "AxoPulse",
            PulseModule.Create());
}
