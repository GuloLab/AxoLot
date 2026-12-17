using AxoKit.Care;
using AxoKit.UI;

namespace AxoCare.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) =>
        AxoApp.Run(args, "AxoCare",
            CareModule.Create());
}
