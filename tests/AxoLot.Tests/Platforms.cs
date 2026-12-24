using System.Runtime.CompilerServices;
using AxoLot.Care;
using AxoLot.Home;
using AxoLot.Pulse;
using AxoLot.Windows;

namespace AxoLot.Tests;

internal static class Platforms
{
    /// <summary>Effacé à la fin des tests.</summary>
    internal static readonly string Data = Directory.CreateTempSubdirectory("axolot").FullName;

    /// <summary>Même choix que le programme AxoLot pour Windows, mais les relevés vont dans un dossier jetable : jamais dans les données de l'utilisateur.</summary>
    [ModuleInitializer]
    internal static void Choose()
    {
        PulseModule.Platform = WindowsPulse.Platform("", "") with { UserData = Data };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(Data, true);
        CareModule.Platform = WindowsSafety.Platform;
        HomeModule.Platform = WindowsHome.Platform;
    }
}
