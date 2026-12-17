using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <param name="Key">« HKLM64|nom », « HKLM32|nom » ou « HKCU|nom » : clé de désinstallation de Windows.</param>
/// <param name="Size">Taille annoncée par le programme, ou 0.</param>
public sealed record InstalledProgram(string Key, string Name, string? Version, string? Publisher, long Size, DateOnly? Date, string? Folder, string Command)
{
    public const string Source = "https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key";
}

/// <summary>Programmes de bureau, comme dans les Paramètres de Windows. Les applications du Store n'y figurent pas.</summary>
public static partial class InstalledPrograms
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<InstalledProgram> Read()
    {
        var list = new List<InstalledProgram>();
        foreach (var place in new[] { "HKLM64", "HKLM32", "HKCU" })
        {
            using var root = Root(place);
            using var keys = root.OpenSubKey(Path);
            foreach (var name in keys?.GetSubKeyNames() ?? [])
                if (Find($"{place}|{name}") is { } program) list.Add(program);
        }
        return [.. list.DistinctBy(p => (p.Name, p.Version, p.Command)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    internal static InstalledProgram? Find(string key)
    {
        using var entry = OpenKey(key);
        var name = key[(key.IndexOf('|') + 1)..];
        if (entry is null) return null;
        string? Text(string value) => (entry.GetValue(value) as string)?.Trim() is { Length: > 0 } text ? text : null;
        // Mêmes exclusions que Windows : composants internes, correctifs et entrées sans commande.
        if (Text("DisplayName") is not { } title || entry.GetValue("SystemComponent") is 1 || Text("ParentKeyName") is not null) return null;
        var msi = entry.GetValue("WindowsInstaller") is 1 && Guid.TryParse(name, out _);
        if ((msi ? $"msiexec.exe /X{name}" : Text("UninstallString")) is not { } command) return null;
        DateOnly? date = DateOnly.TryParseExact(Text("InstallDate"), "yyyyMMdd", out var day) ? day : null;
        var size = entry.GetValue("EstimatedSize") is int kilobytes && kilobytes > 0 ? kilobytes * 1024L : 0;
        return new(key, title, Text("DisplayVersion"), Text("Publisher"), size, date, Text("InstallLocation")?.Trim('"').TrimEnd('\\'), command);
    }

    internal static RegistryKey? OpenKey(string key)
    {
        if (key.Split('|', 2) is not [var place, { Length: > 0 } name] || name.Contains('\\')) throw new SafetyException("Programme invalide.");
        using var root = Root(place);
        return root.OpenSubKey($@"{Path}\{name}");
    }

    /// <summary>Nom sans version, architecture ni parenthèses : « 7-Zip 24.08 (x64) » devient « 7-Zip ».</summary>
    internal static string ShortName(string name) => Suffix().Replace(name, "").Trim();

    [GeneratedRegex(@"\s*(\(.*|\bv?\d+(\.\d+)+.*|\bversion\b.*|\b(x64|x86|64-bit|32-bit)\b.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Suffix();

    private static RegistryKey Root(string place) => place switch
    {
        "HKLM64" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        "HKLM32" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32),
        "HKCU" => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
        _ => throw new SafetyException("Programme invalide."),
    };
}

/// <summary>Lance le désinstalleur fourni par l'éditeur, sans droits admin : il demande lui-même son autorisation.</summary>
internal sealed class UninstallHandler : IActionHandler
{
    /// <summary>Copies temporaires que NSIS et Inno Setup lancent avant de rendre la main.</summary>
    private static readonly string[] Helpers = ["Au_", "Un_A", "_iu14D2N.tmp", "Un"];

    public ActionKind Kind => ActionKind.UninstallProgram;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        var program = InstalledPrograms.Find(request.Target) ?? throw new SafetyException("Ce programme n'est plus installé.");
        if (program.Folder is { } folder && Environment.ProcessPath!.StartsWith(folder + '\\', StringComparison.OrdinalIgnoreCase))
            throw new SafetyException("Ce programme est en train de servir. Ferme-le, puis désinstalle-le depuis les Paramètres de Windows.");
        return new($"{program.Name} {program.Version}\n{program.Command}", program.Size);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry)
    {
        var program = InstalledPrograms.Find(entry.Request.Target) ?? throw new SafetyException("Ce programme n'est plus installé.");
        var (file, arguments) = Split(program.Command, File.Exists);
        if (file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)) file = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        if (!Path.IsPathFullyQualified(file) || !File.Exists(file)) throw new SafetyException($"Le désinstalleur est introuvable : {file}");
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) });
            process?.WaitForExit();
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { throw new SafetyException("Autorisation administrateur refusée."); }

        // Le désinstalleur peut finir dans une copie de lui-même : on l'attend, puis on laisse le registre se mettre à jour.
        for (var quiet = 0; quiet < 5 && InstalledPrograms.Find(entry.Request.Target) is not null; quiet = IsHelperRunning() ? 0 : quiet + 1)
            Thread.Sleep(1000);
        if (InstalledPrograms.Find(entry.Request.Target) is not null)
            throw new SafetyException("Le programme est toujours installé : désinstallation annulée ou inachevée.");
    }

    public void Undo(JournalEntry entry) => throw new SafetyException("Une désinstallation ne s'annule pas.");

    public void Purge(JournalEntry entry) => throw new SafetyException("Rien à purger.");

    public ActualState Inspect(JournalEntry entry) =>
        InstalledPrograms.Find(entry.Request.Target) is null ? ActualState.After : ActualState.Before;

    internal static (string File, string Arguments) Split(string command, Func<string, bool> exists)
    {
        var text = Environment.ExpandEnvironmentVariables(command).Trim();
        var file = StartupPrograms.Executable(text, exists) ?? throw new SafetyException($"Commande de désinstallation non comprise : {command}");
        var rest = text.StartsWith('"') ? file.Length + 2 : Math.Min(file.Length, text.Length);
        return (file, text[rest..].Trim());
    }

    private static bool IsHelperRunning() => Helpers.Any(name =>
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    });
}

