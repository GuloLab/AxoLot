using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>Installe un paquet d'une liste fermée depuis la source officielle winget, qui contrôle son empreinte.</summary>
internal sealed class PackageHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.InstallPackage;
    public Reversibility Reversibility => Reversibility.Partial;

    public Snapshot Capture(ActionRequest request) =>
        IsInstalled(request.Target) ? throw new SafetyException(Messages.AlreadyInstalled) : new("absent", 0);

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Winget("install", entry.Request.Target, "--accept-package-agreements");

    public void Undo(JournalEntry entry) => Winget("uninstall", entry.Request.Target);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) =>
        IsInstalled(entry.Request.Target) ? ActualState.After : ActualState.Before;

    internal static bool IsInstalled(string package)
    {
        if (package != SensorReader.PawnIoPackage) throw new SafetyException(string.Format(Messages.PackageForbidden, package));
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return key is not null;
    }

    private static void Winget(string verb, string package, params string[] extra)
    {
        _ = IsInstalled(package); // contrôle de la liste fermée
        AxoLot.Windows.Winget.Run([verb, "--id", package, "--exact", "--silent", .. extra]);
    }
}
