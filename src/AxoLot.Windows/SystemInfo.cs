using System.Runtime.InteropServices;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>Carte d'identité du PC, lue dans le registre de Windows. Un champ absent est null.</summary>
public static class SystemInfo
{
    public static SystemFacts Read()
    {
        using var board = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        static string? Text(RegistryKey? key, string name) => (key?.GetValue(name) as string)?.Trim() is { Length: > 0 } text ? text : null;
        // Lenovo écrit le nom commercial dans SystemVersion, les autres marques dans SystemProductName.
        var maker = Text(board, "SystemManufacturer");
        var model = maker == "LENOVO" ? Text(board, "SystemVersion") : Text(board, "SystemProductName");
        _ = GetPhysicallyInstalledSystemMemory(out var kilobytes);
        return new(maker is null && model is null ? null : $"{maker} {model}".Trim(), Text(cpu, "ProcessorNameString"), Environment.ProcessorCount,
            kilobytes * 1024, WindowsSupport.Current().Name, Text(board, "BIOSVersion"));
    }

    [DllImport("kernel32")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);
}
