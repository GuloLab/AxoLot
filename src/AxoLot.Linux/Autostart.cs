using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>
/// Programmes lancés à l'ouverture de session. Le fichier du système n'est jamais touché : la norme demande une copie
/// portant « Hidden=true » dans le dossier de l'utilisateur. https://specifications.freedesktop.org/autostart-spec/latest/
/// </summary>
internal sealed class Autostart(string userFolder, IReadOnlyList<string> systemFolders)
{
    public static Autostart Current { get; } = new(Path.Combine(LinuxRules.Xdg("XDG_CONFIG_HOME", ".config"), "autostart"),
        [.. (Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS") is { Length: > 0 } list ? list : "/etc/xdg").Split(':')
            .Where(d => d.StartsWith('/')).Select(d => Path.Combine(d, "autostart"))]);

    public string UserFolder => userFolder;

    public List<StartupProgram> Read()
    {
        var names = new[] { userFolder }.Concat(systemFolders).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.desktop", new EnumerationOptions { IgnoreInaccessible = true })).Select(f => Path.GetFileName(f)!).Distinct();
        return [.. names.Select(Describe).OfType<StartupProgram>().OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <returns>null pour un composant interne du bureau, ou un programme qui ne concerne pas ce bureau.</returns>
    private StartupProgram? Describe(string name)
    {
        var target = Path.Combine(userFolder, name);
        var own = ReadText(target);
        var system = SystemText(name);
        if ((own ?? system) is not { } effective) return null;
        var entry = DesktopEntry.Parse(effective);
        // Une copie réduite à « Hidden=true » suffit à désactiver : le nom et la commande sont alors ceux du système.
        var details = entry.ContainsKey("Exec") || system is null ? entry : DesktopEntry.Parse(system);
        if (!details.TryGetValue("Exec", out var command) || command.Length == 0 || details.GetValueOrDefault("NoDisplay") == "true" || !ForThisDesktop(details)) return null;
        if (details.TryGetValue("TryExec", out var needed) && Find(needed) is null) return null;
        var program = DesktopEntry.Program(command);
        var file = program is null ? null : Find(program) ?? program;
        return new(DesktopEntry.Localized(details, "Name") is { Length: > 0 } title ? title : Path.GetFileNameWithoutExtension(name), command, file, File.Exists(file),
            DesktopEntry.Localized(details, "Comment"), SignatureState.NotApplicable, DesktopEntry.IsEnabled(entry), Admin: false, target);
    }

    public static ActionRequest Toggle(StartupProgram program, string description, string source) =>
        new(ActionKind.SetAutostart, program.StateTarget, program.Enabled ? "off" : "on", description, Risk.Low, source);

    internal string? SystemText(string name) => systemFolders.Select(d => ReadText(Path.Combine(d, name))).FirstOrDefault(t => t is not null);

    private static string? ReadText(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    private static bool ForThisDesktop(Dictionary<string, string> entry)
    {
        var desktops = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);
        bool Lists(string key) => entry.TryGetValue(key, out var list) && list.Split(';').Intersect(desktops).Any();
        return (!entry.ContainsKey("OnlyShowIn") || Lists("OnlyShowIn")) && !Lists("NotShowIn");
    }

    private static string? Find(string program) => program.StartsWith('/') ? File.Exists(program) ? program : null
        : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Where(d => d.StartsWith('/')).Select(d => Path.Combine(d, program)).FirstOrDefault(File.Exists);
}

/// <summary>Lecture et réglage d'un fichier .desktop. https://specifications.freedesktop.org/desktop-entry-spec/latest/</summary>
internal static partial class DesktopEntry
{
    private const string Header = "[Desktop Entry]", GnomeSwitch = "X-GNOME-Autostart-enabled";

    public static Dictionary<string, string> Parse(string text)
    {
        var keys = new Dictionary<string, string>();
        var inside = false;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith('[')) inside = line == Header;
            else if (inside && !line.StartsWith('#') && line.IndexOf('=') is > 0 and var i) keys.TryAdd(line[..i].TrimEnd(), line[(i + 1)..].TrimStart());
        }
        return keys;
    }

    public static bool IsEnabled(Dictionary<string, string> entry) => entry.GetValueOrDefault("Hidden") != "true" && entry.GetValueOrDefault(GnomeSwitch) != "false";

    public static string? Localized(Dictionary<string, string> entry, string key) => entry.GetValueOrDefault($"{key}[{Language.Current}]") ?? entry.GetValueOrDefault(key);

    /// <summary>Premier mot de la commande, avec ou sans guillemets, après un éventuel « env A=b ».</summary>
    public static string? Program(string command) =>
        Word().Matches(command).Select(m => m.Value.Trim('"')).SkipWhile((w, i) => (i == 0 && w is "env" or "/usr/bin/env") || w.Contains('=')).FirstOrDefault();

    /// <summary>Change seulement l'interrupteur : toutes les autres lignes sont gardées telles quelles.</summary>
    public static string Set(string text, bool enabled)
    {
        var lines = text.Split('\n').ToList();
        var start = lines.FindIndex(l => l.Trim() == Header);
        if (start < 0) throw new SafetyException(Messages.AutostartUnreadable);
        var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        int Line(string key) => lines.FindIndex(start, end - start, l => l.Split('=')[0].Trim() == key);
        if (enabled && Line(GnomeSwitch) is >= 0 and var gnome) lines[gnome] = GnomeSwitch + "=true";
        if (Line("Hidden") is >= 0 and var hidden) lines[hidden] = enabled ? "Hidden=false" : "Hidden=true";
        else if (!enabled) lines.Insert(start + 1, "Hidden=true");
        return string.Join('\n', lines);
    }

    [GeneratedRegex("\"[^\"]*\"|\\S+")]
    private static partial Regex Word();
}

/// <summary>Argument : « on » ou « off ». L'état d'avant, contenu compris, est dans le journal : il est remis à l'identique.</summary>
internal sealed class AutostartHandler(Autostart autostart) : IActionHandler
{
    private const string Absent = "absent", IsFile = "fichier:", IsLink = "lien:";

