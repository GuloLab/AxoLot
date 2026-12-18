using System.Globalization;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Disques, batteries, services et fin de support, pour l'accueil. Lecture seule, sans droits admin.</summary>
/// <param name="root">« / », ou une copie factice pour les tests.</param>
public sealed class LinuxSystem(string root = "/")
{
    /// <summary>https://docs.kernel.org/power/power_supply_class.html</summary>
    public const string BatterySource = "kernel.org, power_supply (energy_full, energy_full_design)";

    private string At(string path) => Path.Combine(root, path);
    private string? Text(string path) => File.Exists(At(path)) ? File.ReadAllText(At(path)).Trim() : null;

    /// <summary>Vrais disques montés en écriture : ni clé USB, ni image, ni partition d'amorçage du micrologiciel.</summary>
    public List<string> Mounts() => [.. (Text("proc/mounts") ?? "").Split('\n').Select(l => l.Split(' '))
        .Where(f => f.Length > 3 && (f[0].StartsWith("/dev/", StringComparison.Ordinal) && !f[0].StartsWith("/dev/loop", StringComparison.Ordinal) || f[2] == "zfs")
            && f[3].Split(',').Contains("rw") && f[1] is not ("/boot/efi" or "/efi")
            && !f[1].StartsWith("/media/", StringComparison.Ordinal) && !f[1].StartsWith("/run/", StringComparison.Ordinal))
        // Un même disque peut être monté à plusieurs endroits (btrfs, conteneurs) : le chemin le plus court est le principal.
        .OrderBy(f => f[1].Length).DistinctBy(f => f[0]).Select(f => f[1].Replace("\\040", " ", StringComparison.Ordinal))];

    public static IEnumerable<DriveInfo> Drives() => new LinuxSystem().Mounts().Select(m => new DriveInfo(m)).Where(d => d.IsReady && d.TotalSize > 0);

    /// <summary>Capacités en µWh, ou en µAh à multiplier par la tension prévue. Une valeur absente écarte la batterie : rien n'est estimé.</summary>
    public List<BatteryHealth> Batteries()
    {
        var folder = At("sys/class/power_supply");
        if (!Directory.Exists(folder)) return [];
        return [.. Directory.EnumerateDirectories(folder).Select(d => Path.GetRelativePath(root, d)).Order(StringComparer.Ordinal)
            .Where(d => Text(d + "/type") == "Battery" && Text(d + "/scope") != "Device").Select(Battery).Where(b => b.Design > 0 && b.Full > 0)];
    }

    private BatteryHealth Battery(string folder)
    {
        long Number(string file) => long.TryParse(Text($"{folder}/{file}"), CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;
        var (full, design) = (Number("energy_full") / 1000, Number("energy_full_design") / 1000);
        if (design == 0)
        {
            double volts = Number("voltage_min_design");
            (full, design) = ((long)(Number("charge_full") * volts / 1e9), (long)(Number("charge_full_design") * volts / 1e9));
        }
        var name = $"{Text(folder + "/manufacturer")} {Text(folder + "/model_name")}".Trim();
        return new(name.Length > 0 ? name : Path.GetFileName(folder), design, full, Number("cycle_count") is > 0 and var cycles ? (int)cycles : null, []);
    }

    /// <summary>Nom de la version, fin des mises à jour de sécurité ou null si la distribution ne la donne pas, et fichier lu.</summary>
    public (string Name, DateOnly? End, string Source) Support()
    {
        var release = (Text("etc/os-release") ?? Text("usr/lib/os-release") ?? "").Split('\n').Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
            .DistinctBy(p => p[0]).ToDictionary(p => p[0], p => p[1].Trim('"', '\''));
        var name = release.GetValueOrDefault("PRETTY_NAME") ?? "Linux";
        if (Day(release.GetValueOrDefault("SUPPORT_END")) is { } end) return (name, end, "/etc/os-release, SUPPORT_END");
        // Debian et Ubuntu : calendrier tenu par la distribution, dans son paquet distro-info-data.
        if (release.GetValueOrDefault("ID") is ("debian" or "ubuntu") and var id && Text($"usr/share/distro-info/{id}.csv") is { } csv)
        {
            var rows = csv.Split('\n').Select(l => l.Trim().Split(',')).ToList();
            var (series, eol) = (Array.IndexOf(rows[0], "series"), Array.IndexOf(rows[0], "eol"));
            if (series >= 0 && eol >= 0 && rows.Find(r => r.Length > Math.Max(series, eol) && r[series] == release.GetValueOrDefault("VERSION_CODENAME")) is { } row && Day(row[eol]) is { } day)
                return (name, day, $"/usr/share/distro-info/{id}.csv");
        }
        return (name, null, "");

        static DateOnly? Day(string? text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }

    /// <summary>Services du système en échec. https://www.freedesktop.org/software/systemd/man/latest/systemctl.html</summary>
    public static List<string> FailedServices()
    {
        var (code, output, errors) = LinuxTool.Run("/usr/bin/systemctl", ["list-units", "--failed", "--plain", "--no-legend", "--no-pager"]);
        return code == 0 ? [.. output.Split('\n').Select(l => l.Trim().Split(' ')[0]).Where(n => n.Length > 0)] : throw LinuxTool.Failed("systemctl", code, errors);
    }
}
