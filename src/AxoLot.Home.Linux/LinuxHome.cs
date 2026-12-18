using AxoLot.Care;
using AxoLot.Linux;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Accueil sous Linux : historique des paquets, journal de systemd, services et fin de support.</summary>
public static class LinuxHome
{
    public static HomePlatform Platform { get; } = new(LinuxEvents.Read,
        Programs: () => [], // apt et dnf datent eux-mêmes leurs opérations
        AdminReports: null, // le processus admin lit déjà ce que le compte ne peut pas lire
        Driver: name => new(name, null, null, null),
        Ssds: () => [], // ponytail: le journal de santé NVMe demande une commande root au disque ; à ajouter quand un vrai SSD pourra servir d'essai
        new LinuxSystem().Batteries, LinuxSystem.BatterySource, LinuxSystem.Drives,
        [
            (Strings.CheckSystem, () => [Support(new LinuxSystem().Support(), DateOnly.FromDateTime(DateTime.Now))]),
            (Strings.CheckServices, () => [Services(LinuxSystem.FailedServices())]),
            (Strings.LinuxRestart, () => PackageManager.RestartNeeded ? [new(CheckState.Advice, Strings.LinuxRestart, Strings.LinuxRestartText)] : []),
        ],
        LinuxEvents.CrashSource, (Icons.Package, Strings.SpaceTab), () => AxoApp.Open(Strings.UpdatesTab));

    internal static Check Support((string Name, DateOnly? End, string Source) system, DateOnly today)
    {
        if (system.End is not { } end) return new(CheckState.Unavailable, Strings.CheckSystem, CareText.Format(Strings.CheckWindowsUnknown, system.Name));
        var proof = CareText.Format(Strings.CheckWindowsProof, system.Name, end.ToDateTime(default), system.Source);
        // Après cette date, certaines distributions offrent un support étendu (LTS, Ubuntu Pro) que rien n'annonce ici : le doute est écrit.
        return today > end ? new(CheckState.Warning, CareText.Format(Strings.CheckWindowsEnded, system.Name), proof + "\n" + Strings.CheckSystemExtended)
            : today.AddDays(60) > end ? new(CheckState.Advice, CareText.Format(Strings.CheckWindowsSoon, system.Name), proof)
            : new(CheckState.Ok, CareText.Format(Strings.CheckWindowsOk, system.Name), proof);
    }

    internal static Check Services(List<string> failed) => failed.Count == 0
        ? new(CheckState.Ok, Strings.CheckServicesOk, Strings.CheckServicesProof)
        : new(CheckState.Warning, CareText.Format(Strings.CheckServicesFailed, failed.Count), string.Join(", ", failed) + "\n" + Strings.CheckServicesProof);
}
