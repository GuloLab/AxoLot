using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>AxoPulse sous Windows : relevés limités sans pilote, complets avec PawnIO et le processus admin.</summary>
public static class WindowsPulse
{
    /// <param name="description">Texte de l'installation du pilote dans l'historique.</param>
    /// <param name="source">Origine du pilote, dans l'historique.</param>
    public static PulsePlatform Platform(string description, string source) => new(WindowsSafety.UserData, WindowsSafety.UseWindowsSqlite, SystemInfo.Read, SensorReader.ReadLocalAsync,
        new(ElevatedClient.ReadSensorsAsync, () => SensorReader.IsPawnIoInstalled, () =>
        {
            var engine = WindowsSafety.CreateUserEngine();
            return engine.Execute(engine.Preview([new(ActionKind.InstallPackage, SensorReader.PawnIoPackage, null, description, Risk.Medium, source)]).Confirm())[0];
        }), new(ProgramMeter.Read, Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")),
        new(PowerReader.Read, PowerReader.Choices, target => PowerTarget.Parse(target) is { } power ? PowerReader.Current(power) : null, () => WindowsSafety.CreateUserEngine(),
            WindowsSafety.PreviewAdmin, ElevatedClient.ExecuteAsync, WindowsSafety.OpenAdminJournal));
}
