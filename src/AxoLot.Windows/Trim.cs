using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace AxoLot.Windows;

/// <param name="Supported">Ce que le SSD annonce à Windows, ou null s'il ne répond pas.</param>
/// <param name="Enabled">Faux si un réglage de Windows coupe le TRIM.</param>
/// <param name="Last">Dernier entretien noté par Windows, ou null si son journal n'en garde pas.</param>
public sealed record TrimState(string Drive, bool? Supported, bool Enabled, DateTimeOffset? Last);

/// <summary>Le TRIM dit au SSD quels blocs sont libres. Windows s'en charge seul ; ici, on lit s'il le fait. Sans droits admin.</summary>
public static class Trim
{
    public const string Source = "https://learn.microsoft.com/windows-server/administration/windows-commands/defrag";

    public static List<TrimState> Read()
    {
        // Même réglage que « fsutil behavior query DisableDeleteNotify ».
        using var settings = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem");
        var enabled = settings?.GetValue("DisableDeleteNotification") is not 1;
        var last = EventCollector.Optimizations();
        return [.. DriveInfo.GetDrives().Where(IsSsd).Select(d => d.Name[..2]).Select(d => new TrimState(d, Supports(d), enabled, last.TryGetValue(d, out var time) ? time : null))];
    }

    internal static bool IsSsd(DriveInfo drive) => drive.DriveType == DriveType.Fixed && drive.IsReady && drive.DriveFormat == "NTFS" && Shredder.Disk(drive.Name) == DiskKind.Flash;

    internal static bool? Supports(string drive)
    {
        using var volume = CreateFileW(@"\\.\" + drive, 0, 3, 0, 3, 0, 0); // aucun droit demandé : seulement des questions
        var answer = new byte[12]; // DEVICE_TRIM_DESCRIPTOR
        byte[] query = [8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]; // StorageDeviceTrimProperty
        return volume.IsInvalid || !DeviceIoControl(volume, 0x2D1400, query, query.Length, answer, answer.Length, out var read, 0) || read < 9 ? null : answer[8] != 0;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int read, nint overlapped);
}
