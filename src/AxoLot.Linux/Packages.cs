using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Mises à jour par l'outil de la distribution, depuis les dépôts qu'elle a configurés : apt (Debian, Ubuntu…) ou dnf 5 (Fedora).</summary>
public static partial class PackageManager
{
    /// <summary>« apt », « dnf », ou null si aucun des deux n'est là.</summary>
    public static string? Current { get; } = File.Exists("/usr/bin/apt-get") ? "apt" : File.Exists("/usr/bin/dnf5") ? "dnf" : null;

    public static string Source => Current == "dnf" ? "https://dnf5.readthedocs.io/en/latest/commands/upgrade.8.html" : "https://manpages.debian.org/stable/apt/apt-get.8.en.html";

    /// <summary>Debian et Ubuntu déposent ce fichier quand une mise à jour attend un redémarrage.</summary>
    public static bool RestartNeeded => File.Exists("/run/reboot-required");

    /// <summary>Noyau, microcodes, pilotes graphiques : ils ne servent qu'après un redémarrage.</summary>
    public static bool IsDriver(string name) => Driver().IsMatch(name);

    /// <summary>Réservé au processus admin, car l'index des dépôts appartient à root. Accès réseau, sur demande seulement.</summary>
    /// <param name="warning">Dépôt injoignable : la liste peut alors être incomplète.</param>
    internal static List<PackageUpdate> Search(out string? warning)
    {
        if (Current is null) throw new SafetyException(Messages.PackagesUnsupported);
        if (Current == "dnf")
        {
            // Avec --json, dnf tait les dépôts facultatifs injoignables : l'index est donc relu à part.
            var index = LinuxTool.Run("/usr/bin/dnf5", ["makecache", "--refresh"]);
            if (index.Code != 0) throw LinuxTool.Failed("dnf", index.Code, index.Errors);
            warning = MissingRepositories(index.Errors);
            var (code, json, failed) = LinuxTool.Run("/usr/bin/dnf5", ["check-upgrade", "--json"]);
            if (code is not (0 or 100)) throw LinuxTool.Failed("dnf", code, failed); // 100 : des mises à jour existent
            var updates = ParseDnf(json);
            var installed = Installed(updates.Select(u => u.Id));
            return [.. updates.Where(u => installed.ContainsKey(u.Id)).Select(u => u with { Version = installed[u.Id][^1] })];
        }
        var refresh = LinuxTool.Run("/usr/bin/apt-get", ["update", "-q", "-o", "APT::Update::Error-Mode=any", "-o", "DPkg::Lock::Timeout=60"]);
        warning = refresh.Code == 0 ? null : LinuxTool.Useful(refresh.Errors);
        // Simulation : rien n'est installé. --with-new-pkgs comme « apt upgrade », sinon aucun nouveau noyau ne serait proposé.
        var plan = LinuxTool.Run("/usr/bin/apt-get", ["-s", "--with-new-pkgs", "upgrade"]);
        return plan.Code == 0 ? ParseApt(plan.Output) : throw LinuxTool.Failed("apt", plan.Code, plan.Errors);
    }

    /// <summary>« Inst nom [installée] (proposée dépôt [arch]) ». Sans crochets après le nom, c'est une dépendance nouvelle : elle suivra son paquet.</summary>
    internal static List<PackageUpdate> ParseApt(string output) => [.. AptLine().Matches(output)
        .Select(m => new PackageUpdate(m.Groups["name"].Value, m.Groups["name"].Value, m.Groups["old"].Value, m.Groups["new"].Value)).OrderBy(u => u.Name, StringComparer.Ordinal)];

    /// <summary>« nom   ???% | … » : dépôts que dnf n'a pas lus jusqu'au bout, ou null.</summary>
    internal static string? MissingRepositories(string errors) =>
        DnfRepository().Matches(errors).Select(m => m.Groups["name"].Value).Distinct().ToList() is { Count: > 0 } names ? string.Join('\n', names) : null;

    internal static List<PackageUpdate> ParseDnf(string json)
    {
        try { return ReadDnf(json); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { throw LinuxTool.Failed("dnf", 0, e.Message); }
    }

    private static List<PackageUpdate> ReadDnf(string json)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("upgrades", out var list)) return [];
        return [.. list.EnumerateArray().Select(p => new PackageUpdate(Text(p, "name"), $"{Text(p, "name")}.{Text(p, "arch")}", "", Epoch(Text(p, "evr"))))
            .DistinctBy(u => u.Id).OrderBy(u => u.Name, StringComparer.Ordinal)];