public sealed record LeftoverFolder(string Path, List<FoundFile> Files);

/// <summary>Dossiers laissés dans le profil par un programme désinstallé. Le registre n'est pas fouillé.</summary>
public static class Leftovers
{
    /// <summary>Dossiers partagés par plusieurs programmes ou par Windows : jamais proposés en entier.</summary>
    private static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Packages", "Programs", "Temp", "Google", "Mozilla", "Adobe", "Apple", "Intel", "NVIDIA", "AMD", "Windows", "AxoLot", "AxoKit",
        "ConnectedDevicesPlatform", "Publishers", "VirtualStore", "Comms", "D3DSCache", "CrashDumps", "Common Files", "Package Cache",
    };

    private static string[] Bases => [.. new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData }
        .Select(f => NativeFile.Resolve(Environment.GetFolderPath(f)))];

    /// <summary>À appeler seulement quand le programme a disparu. Le nom doit correspondre exactement.</summary>
    public static List<LeftoverFolder> Find(InstalledProgram program, IEnumerable<InstalledProgram> stillInstalled) => Find(program, stillInstalled, Bases);

    internal static List<LeftoverFolder> Find(InstalledProgram program, IEnumerable<InstalledProgram> stillInstalled, string[] bases)
    {
        var names = Names(program);
        // Une autre édition du même programme utilise sans doute encore ces dossiers.
        names.ExceptWith(stillInstalled.Where(p => p.Key != program.Key).SelectMany(Names));
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        bool Matches(string folder) => names.Contains(Path.GetFileName(folder));
        bool IsPublisher(string folder) => program.Publisher?.StartsWith(Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase) == true;

        return [.. bases.SelectMany(b => Directory.EnumerateDirectories(b, "*", options))
            .SelectMany(d => Matches(d) ? [d] : IsPublisher(d) ? Directory.EnumerateDirectories(d, "*", options).Where(Matches) : [])
            .Where(d => IsAllowed(d, bases))
            .Select(d => new LeftoverFolder(d, CleaningScanner.Files(d)))];
    }

    internal static bool IsAllowed(string folder) => IsAllowed(folder, Bases);

    /// <summary>Un ou deux niveaux sous AppData, et jamais un dossier partagé.</summary>
    private static bool IsAllowed(string folder, string[] bases) => bases.Any(b =>
        folder.StartsWith(b + '\\', StringComparison.OrdinalIgnoreCase) && folder[(b.Length + 1)..].Split('\\') is { Length: 1 or 2 } parts
        && !Shared.Contains(parts[^1]) && parts.All(p => p.Length > 0 && p.AsSpan().IndexOfAny("*?:/") < 0 && p is not ("." or "..")));

    private static HashSet<string> Names(InstalledProgram program)
    {
        string?[] names = [InstalledPrograms.ShortName(program.Name), Path.GetFileName(program.Folder), program.Key[(program.Key.IndexOf('|') + 1)..]];
        return new(names.OfType<string>().Where(n => n.Length >= 3), StringComparer.OrdinalIgnoreCase);
    }
}
