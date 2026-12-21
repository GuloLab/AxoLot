using System.Diagnostics;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>AxoLot tel qu'installé sur ce PC.</summary>
public static class SelfUpdate
{
    private static readonly string Place = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AxoLot");

    /// <summary>Faux pour la version portable : seul l'installateur sait remplacer les programmes et les raccourcis.</summary>
    public static bool IsInstalled => Version() is not null && string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Place, StringComparison.OrdinalIgnoreCase);

    internal static string Folder(string data) => Path.Combine(data, "update");

    /// <summary>À l'ouverture : efface l'installateur d'une mise à jour terminée. Encore utilisé, il est laissé pour la fois suivante.</summary>
    public static void CleanUp() => CleanUp(WindowsSafety.UserData);

    internal static void CleanUp(string data)
    {
        try { if (Directory.Exists(Folder(data))) Directory.Delete(Folder(data), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <returns>Version des fichiers en place, ou null sans installation.</returns>
    internal static string? Version()
    {
        var program = Path.Combine(Place, "AxoLot.exe");
        return File.Exists(program) && File.Exists(Path.Combine(Place, "unins000.exe")) ? FileVersionInfo.GetVersionInfo(program).ProductVersion?.Split('+')[0] : null;
    }
}

/// <summary>Met AxoLot à jour avec l'installateur publié sur GitHub. Cible : la version.</summary>
/// <param name="installed">Version installée, ou null.</param>
internal sealed class SelfUpdateHandler(string data, Func<string?> installed) : IActionHandler
{
    private readonly string _folder = SelfUpdate.Folder(data);

    public ActionKind Kind => ActionKind.UpdateAxoLot;
    public Reversibility Reversibility => Reversibility.None;

    public Snapshot Capture(ActionRequest request)
    {
        if (!Releases.IsVersion(request.Target) || request.Argument is not null) throw new SafetyException(Messages.TargetForbidden);
        var current = installed() ?? throw new SafetyException(Messages.UpdatePortable);
        return Releases.Compare(request.Target, current) > 0 ? new(current, 0) : throw new SafetyException(Messages.AlreadyDone);
    }

    public string? Prepare(string id, ActionRequest request) => null;

    public void Execute(JournalEntry entry) => Execute(entry, (_, _) => { });

    public void Execute(JournalEntry entry, Action<ActionPhase, int?> report)
    {
        report(ActionPhase.Downloading, null);
        var installer = Releases.InstallerAsync(entry.Request.Target, $"AxoLot-{entry.Request.Target}-installation.exe").GetAwaiter().GetResult();
        SelfUpdate.CleanUp(data);
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "AxoLot-installation.exe");
        using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            Releases.DownloadAsync(installer, target, p => report(ActionPhase.Downloading, p)).GetAwaiter().GetResult();

        // Gardé ouvert du contrôle au lancement : personne ne peut remplacer le fichier entre les deux.
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Releases.Check(installer, file);
            report(ActionPhase.Installing, null);
            // L'installateur demande lui-même l'autorisation, ferme AxoLot, le remplace puis le rouvre sans droits.
            using var setup = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                ArgumentList = { "/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/LANG=" + Language.Current, "/reopen=" + Path.GetFileNameWithoutExtension(Environment.ProcessPath) },
            }) ?? throw new SafetyException(Messages.UpdateNotDone);
            setup.WaitForExit(); // en cas de succès, ce programme est fermé avant d'arriver ici
            if (setup.ExitCode != 0) throw new SafetyException(Messages.UpdateNotDone);
        }
        SelfUpdate.CleanUp(data);
    }

    public void Undo(JournalEntry entry) => throw new SafetyException(Messages.UpdateNoUndo);

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry) => installed() is not { } version ? ActualState.Unknown
        : Releases.Compare(version, entry.Request.Target) >= 0 ? ActualState.After : version == entry.Before ? ActualState.Before : ActualState.Unknown;
}