        static string Text(JsonElement package, string key) => package.GetProperty(key).GetString()!;
    }

    /// <summary>« 0: » est l'époque par défaut : dnf l'omet, rpm l'écrit.</summary>
    private static string Epoch(string version) => version.StartsWith("0:", StringComparison.Ordinal) ? version[2..] : version;

    /// <summary>Versions installées de chaque paquet : un noyau peut en avoir plusieurs. Lecture de la base locale, sans réseau.</summary>
    internal static Dictionary<string, List<string>> Installed(IEnumerable<string> ids)
    {
        var wanted = ids.ToHashSet();
        var result = new Dictionary<string, List<string>>();
        if (wanted.Count == 0) return result;
        var (_, output, _) = Current == "dnf"
            ? LinuxTool.Run("/usr/bin/rpm", ["-q", "--qf", @"%{NAME}.%{ARCH}\t%{EPOCHNUM}:%{VERSION}-%{RELEASE}\n", .. wanted])
            : LinuxTool.Run("/usr/bin/dpkg-query", ["-W", "-f", @"${Package}\t${Package}:${Architecture}\t${db:Status-Abbrev}\t${Version}\n", .. wanted]);
        foreach (var fields in output.Split('\n').Select(l => l.Split('\t')))
        {
            if (Current == "dnf" && fields.Length == 2) Add(fields[0], Epoch(fields[1]));
            // apt nomme « paquet » l'architecture du PC, et « paquet:i386 » les autres.
            else if (fields.Length == 4 && fields[2].StartsWith("ii", StringComparison.Ordinal)) Add(wanted.Contains(fields[1]) ? fields[1] : fields[0], fields[3]);
        }
        return result;

        void Add(string id, string version) => (result.TryGetValue(id, out var list) ? list : result[id] = []).Add(version);
    }

    [GeneratedRegex(@"^Inst (?<name>\S+) \[(?<old>[^\]\s]+)\] \((?<new>\S+) ", RegexOptions.Multiline)]
    private static partial Regex AptLine();

    [GeneratedRegex(@"^ (?<name>\S.*?)\s+(?!100%)(\?\?\?|\d{1,2})% \|", RegexOptions.Multiline)]
    private static partial Regex DnfRepository();

    [GeneratedRegex(@"^(linux-(image|generic|headers|modules|firmware|hwe|oem|lowlatency)|kernel(?!-s?rpm-macros)|nvidia|libnvidia|xserver-xorg-video|xorg-x11-drv|mesa|libgl1-mesa|libglx-mesa|akmod|intel-microcode|amd64-microcode|microcode_ctl|firmware-)|-(firmware|microcode)$")]
    private static partial Regex Driver();
}

