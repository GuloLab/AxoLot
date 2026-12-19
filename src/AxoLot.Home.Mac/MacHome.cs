using System.Diagnostics;
using AxoLot.Care;
using AxoLot.Mac;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Accueil sous macOS : historique d'installation, rapports de diagnostic, protections et sauvegarde.</summary>
public static class MacHome
{
    public static HomePlatform Platform { get; } = new(MacEvents.Read, MacEvents.Programs,
        AdminReports: null, // rien ne demande de mot de passe
        Driver: name => new(name, null, Strings.MacExtension, null),
        Ssds: () => [], // Apple ne documente pas la lecture de l'usure
        MacSystem.Batteries, MacSystem.BatterySource, MacSystem.Drives,
        [
            (Strings.UpdatesTab, () => [Updates(MacSystem.Updates())]),
            (Strings.MacDisk, () => [Disk(MacSystem.DiskStatus())]),
            (Strings.MacBackup, () => [Backup(MacSystem.Backups())]),
            (Strings.MacIntegrity, () => [Protection(Strings.MacIntegrity, MacSystem.Integrity(), CheckState.Warning, Strings.MacIntegrityOff, "csrutil status")]),
            ("Gatekeeper", () => [Protection("Gatekeeper", MacSystem.Gatekeeper(), CheckState.Warning, Strings.MacGatekeeperOff, "spctl --status")]),
            ("FileVault", () => [Protection("FileVault", MacSystem.FileVault(), CheckState.Advice, Strings.MacFileVaultOff, "fdesetup status")]),
        ],
        MacEvents.CrashSource, (Icons.Clock, Strings.TimelineTab),
        OpenUpdates: () => Process.Start(new ProcessStartInfo("x-apple.systempreferences:com.apple.Software-Update-Settings.extension") { UseShellExecute = true })?.Dispose());

    internal static Check Updates(List<string> waiting) => waiting.Count == 0
        ? new(CheckState.Ok, Strings.MacUpdatesNone, Strings.MacUpdatesProof, Destination.WindowsUpdate)
        : new(CheckState.Advice, CareText.Format(Strings.MacUpdates, waiting.Count), string.Join(", ", waiting) + "\n" + Strings.MacUpdatesProof, Destination.WindowsUpdate);

    internal static Check Disk(string? status) => status switch
    {
        "Verified" => new(CheckState.Ok, Strings.MacDiskOk, Strings.MacDiskProof),
        "Failing" => new(CheckState.Important, Strings.MacDiskFailing, Strings.WearBackup + "\n" + Strings.MacDiskProof),
        _ => new(CheckState.Unavailable, Strings.MacDisk, Strings.MacDiskUnknown + "\n" + Strings.MacDiskProof),
    };

    internal static Check Backup(int count) => count > 0
        ? new(CheckState.Ok, Strings.MacBackupOk, Strings.MacBackupOkProof)
        : new(CheckState.Advice, Strings.MacBackupNone, Strings.MacBackupNoneProof);

    internal static Check Protection(string name, bool? on, CheckState off, string advice, string tool)
    {
        var source = CareText.Format(Strings.WearSourceLine, tool);
        return on switch
        {
            true => new(CheckState.Ok, CareText.Format(Strings.MacOn, name), source),
            false => new(off, CareText.Format(Strings.MacOff, name), advice + "\n" + source),
            null => new(CheckState.Unavailable, name, source),
        };
    }
}
