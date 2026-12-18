using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>Lance un outil du système par son chemin complet, sans interpréteur de commandes.</summary>
internal static class LinuxTool
{
    /// <summary>
    /// .NET relève à son maximum le nombre de fichiers ouverts permis, et chaque programme lancé en hérite. Or pkexec et apt
    /// ferment un par un tous les numéros possibles : avec deux milliards, ils ne démarrent plus. Retour à la valeur habituelle.
    /// </summary>
    public static void LimitOpenFiles()
    {
        if (getrlimit(7, out var limit) != 0 || limit.Current <= 1024) return; // RLIMIT_NOFILE
        limit.Current = 1024;
        _ = setrlimit(7, in limit);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Limit { public ulong Current, Maximum; }

    [DllImport("libc")]
    private static extern int getrlimit(int resource, out Limit limit);

    [DllImport("libc")]
    private static extern int setrlimit(int resource, in Limit limit);

    /// <param name="log">Fichier qui reçoit toute la sortie, ou null.</param>
    /// <param name="line">Appelé pour chaque ligne, une à la fois.</param>
    public static (int Code, string Output, string Errors) Run(string program, IEnumerable<string> arguments, string? log = null, Action<string>? line = null)
    {
        if (!File.Exists(program)) throw new SafetyException(string.Format(Messages.PathMissing, program));
        var start = new ProcessStartInfo(program, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" };
        start.Environment["LC_ALL"] = "C"; // messages stables, quelle que soit la langue du PC
        start.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        start.Environment["NEEDRESTART_MODE"] = "l"; // Ubuntu : signaler les services à relancer, sans les relancer sous les pieds de l'utilisateur
        using var writer = log is null ? null : new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.Read, bufferSize: 0);
        using var process = Process.Start(start)!;
        process.StandardInput.Close(); // aucune question possible, et le canal de commandes d'AxoCare n'est pas lu à sa place
        var (gate, output, errors) = (new Lock(), new StringBuilder(), new StringBuilder());
        // dnf écrit son avancement sur la sortie d'erreur : les deux sont suivies en direct.
        var logging = writer is not null;
        var readers = Task.WhenAll(Task.Run(() => Read(process.StandardOutput, output)), Task.Run(() => Read(process.StandardError, errors)));
        // Pas d'arrêt forcé : interrompre une installation serait pire que l'attendre.
        process.WaitForExit();
        // Un programme laissé en arrière-plan par l'outil peut garder sa sortie ouverte : elle n'est pas attendue sans fin.
        readers.Wait(TimeSpan.FromSeconds(5));
        lock (gate)
        {
            logging = false;
            return (process.ExitCode, output.ToString(), errors.ToString());
        }

        void Read(StreamReader reader, StringBuilder text)
        {
            while (reader.ReadLine() is { } read)
                lock (gate)
                {
                    text.Append(read).Append('\n');
                    // Disque plein : le rapport s'arrête, jamais la lecture. Un outil que plus personne ne lit se bloquerait en pleine installation.
                    try { if (logging) writer!.Write(Encoding.UTF8.GetBytes(read + "\n")); }
                    catch (IOException) { logging = false; }
                    line?.Invoke(read);
                }
        }
    }

    public static SafetyException Failed(string tool, int code, string errors) => new(string.Format(Messages.ToolFailed, tool, code, Useful(errors)));

    /// <summary>Dernières lignes utiles : celles d'apt commencent par E: ou W:, et l'avancement de dnf par un crochet.</summary>
    public static string Useful(string errors)
    {
        var lines = errors.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '[').ToList();
        var marked = lines.Where(l => l.StartsWith("E:", StringComparison.Ordinal) || l.StartsWith("W:", StringComparison.Ordinal)).ToList();
        return string.Join('\n', (marked.Count > 0 ? marked : lines).TakeLast(4));
    }
}

/// <summary>Entretiens admin, en liste fermée : vider le cache des paquets et réduire les journaux. Chacun laisse un rapport.</summary>
internal sealed partial class LinuxToolHandler(string data) : IActionHandler
{
    public ActionKind Kind => ActionKind.RunTool;
    public Reversibility Reversibility => Reversibility.None;

    /// <summary>Ce que l'outil retirera. Lecture seule.</summary>
    internal static List<FoundFile> Files(string target, DateTime nowUtc) => target switch
    {
        LinuxTools.AptCache => In("/var/cache/apt/archives", "*.deb", recurse: false),
        LinuxTools.DnfCache => In("/var/cache/libdnf5", "*.rpm", recurse: true),
        LinuxTools.Journal => [.. In(LinuxTools.JournalFolder, "*.journal*", recurse: true).Where(f => IsOldArchive(Path.GetFileName(f.Path), nowUtc.AddDays(-LinuxTools.JournalDays)))],
        _ => throw new SafetyException(Messages.ToolForbidden),
    };

