using System.Globalization;
using System.Management;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Place que Windows garde pour lui : son dossier temporaire, son cache de téléchargements partagés et les versions remplacées de ses composants.</summary>
public static partial class WindowsSpace
{
    /// <summary>« You can safely delete temporary files that haven't been modified within the last week. » Le Nettoyage de disque applique ce délai au même dossier.</summary>
    private const int TempDays = 7;
    /// <summary>ponytail: les plus gros d'abord, un message du canal est limité à 16 Mo. Le reste vient à la mesure suivante.</summary>
    private const int MaxFiles = 20_000;
    private const string Delivery = @"root\Microsoft\Windows\DeliveryOptimization";

    internal static string Temp { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");

    public static string Source(SpacePart part) => part switch
    {
        SpacePart.WindowsTemp => "https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr",
        SpacePart.DeliveryCache => "https://learn.microsoft.com/powershell/module/deliveryoptimization/delete-deliveryoptimizationcache",
        _ => "https://learn.microsoft.com/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder",
    };

    /// <summary>Mise en quarantaine des fichiers mesurés, que l'interface ne peut pas relire elle-même.</summary>
    public static Plan Quarantine(SpaceFacts facts, string description) => new([.. facts.Files.Select(f => new PlannedAction(Request(f.Path, description), Reversibility.Full, new(f.Before, f.Size), null))]);

    private static ActionRequest Request(string path, string description) => new(ActionKind.QuarantineFile, path, null, description, Risk.Low, Source(SpacePart.WindowsTemp));

    /// <summary>Dans le processus admin seulement.</summary>
    /// <param name="engine">Moteur admin : il prépare aussi un dossier TEMP réservé, d'où DISM lance ses fichiers.</param>
    internal static SpaceFacts Read(SafetyEngine engine, SpacePart part)
    {
        switch (part)
        {
            case SpacePart.WindowsTemp: return Read(engine, Temp);
            case SpacePart.DeliveryCache:
                long? size = null;
                try { size = DeliverySize(); }
                catch (SafetyException) { } // service coupé ou absent : non disponible
                return new(size, size > 0, []);
            default:
                using (var report = new StringWriter())
                    return ToolHandler.Launch(report, "Dism.exe", "/Online", "/English", "/Cleanup-Image", "/AnalyzeComponentStore") == 0 ? Components(report.ToString()) : new(null, false, []);
        }
    }

    internal static SpaceFacts Read(SafetyEngine engine, string temp)
    {
        var rule = new CleaningRule("windows", "Windows", [], [], TempDays, [], Risk.Low, false, "", "");
        var found = CleaningScanner.Scan(rule, [temp], DateTime.UtcNow).OrderByDescending(f => f.Size).Take(MaxFiles);
        SpaceFile[] files = [.. engine.Preview(found.Select(f => Request(f.Path, ""))).Items.Where(i => i.Snapshot is not null).Select(i => new SpaceFile(i.Request.Target, i.Snapshot!.Size, i.Snapshot.Before))];
        return new(files.Sum(f => f.Size), files.Length > 0, files);
    }

    /// <summary>
    /// Sauvegardes, fonctions désactivées et cache : la part du magasin qui ne sert pas à Windows lui-même. Le reste est partagé avec le système et ne compte pas.
    /// https://learn.microsoft.com/windows-hardware/manufacture/desktop/determine-the-actual-size-of-the-winsxs-folder
    /// </summary>
    internal static SpaceFacts Components(string report)
    {
        long? Size(string label)
        {
            var match = Regex.Match(report, label + @" : +(?<n>\d[\d.,\s]*) (?<u>bytes|KB|MB|GB|TB)\r?$", RegexOptions.Multiline);
            if (!match.Success) return null;
            var number = match.Groups["n"].Value; // « 1,023.45 » ou « 1 023,45 » selon la région du PC
            var point = number.LastIndexOfAny(['.', ',']);
            var value = double.Parse(NotDigit().Replace(number, ""), CultureInfo.InvariantCulture) / Math.Pow(10, point < 0 ? 0 : number.Length - point - 1);
            return (long)(value * Math.Pow(1024, Array.IndexOf(["bytes", "KB", "MB", "GB", "TB"], match.Groups["u"].Value)));
        }
        return new(Size("Backups and Disabled Features") + Size("Cache and Temporary Data"), Worth().IsMatch(report), []);
    }

    [GeneratedRegex(@"\D")]
    private static partial Regex NotDigit();

    [GeneratedRegex(@"Component Store Cleanup Recommended : Yes\b")]
    private static partial Regex Worth();

    /// <summary>Classe lue par Get-DeliveryOptimizationPerfSnap. Null si Windows ne donne rien.</summary>
    internal static long? DeliverySize() => ToolHandler.Manage(() =>
    {
        using var status = new ManagementObjectSearcher(Delivery, "SELECT CacheSizeBytes FROM MSFT_DOCurrentStatus");
        return status.Get().Cast<ManagementBaseObject>().Select(s => s["CacheSizeBytes"]).OfType<ulong>().Select(s => (long?)s).FirstOrDefault();
    });

    /// <summary>
    /// Commande de Microsoft : sous Windows 10, WMI mesure ce cache mais ne sait pas le vider. PowerShell ne cherche ses modules que
    /// dans le dossier de Windows : un module rangé dans celui de l'utilisateur, qu'un autre programme peut modifier, serait lancé en admin.
    /// </summary>
    /// <returns>Null si la place est rendue.</returns>
    internal static string? EmptyDeliveryCache(TextWriter report)
    {
        var before = DeliverySize();
        // Sans « -IncludePinnedFiles » : un fichier épinglé l'a été exprès.
        var code = ToolHandler.Launch(report, @"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            @"$env:PSModulePath = $PSHOME + '\Modules'; Delete-DeliveryOptimizationCache -Force");
        var after = DeliverySize();
        report.WriteLine(Messages.DeliverySizes, before / 1048576d, after / 1048576d);
        return code == 0 && (after == 0 || after < before) ? null : string.Format(Messages.DeliveryKept, code);
    }
}