    public ActionKind Kind => ActionKind.SetAutostart;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        Check(request);
        var before = Read(request.Target);
        if (DesktopEntry.IsEnabled(DesktopEntry.Parse(Encoding.UTF8.GetString(Content(request.Target, before)))) == (request.Argument == "on"))
            throw new SafetyException(Messages.AlreadyDone);
        _ = Wanted(request, before);
        return new(before, 0);
    }

    /// <summary>Le contenu prévu est noté une fois pour toutes : le fichier du système peut changer ou disparaître ensuite.</summary>
    public string? Prepare(string id, ActionRequest request) => Wanted(request, Read(request.Target));

    public void Execute(JournalEntry entry)
    {
        Check(entry.Request);
        if (Read(entry.Request.Target) != entry.Before) throw new SafetyException(Messages.TargetChanged);
        Directory.CreateDirectory(autostart.UserFolder);
        Write(entry.Request.Target, entry.Backup!);
    }

    public void Undo(JournalEntry entry)
    {
        Check(entry.Request);
        if (Inspect(entry) != ActualState.After) throw new SafetyException(Messages.ValueChanged);
        if (entry.Before == Absent) File.Delete(entry.Request.Target);
        else Write(entry.Request.Target, entry.Before);
    }

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var now = Read(entry.Request.Target);
        return now == entry.Before ? ActualState.Before : now == entry.Backup ? ActualState.After : ActualState.Unknown;
    }

    private void Check(ActionRequest request)
    {
        var name = Path.GetFileName(request.Target);
        if (request.Target != Path.Combine(autostart.UserFolder, name) || !name.EndsWith(".desktop", StringComparison.Ordinal) || request.Argument is not ("on" or "off"))
            throw new SafetyException(Messages.TargetForbidden);
    }

    private static string Read(string path)
    {
        var info = new FileInfo(path);
        if (info.LinkTarget is { } target) return IsLink + target;
        if (!info.Exists) return Absent;
        return info.Length > 1 << 20 ? throw new SafetyException(Messages.AutostartUnreadable)
            : $"{IsFile}{(int)File.GetUnixFileMode(path)}:{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }

    /// <summary>Contenu que lit le bureau : celui de l'utilisateur, sinon celui du système.</summary>
    private byte[] Content(string path, string state)
    {
        if (state.StartsWith(IsFile, StringComparison.Ordinal)) return Convert.FromBase64String(state.Split(':')[2]);
        if (state.StartsWith(IsLink, StringComparison.Ordinal)) return File.ReadAllBytes(Path.Combine(autostart.UserFolder, state[IsLink.Length..]));
        return Encoding.UTF8.GetBytes(autostart.SystemText(Path.GetFileName(path)) ?? throw new SafetyException(string.Format(Messages.PathMissing, path)));
    }

    private string Wanted(ActionRequest request, string before)
    {
        var mode = before.StartsWith(IsFile, StringComparison.Ordinal) ? before.Split(':')[1] : "420"; // 0644
        var text = DesktopEntry.Set(Encoding.UTF8.GetString(Content(request.Target, before)), request.Argument == "on");
        return $"{IsFile}{mode}:{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}";
    }

    /// <summary>Écrit à côté puis renomme : une coupure laisse l'ancien fichier ou le nouveau, jamais un morceau.</summary>
    private static void Write(string path, string state)
    {
        var temporary = path + ".axolot";
        File.Delete(temporary);
        if (state.StartsWith(IsLink, StringComparison.Ordinal)) File.CreateSymbolicLink(temporary, state[IsLink.Length..]);
        else
        {
            var parts = state.Split(':');
            File.WriteAllBytes(temporary, Convert.FromBase64String(parts[2]));
            File.SetUnixFileMode(temporary, (UnixFileMode)int.Parse(parts[1], CultureInfo.InvariantCulture));
        }
        File.Move(temporary, path, overwrite: true);
    }
}