    /// <summary>
    /// journalctl lit la date de la première ligne, en microsecondes, dans le nom d'un journal archivé : « nom@identifiant-numéro-date.journal »,
    /// ou « nom@date-hasard.journal~ » après un arrêt brutal. Le journal en cours n'a pas de « @ » et n'est jamais touché.
    /// https://github.com/systemd/systemd/blob/main/src/libsystemd/sd-journal/journal-vacuum.c
    /// </summary>
    internal static bool IsOldArchive(string name, DateTime limitUtc)
    {
        var match = ArchiveDate().Match(name);
        return match.Success && long.Parse(match.Groups["date"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) is > 0 and var time
            && time < (limitUtc - DateTime.UnixEpoch).Ticks / 10;
    }

    [GeneratedRegex(@"@(?:[0-9a-f]{32}-[0-9a-f]{16}-(?<date>[0-9a-f]{16})\.journal|(?<date>[0-9a-f]{16})-[0-9a-f]{16}\.journal~)$")]
    private static partial Regex ArchiveDate();

    private static List<FoundFile> In(string folder, string pattern, bool recurse) => !Directory.Exists(folder) ? []
        : [.. new DirectoryInfo(folder).EnumerateFiles(pattern, new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(f => new FoundFile(f.FullName, f.Length))];

    public Snapshot Capture(ActionRequest request)
    {
        if (request.Argument is not null) throw new SafetyException(Messages.ToolForbidden);
        var files = Files(request.Target, DateTime.UtcNow);
        if (files.Count == 0) throw new SafetyException(Messages.AlreadyDone);
        var size = files.Sum(f => f.Size);
        return new($"{files.Count}|{size}", size);
    }

    public string Prepare(string id, ActionRequest request) => Report(data, id);

    internal static string Report(string data, string id)
    {
        var folder = Path.Combine(data, "reports");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, id + ".txt");
    }

    public void Execute(JournalEntry entry)
    {
        (string Program, string[] Arguments) tool = entry.Request.Target switch
        {
            LinuxTools.AptCache => ("/usr/bin/apt-get", ["clean"]),
            LinuxTools.DnfCache => ("/usr/bin/dnf5", ["clean", "packages"]),
            LinuxTools.Journal => ("/usr/bin/journalctl", [$"--vacuum-time={LinuxTools.JournalDays}d"]),
            _ => throw new SafetyException(Messages.ToolForbidden),
        };
        var (code, _, errors) = LinuxTool.Run(tool.Program, tool.Arguments, entry.Backup);
        if (code != 0) throw LinuxTool.Failed(Path.GetFileName(tool.Program), code, errors);
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.ToolNoUndo);
    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    /// <summary>La date limite est celle de l'action : des journaux vieillis depuis ne la font pas passer pour un échec.</summary>
    public ActualState Inspect(JournalEntry entry) => Files(entry.Request.Target, entry.CreatedAt.UtcDateTime).Count == 0 ? ActualState.After : ActualState.Before;
}

/// <summary>Entretiens proposés à l'interface.</summary>
public static class LinuxTools
{
    public const string AptCache = "apt-clean", DnfCache = "dnf-clean", Journal = "journal-vacuum";
    public const int JournalDays = 30;
    internal const string JournalFolder = "/var/log/journal";

    /// <param name="Source">Documentation officielle de la commande.</param>
    public sealed record Tool(string Target, int Files, long Size, string Source);

    /// <summary>Seulement ce qui existe sur ce PC. Lecture seule.</summary>
    public static List<Tool> Read()
    {
        (string Target, bool Present, string Source)[] known =
        [
            (AptCache, PackageManager.Current == "apt", "https://manpages.debian.org/stable/apt/apt-get.8.en.html"),
            (DnfCache, PackageManager.Current == "dnf", "https://dnf5.readthedocs.io/en/latest/commands/clean.8.html"),
            (Journal, Directory.Exists(JournalFolder), "https://www.freedesktop.org/software/systemd/man/latest/journalctl.html"),
        ];
        return [.. known.Where(t => t.Present).Select(t =>
        {
            var files = LinuxToolHandler.Files(t.Target, DateTime.UtcNow);
            return new Tool(t.Target, files.Count, files.Sum(f => f.Size), t.Source);
        })];
    }
}
