using System.Diagnostics;
using AxoLot.Care;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Home;

/// <summary>Accueil sous Windows : journaux, rapports d'écran bleu, état de sécurité et fin de support.</summary>
public static class WindowsHome
{
    public static HomePlatform Platform { get; } = new(EventCollector.Read, ProgramInventory.Read, ElevatedClient.ReadReportsAsync, DriverFiles.Find,
        WearReader.Ssds, WearReader.Batteries, WearReader.BatterySource,
        () => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady),
        [
            (Strings.CheckWindows, () => [Support(WindowsSupport.Current(), DateOnly.FromDateTime(DateTime.Now), WindowsSupport.PinnedVersion())]),
            (Strings.SecurityTab, () => Security([.. SecurityStatus.Read().Where(i => i.Id != "Support")])),
        ],
        EventCollector.UnexpectedSource, (Icons.Wrench, Strings.RepairTab),
        // Page des Paramètres de Windows : AxoLot n'y change rien.
        () => Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true })?.Dispose());

    internal static Check Support(WindowsSupport windows, DateOnly today, string? pinned = null)
    {
        if (windows.End is not { } end) return new(CheckState.Unavailable, Strings.CheckWindows, CareText.Format(Strings.CheckWindowsUnknown, windows.Name));
        var proof = CareText.Format(Strings.CheckWindowsProof, windows.Name, end.ToDateTime(default), WindowsSupport.Source);
        // Sans ce rappel, « Ouvrir Windows Update » mènerait à un écran qui ne propose rien.
        if (pinned is not null && today.AddDays(60) > end) proof += "\n" + CareText.Format(Strings.CheckWindowsPinned, pinned);
        if (today > end)
        {
            // Une inscription aux mises à jour étendues n'est pas visible d'ici : le doute est écrit plutôt que tranché.
            var extended = windows.IsWindows10 && today <= WindowsSupport.ExtendedEnd;
            return new(extended ? CheckState.Warning : CheckState.Important, CareText.Format(Strings.CheckWindowsEnded, windows.Name),
                extended ? proof + "\n" + CareText.Format(Strings.CheckWindowsExtended, WindowsSupport.ExtendedEnd.ToDateTime(default)) : proof, Destination.WindowsUpdate);
        }
        return today.AddDays(60) > end
            ? new(CheckState.Advice, CareText.Format(Strings.CheckWindowsSoon, windows.Name), proof, Destination.WindowsUpdate)
            : new(CheckState.Ok, CareText.Format(Strings.CheckWindowsOk, windows.Name), proof);
    }

    /// <summary>Un état inconnu reste « non vérifié ». Le chiffrement et le démarrage sécurisé sont des conseils : bien des PC fixes s'en passent.</summary>
    internal static IEnumerable<Check> Security(IReadOnlyList<SecurityItem> items) => items.Select(item => new Check(item.State switch
    {
        SecurityState.Good => CheckState.Ok,
        SecurityState.Unknown => CheckState.Unavailable,
        _ => item.Id switch
        {
            "Antivirus" or "Firewall" or "Uac" => CheckState.Important,
            "Encryption" or "SecureBoot" or "Restart" => CheckState.Advice,
            _ => CheckState.Warning,
        },
    }, SecurityView.Title(item), SecurityView.Text(item), Destination.Security));
}
