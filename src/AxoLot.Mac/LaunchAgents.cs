using System.Diagnostics;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Mac;

/// <summary>
/// Programmes que launchd prend en charge à l'ouverture de session, hors ceux d'Apple. Leur fichier n'est jamais touché : launchd garde à part
/// la liste de ceux qui sont désactivés pour ce compte. Sources : launchctl(1) et launchd.plist(5), et
/// https://developer.apple.com/library/archive/documentation/MacOSX/Conceptual/BPSystemStartup/Chapters/CreatingLaunchdJobs.html
/// </summary>
internal sealed partial class LaunchAgents(IReadOnlyList<string> folders, Func<string[], string> launchctl)
{
    public static LaunchAgents Current { get; } = new(
        [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/LaunchAgents"), "/Library/LaunchAgents"], Launchctl);

    /// <param name="Default">Activé tant que l'utilisateur n'a rien changé.</param>
    public sealed record Agent(string Label, bool Default, string[] Command);

    private static string Domain => $"gui/{MacFile.User()}";

    public List<StartupProgram> Read()
    {
        var states = States();
        var programs = new List<StartupProgram>();
        foreach (var path in folders.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.plist", new EnumerationOptions { IgnoreInaccessible = true })))
        {
            Agent agent;
            try { agent = Describe(path); }
            catch (Exception e) when (e is SafetyException or IOException or UnauthorizedAccessException) { continue; } // illisible : rien à régler
            var file = agent.Command.FirstOrDefault();
            programs.Add(new(agent.Label, string.Join(' ', agent.Command), file, File.Exists(file),
                file?.Split('/').FirstOrDefault(p => p.EndsWith(".app", StringComparison.Ordinal))?[..^4],
                SignatureState.NotApplicable, states.GetValueOrDefault(agent.Label, agent.Default), Admin: false, path));
        }
        return [.. programs.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static ActionRequest Toggle(StartupProgram program, string description, string source) =>
        new(ActionKind.SetAutostart, program.StateTarget, program.Enabled ? "off" : "on", description, Risk.Low, source);

    public bool Holds(string path) => folders.Contains(Path.GetDirectoryName(path)) && path.EndsWith(".plist", StringComparison.Ordinal);

    public static Agent Describe(string path)
    {
        if (new FileInfo(path) is { Exists: true, Length: > 1 << 20 }) throw new SafetyException(Messages.AutostartUnreadable);
        var plist = Native.ReadPlist(File.ReadAllBytes(path));
        if (plist.Item("Label").Text() is not { } label || !LabelForm().IsMatch(label)) throw new SafetyException(Messages.AutostartUnreadable);
        var command = plist.Item("ProgramArguments")?.Elements("string").Select(a => a.Value).ToArray() ?? [];
        // « Program » est le fichier lancé ; le premier argument n'est alors qu'un nom.
        if (plist.Item("Program").Text() is { } program) command = [program, .. command.Skip(1)];
        return new(label, plist.Item("Disabled")?.Name.LocalName != "true", command);
    }

    /// <summary>Choix enregistrés par launchd pour ce compte. Un programme absent de la liste garde son réglage d'origine.</summary>
    public Dictionary<string, bool> States()
    {
        var output = launchctl(["print-disabled", Domain]);
        if (!output.Contains("disabled services", StringComparison.Ordinal)) throw new SafetyException(Messages.AutostartUnreadable);
        var states = new Dictionary<string, bool>();
        // « => true » voulait dire désactivé, dans l'ancien format.
        foreach (Match m in StateLine().Matches(output)) states[m.Groups[1].Value] = m.Groups[2].Value is "enabled" or "false";
        return states;
    }

    public void Set(string label, bool enabled)
    {
        if (!LabelForm().IsMatch(label)) throw new SafetyException(Messages.TargetForbidden);
        launchctl([enabled ? "enable" : "disable", $"{Domain}/{label}"]);
    }

    private static string Launchctl(string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("/bin/launchctl", arguments) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" })!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new SafetyException(string.Format(Messages.ToolFailed, "launchctl", process.ExitCode, errors.Result.Trim()));
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,199}\z")]
    private static partial Regex LabelForm();

    [GeneratedRegex(@"""([^""\n]+)"" => (enabled|disabled|true|false)")]
    private static partial Regex StateLine();
}

/// <summary>Argument : « on » ou « off ». État noté : identifiant, réglage d'origine et état réel.</summary>
internal sealed class LaunchAgentHandler(LaunchAgents agents) : IActionHandler
{
    public ActionKind Kind => ActionKind.SetAutostart;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        if (!agents.Holds(request.Target) || request.Argument is not ("on" or "off")) throw new SafetyException(Messages.TargetForbidden);
        var agent = LaunchAgents.Describe(request.Target);
        var enabled = agents.States().GetValueOrDefault(agent.Label, agent.Default);
        if (enabled == (request.Argument == "on")) throw new SafetyException(Messages.AlreadyDone);
        return new($"{agent.Label}|{agent.Default}|{enabled}", 0);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry)
    {
        if (Capture(entry.Request).Before != entry.Before) throw new SafetyException(Messages.TargetChanged);
        agents.Set(Label(entry), entry.Request.Argument == "on");
    }

    /// <summary>launchd ne sait pas oublier un choix : l'état d'avant est remis, sous la forme d'un choix explicite.</summary>
    public void Undo(JournalEntry entry) => agents.Set(Label(entry), entry.Request.Argument == "off");

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) =>
        agents.States().GetValueOrDefault(Label(entry), entry.Before.Split('|')[1] == bool.TrueString) == (entry.Request.Argument == "on") ? ActualState.After : ActualState.Before;

    private static string Label(JournalEntry entry) => entry.Before.Split('|')[0];
}