/// <summary>
/// Met à jour les paquets montrés à l'utilisateur, dans la version montrée. Cible : « apt » ou « dnf ». Argument : « paquet=version » séparés par des espaces.
/// Un paquet absent, une version disparue ou une option glissée dans un nom sont refusés.
/// </summary>
internal sealed partial class LinuxUpgradeHandler(string data) : IActionHandler
{
    public ActionKind Kind => ActionKind.UpgradePackage;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        var wanted = Parse(request.Argument);
        if (request.Target != PackageManager.Current) throw new SafetyException(Messages.PackageInvalid);
        var installed = PackageManager.Installed(wanted.Select(w => w.Id));
        if (wanted.FirstOrDefault(w => !installed.ContainsKey(w.Id)).Id is { } absent) throw new SafetyException(string.Format(Messages.PackageForbidden, absent));
        if (wanted.All(w => installed[w.Id].Contains(w.Version))) throw new SafetyException(Messages.AlreadyDone);
        return new(Describe(wanted, installed), 0);
    }

    internal static List<(string Id, string Version)> Parse(string? argument)
    {
        var wanted = (argument ?? "").Split(' ').Select(p => p.Split('=', 2)).ToList();
        return wanted.All(p => p.Length == 2 && Name().IsMatch(p[0]) && Version().IsMatch(p[1])) ? [.. wanted.Select(p => (p[0], p[1]))]
            : throw new SafetyException(Messages.PackageInvalid);
    }

    private static string Describe(List<(string Id, string Version)> wanted, Dictionary<string, List<string>> installed) =>
        string.Join('\n', wanted.Select(w => $"{w.Id} {string.Join(',', installed.GetValueOrDefault(w.Id) ?? [])}"));

    public string Prepare(string id, ActionRequest request) => LinuxToolHandler.Report(data, id);

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> report)
    {
        var wanted = Parse(entry.Request.Argument);
        var progress = new PackageProgress(report);
        // apt : aucun paquet retiré, et les réglages modifiés par l'utilisateur sont gardés. dnf peut retirer un vieux noyau (installonly_limit) ou un paquet que son dépôt déclare remplacé : c'est annoncé.
        var (code, _, errors) = entry.Request.Target == "apt"
            ? LinuxTool.Run("/usr/bin/apt-get", ["install", "-y", "-q", "--only-upgrade", "--no-remove", "-o", "Dpkg::Options::=--force-confdef", "-o", "Dpkg::Options::=--force-confold",
                "-o", "APT::Status-Fd=1", "-o", "DPkg::Lock::Timeout=60", .. wanted.Select(w => $"{w.Id}={w.Version}")], entry.Backup, progress.Add)
            : LinuxTool.Run("/usr/bin/dnf5", ["-y", "upgrade", .. wanted.Select(w => Nevra(w.Id, w.Version))], entry.Backup, progress.Add);
        if (code != 0) throw LinuxTool.Failed(entry.Request.Target, code, errors);
    }

    /// <summary>« acl.x86_64 » et « 2.4.0-1 » donnent « acl-2.4.0-1.x86_64 ».</summary>
    internal static string Nevra(string id, string version)
    {
        var dot = id.LastIndexOf('.');
        return $"{id[..dot]}-{version}{id[dot..]}";
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.UpdateNoUndo);
    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var wanted = Parse(entry.Request.Argument);
        var installed = PackageManager.Installed(wanted.Select(w => w.Id));
        if (wanted.All(w => installed.GetValueOrDefault(w.Id)?.Contains(w.Version) == true)) return ActualState.After;
        return Describe(wanted, installed) == entry.Before ? ActualState.Before : ActualState.Unknown;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9+._:-]*\z")]
    private static partial Regex Name();

    /// <summary>Jamais de tiret final : apt y lit « retirer ce paquet ».</summary>
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.+~^:_-]*(?<!-)\z")]
    private static partial Regex Version();
}

/// <summary>
/// Avancement donné par l'outil. apt : « dlstatus:n:pourcentage: » puis « pmstatus:paquet:pourcentage: » (APT::Status-Fd).
/// dnf : « [ 3/10] », compté séparément pour les téléchargements et pour l'installation.
/// </summary>
internal sealed partial class PackageProgress(Action<ActionPhase, int?> report)
{
    private (ActionPhase, int) _last;
    private bool _installing;

    public void Add(string line)
    {
        if (line.StartsWith("Running transaction", StringComparison.Ordinal)) _installing = true;
        // dnf ne dit rien avant la fin du premier téléchargement : l'étape est connue, le pourcentage non.
        if (line.StartsWith("Total size of inbound packages", StringComparison.Ordinal)) report(ActionPhase.Downloading, null);
        var match = Step().Match(line);
        if (!match.Success) return;
        var now = match.Groups["percent"].Success
            ? (line[0] == 'd' ? ActionPhase.Downloading : ActionPhase.Installing, (int)double.Parse(match.Groups["percent"].Value, CultureInfo.InvariantCulture))
            : (_installing ? ActionPhase.Installing : ActionPhase.Downloading, 100 * Number("done") / Math.Max(1, Number("total")));
        if (now == _last) return;
        _last = now;
        report(now.Item1, Math.Clamp(now.Item2, 0, 100));

        int Number(string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"^(?:(?:dl|pm)status:[^:]*(?::[a-z0-9-]+)?:(?<percent>\d{1,3}\.\d+):|\[\s*(?<done>\d{1,6})/(?<total>\d{1,6})\] )")]
    private static partial Regex Step();
}
