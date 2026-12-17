using System.ComponentModel;
using System.Diagnostics;
using AxoKit.Core;
using Microsoft.Win32;

namespace AxoKit.Windows;

/// <summary>Installe un paquet d'une liste fermée depuis la source officielle winget, qui contrôle son empreinte.</summary>
internal sealed class PackageHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.InstallPackage;
    public Reversibility Reversibility => Reversibility.Partial;

    public Snapshot Capture(ActionRequest request) =>
        IsInstalled(request.Target) ? throw new SafetyException("Déjà installé.") : new("absent", 0);

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Winget("install", entry.Request.Target, "--accept-package-agreements");

    public void Undo(JournalEntry entry) => Winget("uninstall", entry.Request.Target);

    public void Purge(JournalEntry entry) => throw new SafetyException("Rien à purger.");

    public ActualState Inspect(JournalEntry entry) =>
        IsInstalled(entry.Request.Target) ? ActualState.After : ActualState.Before;

    internal static bool IsInstalled(string package)
    {
        if (package != SensorReader.PawnIoPackage) throw new SafetyException($"Paquet non autorisé : {package}");
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return key is not null;
    }

    private static void Winget(string verb, string package, params string[] extra)
    {
        _ = IsInstalled(package); // contrôle de la liste fermée
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        var start = new ProcessStartInfo(winget,
            [verb, "--id", package, "--exact", "--source", "winget", "--silent", "--disable-interactivity", "--accept-source-agreements", .. extra])
        { CreateNoWindow = true };
        Process? process;
        try { process = Process.Start(start); }
        catch (Win32Exception)
        {
            throw new SafetyException("winget est introuvable. Installe « Programme d'installation d'application » depuis le Microsoft Store.");
        }
        using (process)
        {
            // Pas d'arrêt forcé : interrompre l'installation d'un pilote serait pire que l'attendre.
            process!.WaitForExit();
            if (process.ExitCode != 0) throw new SafetyException($"winget a échoué (code 0x{process.ExitCode:X8}).");
        }
    }
}
