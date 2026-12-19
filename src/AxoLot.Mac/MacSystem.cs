using System.Xml.Linq;
using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>Disque, batterie, protections, sauvegarde et mises à jour, pour l'accueil. Lecture seule, sans mot de passe ni accès à Internet.</summary>
public static class MacSystem
{
    public const string BatterySource = "IOKit, AppleSmartBattery (DesignCapacity, AppleRawMaxCapacity)";

    /// <summary>Volume de démarrage, sous son nom : /Volumes contient un lien vers « / ».
    /// ponytail: les disques externes ne sont pas suivis. À ajouter s'ils manquent, en les distinguant des images disque ouvertes.</summary>
    public static IEnumerable<DriveInfo> Drives()
    {
        var link = Directory.Exists("/Volumes") ? new DirectoryInfo("/Volumes").EnumerateFileSystemInfos().FirstOrDefault(v => v.LinkTarget == "/") : null;
        return new[] { new DriveInfo(link?.FullName ?? "/") }.Where(d => d.IsReady && d.TotalSize > 0);
    }

    public static List<BatteryHealth> Batteries() => Batteries(Native.Registry("AppleSmartBattery", ["BatteryInstalled", "MaxCapacity", "AppleRawMaxCapacity", "DesignCapacity", "CycleCount"]));

    /// <summary>En mAh. Une valeur absente écarte la batterie : rien n'est estimé.</summary>
    internal static List<BatteryHealth> Batteries(List<Dictionary<string, XElement>> entries) => [.. entries.Where(b => b.GetValueOrDefault("BatteryInstalled")?.Name.LocalName != "false")
        .Select(b =>
        {
            long Value(string key) => (long)(b.GetValueOrDefault(key).Number() ?? 0);
            // Puce Apple : MaxCapacity vaut 100 et la vraie capacité est ailleurs. Intel : MaxCapacity est déjà en mAh.
            var full = Value("AppleRawMaxCapacity") is > 0 and var raw ? raw : Value("MaxCapacity") is > 100 and var old ? old : 0;
            return new BatteryHealth("Mac", Value("DesignCapacity"), full, Value("CycleCount") is > 0 and var cycles ? (int)cycles : null, []);
        }).Where(b => b.Design > 0 && b.Full > 0)];

    /// <summary>« Verified », « Failing » ou « Not Supported ». diskutil(8)</summary>
    public static string? DiskStatus()
    {
        var volume = Info("/");
        // Un volume APFS est virtuel : l'état est celui du disque qui le porte.
        var store = volume.Item("APFSPhysicalStores")?.Elements("dict").FirstOrDefault().Item("APFSPhysicalStore").Text();
        return (store is null ? volume : Info(store)).Item("SMARTStatus").Text();

        static XElement? Info(string disk) => Native.Plist(Output("/usr/sbin/diskutil", "info", "-plist", disk));
    }

    /// <summary>csrutil(8), spctl(8) et fdesetup(8). null : réponse non reconnue.</summary>
    public static bool? Integrity() => Answer(MacTool.Run("/usr/bin/csrutil", "status"), "status: enabled", "status: disabled");
    public static bool? Gatekeeper() => Answer(MacTool.Run("/usr/sbin/spctl", "--status"), "assessments enabled", "assessments disabled");
    public static bool? FileVault() => Answer(MacTool.Run("/usr/bin/fdesetup", "status"), "FileVault is On", "FileVault is Off");

    internal static bool? Answer((int Code, string Output, string Errors) tool, string yes, string no)
    {
        var text = tool.Output + tool.Errors;
        return text.Contains(yes, StringComparison.Ordinal) ? true : text.Contains(no, StringComparison.Ordinal) ? false : null;
    }

    /// <summary>Disques réglés dans Time Machine. La date de la dernière sauvegarde demande l'accès complet au disque : elle n'est pas lue. tmutil(8)</summary>
    public static int Backups() => Backups(Native.Plist(Output("/usr/bin/tmutil", "destinationinfo", "-X")));

    internal static int Backups(XElement? answer) => answer.Item("Destinations")?.Elements("dict").Count() ?? 0;

    /// <summary>Mises à jour trouvées par la dernière recherche de macOS. « --no-scan » n'interroge pas Apple. softwareupdate(8)</summary>
    public static List<string> Updates() => Updates(Output("/usr/sbin/softwareupdate", "--list", "--no-scan"));

    /// <summary>« * Label: macOS Sequoia 15.8.4-24H326 », puis « Title: macOS Sequoia 15.8.4, Version: 15.8.4, … ».</summary>
    internal static List<string> Updates(string output)
    {
        var lines = output.Split('\n').Select(l => l.Trim()).ToList();
        return [.. lines.Select((line, i) => (line, next: i + 1 < lines.Count ? lines[i + 1] : "")).Where(l => l.line.StartsWith("* ", StringComparison.Ordinal))
            .Select(l => l.next.StartsWith("Title: ", StringComparison.Ordinal) ? l.next["Title: ".Length..].Split(", Version:")[0] : l.line[(l.line.IndexOf(": ", StringComparison.Ordinal) + 2)..])];
    }

    private static string Output(string path, params string[] arguments)
    {
        var (code, output, errors) = MacTool.Run(path, arguments);
        return code == 0 ? output : throw MacTool.Failed(path, code, errors);
    }
}
