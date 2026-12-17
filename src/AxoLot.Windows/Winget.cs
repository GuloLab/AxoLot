using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <param name="Version">Version installée.</param>
public sealed record PackageUpdate(string Name, string Id, string Version, string Available);

/// <summary>Appels à winget, limités à sa source officielle : elle contrôle l'empreinte de chaque programme téléchargé.</summary>
public static partial class Winget
{
    public const string Source = "https://learn.microsoft.com/windows/package-manager/winget/upgrade";

    private const int NothingToUpdate = unchecked((int)0x8A15002B), NothingFound = unchecked((int)0x8A150014);

    /// <summary>Accès réseau : à n'appeler que sur demande de l'utilisateur.</summary>
    /// <param name="unreadable">Lignes dont l'identifiant est tronqué ou incompris : jamais devinées.</param>
    public static List<PackageUpdate> Updates(out int unreadable) =>
        Parse(Run(["upgrade"], NothingToUpdate, NothingFound), out unreadable);

    /// <summary>Version installée, ou null si le paquet est absent.</summary>
    internal static string? Installed(string id) =>
        InstalledVersion(Run(["list", "--id", id, "--exact"], NothingFound), id);

    internal static string? InstalledVersion(string output, string id) => Rows(output)
        .Select(line => Regex.Match(line, $@"\s{Regex.Escape(id)}\s+(?<version>(?:[<>] )?\S+)", RegexOptions.IgnoreCase))
        .FirstOrDefault(m => m.Success)?.Groups["version"].Value;

    internal static List<PackageUpdate> Parse(string output, out int unreadable)
    {
        unreadable = 0;
        var list = new List<PackageUpdate>();
        foreach (var line in Rows(output))
        {
            if (Row().Match(line) is { Success: true } m)
                list.Add(new(m.Groups["name"].Value.Trim(), m.Groups["id"].Value, m.Groups["version"].Value, m.Groups["available"].Value));
            else if (line.Contains('…')) unreadable++;
        }
        return list;
    }

    /// <summary>Lignes situées sous un en-tête souligné de tirets : le reste est du texte traduit, qui change selon la langue.</summary>
    private static IEnumerable<string> Rows(string output)
    {
        var inside = false;
        foreach (var line in output.Split('\n').Select(l => l.TrimEnd()))
        {
            if (line.Length > 10 && line.All(c => c == '-')) inside = true;
            else if (line.Length == 0) inside = false;
            else if (inside) yield return line;
        }
    }

    /// <summary>Les trois dernières colonnes ne contiennent pas d'espace, sauf « &lt; 1.2 » pour une version estimée.</summary>
    [GeneratedRegex(@"^(?<name>.+?)\s+(?<id>[A-Za-z0-9][\w+-]*(?:\.[\w+-]+)+)\s+(?<version>(?:[<>] )?\w*\d[\w.+-]*)\s+(?<available>\w*\d[\w.+-]*)$")]
    private static partial Regex Row();

    internal static string Run(string[] arguments, params int[] accepted)
    {
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        var start = new ProcessStartInfo(winget, [.. arguments, "--source", "winget", "--disable-interactivity", "--accept-source-agreements"])
        {
            CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
        };
        Process? process;
        try { process = Process.Start(start); }
        catch (Win32Exception)
        {
            throw new SafetyException("winget est introuvable. Installe « Programme d'installation d'application » depuis le Microsoft Store.");
        }
        using (process)
        {
            // Pas d'arrêt forcé : interrompre une installation serait pire que l'attendre.
            var output = process!.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0 && !accepted.Contains(process.ExitCode))
                throw new SafetyException($"winget a échoué (code 0x{process.ExitCode:X8}).");
            return output;
        }
    }
}

/// <summary>Met à jour un programme. L'ancienne version n'est pas conservée : irréversible.</summary>
internal sealed partial class UpgradeHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.UpgradePackage;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        if (!Id().IsMatch(request.Target) || request.Argument is null || !Version().IsMatch(request.Argument))
            throw new SafetyException("Paquet invalide.");
        return new(Winget.Installed(request.Target) ?? throw new SafetyException("Ce programme n'est plus installé."), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Winget.Run(
        ["upgrade", "--id", entry.Request.Target, "--exact", "--version", entry.Request.Argument!, "--silent", "--accept-package-agreements"]);

    public void Undo(JournalEntry entry) => throw new SafetyException("Une mise à jour ne s'annule pas.");

    public void Purge(JournalEntry entry) => throw new SafetyException("Rien à purger.");

    /// <summary>Certains programmes annoncent leur nouvelle version sous une autre forme : tout changement compte.</summary>
    public ActualState Inspect(JournalEntry entry) => Winget.Installed(entry.Request.Target) is not { } version ? ActualState.Unknown
        : version == entry.Before ? ActualState.Before : ActualState.After;

    [GeneratedRegex(@"^[A-Za-z0-9][\w+-]*(\.[\w+-]+)+$")]
    private static partial Regex Id();

    [GeneratedRegex(@"^\w[\w.+-]*$")]
    private static partial Regex Version();
}
