using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

public enum SecurityState { Good, Bad, Unknown }

/// <param name="Id">Antivirus, Firewall, Uac, Support, Updates, Restart, Encryption, SecureBoot ou Definitions.</param>
/// <param name="Value">Mesure à montrer avec l'état : date ou détail.</param>
public sealed record SecurityItem(string Id, SecurityState State, string? Value = null);

/// <summary>État de sécurité de Windows. Lecture seule, sans droits admin ni réseau.</summary>
public static class SecurityStatus
{
    public const string Source = "https://learn.microsoft.com/windows/win32/api/wscapi/nf-wscapi-wscgetsecurityproviderhealth";

    /// <summary>Chaque lecture est indépendante : un échec donne « non disponible », jamais « protégé ».</summary>
    public static List<SecurityItem> Read() =>
    [
        Safe("Antivirus", () => Health(4)),
        Safe("Definitions", Definitions),
        Safe("Firewall", () => Health(1)),
        Safe("Uac", () => Health(0x40)),
        Safe("Support", () => Support(WindowsSupport.Current(), DateOnly.FromDateTime(DateTime.Now))),
        Safe("Updates", Updates),
        Safe("Restart", () => Com("Microsoft.Update.SystemInfo", info => (bool)info.RebootRequired) ? (SecurityState.Bad, null) : (SecurityState.Good, null)),
        Safe("Encryption", Encryption),
        Safe("SecureBoot", () =>
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            return (key?.GetValue("UEFISecureBootEnabled") switch { 1 => SecurityState.Good, 0 => SecurityState.Bad, _ => SecurityState.Unknown }, null);
        }),
    ];

    private static SecurityItem Safe(string id, Func<(SecurityState State, string? Value)> read)
    {
        try
        {
            var (state, value) = read();
            return new(id, state, value);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return new(id, SecurityState.Unknown); }
    }

    /// <summary>Centre de sécurité de Windows : tient compte d'un antivirus ou d'un pare-feu d'un autre éditeur.</summary>
    private static (SecurityState, string?) Health(uint provider) => WscGetSecurityProviderHealth(provider, out var health) != 0
        ? (SecurityState.Unknown, null)
        : (health == 0 ? SecurityState.Good : SecurityState.Bad, null);

    /// <summary>Âge des définitions de Microsoft Defender. Sans objet si un autre antivirus protège le PC.</summary>
    private static (SecurityState, string?) Definitions()
    {
        using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT AMRunningMode, AntivirusSignatureLastUpdated FROM MSFT_MpComputerStatus");
        using var status = search.Get().Cast<ManagementObject>().FirstOrDefault();
        if (status?["AMRunningMode"] as string != "Normal" || status["AntivirusSignatureLastUpdated"] is not string text) return (SecurityState.Unknown, null);
        return Dated(ManagementDateTimeConverter.ToDateTime(text), 7);
    }

    /// <summary>Faux si un autre antivirus protège le PC.</summary>
    internal static bool IsDefenderActive() => ToolHandler.Manage(() =>
    {
        using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Defender", "SELECT AMRunningMode FROM MSFT_MpComputerStatus");
        using var status = search.Get().Cast<ManagementObject>().FirstOrDefault();
        return status?["AMRunningMode"] as string == "Normal";
    });

    internal static (SecurityState, string?) Support(WindowsSupport windows, DateOnly today) => windows.End is not { } end
        ? (SecurityState.Unknown, null)
        : (today <= end ? SecurityState.Good : SecurityState.Bad, string.Format(Messages.WindowsUntil, windows.Name, Long(end.ToDateTime(default))));

    private static (SecurityState, string?) Updates() => Com("Microsoft.Update.AutoUpdate", auto => auto.Results.LastInstallationSuccessDate is DateTime date
        ? Dated(DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime(), 45) // au moins une mise à jour mensuelle
        : (SecurityState.Unknown, null));

    private static (SecurityState, string?) Dated(DateTime date, int maxDays) =>
        (date > DateTime.Now.AddDays(-maxDays) ? SecurityState.Good : SecurityState.Bad, Long(date));

    private static string Long(DateTime date) => string.Format(Messages.DateLong, date);

    /// <summary>1, 3 et 5 : disque chiffré ou en cours de chiffrement. La lecture complète de BitLocker exige des droits admin.</summary>
    private static (SecurityState, string?) Encryption() => Com("Shell.Application", shell =>
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        return shell.NameSpace(drive).Self.ExtendedProperty("System.Volume.BitLockerProtection") is int state
            ? (state is 1 or 3 or 5 ? SecurityState.Good : SecurityState.Bad, (string?)drive[..2])
            : (SecurityState.Unknown, null);
    });

    private static T Com<T>(string name, Func<dynamic, T> read)
    {
        var instance = Activator.CreateInstance(Type.GetTypeFromProgID(name, throwOnError: true)!)!;
        try { return read((dynamic)instance); }
        finally { Marshal.FinalReleaseComObject(instance); }
    }

    [DllImport("wscapi"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WscGetSecurityProviderHealth(uint providers, out int health);
}

/// <param name="Normal">Valeur d'origine de Windows, ou null si la valeur n'existe pas.</param>
/// <param name="Stricter">Autre valeur au moins aussi protectrice, déjà posée par l'utilisateur ou un autre outil : jamais remplacée par la nôtre.</param>
public sealed record PrivacyValue(string Target, int Private, int? Normal, int? Stricter = null)
{
    public bool IsPrivate(int? value) => value == Private || (Stricter is not null && value == Stricter);
}

/// <summary>Réglage de confidentialité documenté par Microsoft. Rien qui touche Defender, le pare-feu, l'UAC ou l'installation des mises à jour.</summary>
public sealed record PrivacySetting(string Id, string Source, params PrivacyValue[] Values)
{
    private const string Connections = "https://learn.microsoft.com/windows/privacy/manage-connections-from-windows-operating-system-components-to-microsoft-services";
    private const string Policies = @"HKLM\Software\Policies\Microsoft\Windows\";

    public static IReadOnlyList<PrivacySetting> All { get; } =
    [
        new("Advertising", Connections, new PrivacyValue(Policies + "AdvertisingInfo|DisabledByGroupPolicy", 1, null)),
        new("Diagnostics", "https://learn.microsoft.com/windows/privacy/configure-windows-diagnostic-data-in-your-organization",
            new PrivacyValue(Policies + "DataCollection|AllowTelemetry", 1, null, Stricter: 0)),
        new("Activity", Connections, new PrivacyValue(Policies + "System|EnableActivityFeed", 0, null),
            new PrivacyValue(Policies + "System|PublishUserActivities", 0, null), new PrivacyValue(Policies + "System|UploadUserActivities", 0, null)),
        new("Sharing", "https://learn.microsoft.com/windows/deployment/do/waas-delivery-optimization-reference",
            new PrivacyValue(Policies + "DeliveryOptimization|DODownloadMode", 0, null, Stricter: 99)),
        new("Launches", Connections, new PrivacyValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced|Start_TrackProgs", 0, null)),
        new("Languages", Connections, new PrivacyValue(@"HKCU\Control Panel\International\User Profile|HttpAcceptLanguageOptOut", 1, null)),
        new("Speech", Connections, new PrivacyValue(@"HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy|HasAccepted", 0, 1)),
        new("Typing", Connections, new PrivacyValue(@"HKCU\Software\Microsoft\InputPersonalization|RestrictImplicitTextCollection", 1, 0),
            new PrivacyValue(@"HKCU\Software\Microsoft\InputPersonalization|RestrictImplicitInkCollection", 1, 0)),
        new("Feedback", Connections, new PrivacyValue(@"HKCU\Software\Microsoft\Siuf\Rules|NumberOfSIUFInPeriod", 0, null),
            new PrivacyValue(@"HKCU\Software\Microsoft\Siuf\Rules|PeriodInNanoSeconds", 0, null)),
    ];

    /// <summary>Portes rarement utiles, à fermer. Même mécanisme que la confidentialité.</summary>
    public static IReadOnlyList<PrivacySetting> Hardening { get; } =
    [
        new("AutoRun", "https://learn.microsoft.com/windows/win32/shell/autoplay-reg",
            new PrivacyValue(@"HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer|NoDriveTypeAutoRun", 0xFF, null)),
        new("Llmnr", "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-dnsclient",
            new PrivacyValue(@"HKLM\Software\Policies\Microsoft\Windows NT\DNSClient|EnableMulticast", 0, null)),
        new("RemoteHelp", "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-remoteassistance",
            new PrivacyValue(@"HKLM\Software\Policies\Microsoft\Windows NT\Terminal Services|fAllowToGetHelp", 0, null)),
        new("FileExtensions", "https://learn.microsoft.com/openspecs/windows_protocols/ms-gppref/3c837e92-016e-4148-86e5-b4f0381a757f",
            new PrivacyValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced|HideFileExt", 0, 1)),
    ];

    /// <summary>Concerne tous les comptes du PC.</summary>
    public bool Admin => Values[0].Target.StartsWith("HKLM", StringComparison.Ordinal);

    internal static IEnumerable<string> Targets(string hive) =>
        All.Concat(Hardening).SelectMany(s => s.Values).Select(v => v.Target).Where(t => t.StartsWith(hive, StringComparison.Ordinal));

    /// <summary>Vrai seulement si toutes ses valeurs sont en place.</summary>
    public bool IsPrivate() => Values.All(v => v.IsPrivate(Read(v.Target)));

    /// <summary>Seules les valeurs à changer : les autres restent telles quelles.</summary>
    public IEnumerable<ActionRequest> Set(bool isPrivate, string description) => Values
        .Where(v => isPrivate ? !v.IsPrivate(Read(v.Target)) : Read(v.Target) != v.Normal)
        .Select(v => new ActionRequest(ActionKind.SetRegistryValue, v.Target,
            (isPrivate ? v.Private : v.Normal) is { } value ? JsonSerializer.Serialize(new RegistryData(RegistryValueKind.DWord, [value.ToString(System.Globalization.CultureInfo.InvariantCulture)])) : null,
            description, Risk.Low, Source));

    private static int? Read(string target)
    {
        var bar = target.IndexOf('|');
        using var root = RegistryKey.OpenBaseKey(target.StartsWith("HKLM", StringComparison.Ordinal) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = root.OpenSubKey(target[5..bar]);
        return key?.GetValue(target[(bar + 1)..]) switch { int value => value, long value => (int)value, _ => null };
    }
}
