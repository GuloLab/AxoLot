using System.Runtime.CompilerServices;
using AxoLot.Care;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.Windows;

namespace AxoLot.Tests;

internal static class Platforms
{
    /// <summary>Même choix que le programme AxoLot pour Windows.</summary>
    [ModuleInitializer]
    internal static void Choose()
    {
        PulseModule.Platform = WindowsPulse.Platform("", "");
        CareModule.Platform = WindowsSafety.Platform;
        HomeModule.Platform = WindowsHome.Platform;
    }
}
