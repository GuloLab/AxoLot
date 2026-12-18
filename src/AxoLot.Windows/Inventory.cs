using System.Management;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="IsWindows">Son programme est dans le dossier de Windows.</param>
/// <param name="Locked">Indispensable : AxoLot refuse de le modifier.</param>
public sealed record ServiceInfo(string Name, string Title, string? Description, bool Running, ServiceStart Start, bool IsWindows, bool Locked);

public sealed record DriverInfo(string Device, string? Provider, string? Version, DateTime? Date, string? Class, bool Signed);

/// <param name="Code">Code d'erreur du Gestionnaire de périphériques.</param>
public sealed record DeviceProblem(string Name, uint Code);

/// <summary>Services, pilotes et périphériques en erreur. Lecture seule.</summary>
public static class Inventory
{
    public const string ServiceSource = "https://learn.microsoft.com/windows/win32/services/service-configuration";
    public const string DeviceCodes = "https://support.microsoft.com/topic/error-codes-in-device-manager-in-windows-524e9e89-4dee-8883-0afa-6bca0456324e";

    /// <summary>Pages d'assistance officielles. Le nom du fabricant vient du BIOS.</summary>
    private static readonly (string Maker, string Url)[] Support =
    [
        ("LENOVO", "https://support.lenovo.com/"), ("Dell", "https://www.dell.com/support/home/"), ("HP", "https://support.hp.com/drivers"),
        ("Hewlett", "https://support.hp.com/drivers"), ("ASUS", "https://www.asus.com/support/"), ("Acer", "https://www.acer.com/support"),
        ("Micro-Star", "https://www.msi.com/support"), ("Gigabyte", "https://www.gigabyte.com/Support"), ("Microsoft", "https://support.microsoft.com/surface"),
    ];

    public static (string Maker, string Url)? Maker()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        var name = key?.GetValue("SystemManufacturer") as string ?? "";
        var found = Support.FirstOrDefault(s => name.StartsWith(s.Maker, StringComparison.OrdinalIgnoreCase));
        return found.Url is null ? null : (name.Trim(), found.Url);
    }

    public static List<ServiceInfo> Services()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + '\\';
        return [.. Query("SELECT Name, DisplayName, Description, State, StartMode, DelayedAutoStart, PathName FROM Win32_Service", o =>
        {
            var name = (string)o["Name"];
            var start = (o["StartMode"] as string) switch
            {
                "Auto" => o["DelayedAutoStart"] is true ? ServiceStart.AutomaticDelayed : ServiceStart.Automatic,
                "Disabled" => ServiceStart.Disabled,
                _ => ServiceStart.Manual,
            };
            var path = (o["PathName"] as string ?? "").TrimStart('"');
            return new ServiceInfo(name, o["DisplayName"] as string ?? name, o["Description"] as string, o["State"] as string == "Running", start,
                path.StartsWith(windows, StringComparison.OrdinalIgnoreCase), ServiceHandler.IsProtected(name));
        }).OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static List<DriverInfo> Drivers() =>
        [.. Query("SELECT DeviceName, DriverProviderName, DriverVersion, DriverDate, DeviceClass, IsSigned FROM Win32_PnPSignedDriver", o => new DriverInfo(
            o["DeviceName"] as string ?? "", o["DriverProviderName"] as string, o["DriverVersion"] as string,
            o["DriverDate"] is string date ? ManagementDateTimeConverter.ToDateTime(date) : null, o["DeviceClass"] as string, o["IsSigned"] is true))
            .Where(d => d.Device.Length > 0).Distinct().OrderBy(d => d.Device, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Le code 22 veut dire « désactivé par l'utilisateur » et le 45 « débranché » : ce ne sont pas des pannes.</summary>
    public static List<DeviceProblem> Problems() =>
        [.. Query("SELECT Name, DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0", o =>
            new DeviceProblem(o["Name"] as string ?? (string)o["DeviceID"], (uint)o["ConfigManagerErrorCode"])).Where(p => p.Code is not (22 or 45))];

    internal static List<T> Query<T>(string query, Func<ManagementBaseObject, T> read) => ToolHandler.Manage(() =>
    {
        using var search = new ManagementObjectSearcher(query);
        using var found = search.Get();
        var list = new List<T>();
        foreach (var item in found)
            using (item) list.Add(read(item));
        return list;
    });
}
