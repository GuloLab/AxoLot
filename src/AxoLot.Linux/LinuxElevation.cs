using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using AxoLot.Core;

namespace AxoLot.Linux;

/// <summary>
/// Côté root : lancé par pkexec, qui vide l'environnement, il ne lit que des commandes typées sur son entrée standard.
/// Ce canal n'appartient qu'à la fenêtre qui l'a lancé, et se ferme avec elle.
/// </summary>
public static class LinuxElevatedServer
{
    internal const string Flag = "--elevated";
    private static int _busy;

    /// <summary>À appeler en tout premier dans Main. Renvoie false pour un lancement normal.</summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 1;
        if (args.Length == 0 || args[0] != Flag) return false;
        if (args is not [_, "fr" or "en"] || !Environment.IsPrivilegedProcess) return true;
        Language.Use(args[1]);
        LinuxTool.LimitOpenFiles();
        _ = prctl(1, 0); // pkexec demande à mourir avec son parent : fermer la fenêtre couperait une installation
        _ = setsid(); // hors du terminal : Ctrl+C dans celui-ci n'atteint pas apt
        _ = umask(0x12); // 022 : journal et rapports lisibles par la fenêtre, modifiables par root seul
        using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Refuse);
        using var hup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Refuse);
        try { RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), LinuxSafety.CreateAdminEngine).GetAwaiter().GetResult(); }
        catch (IOException) { } // fenêtre fermée pendant l'action : celle-ci est finie et journalisée
        exitCode = 0;
        return true;

        static void Refuse(PosixSignalContext context) => context.Cancel = Volatile.Read(ref _busy) > 0;
    }

    internal static async Task RunAsync(Stream input, Stream output, Func<SafetyEngine> createEngine)
    {
        await ElevatedProtocol.WriteAsync(output, new ElevatedReply(null, null), CancellationToken.None); // prêt : l'autorisation est accordée
        await ElevatedLoop.RunAsync(input, output, createEngine, Read, () => new Working(), CancellationToken.None);
    }

    private static ElevatedReply? Read(ElevatedCommand command)
    {
        if (command is ReportsCommand) throw new InvalidDataException();
        if (command is JournalCommand journal) return new(null, null, Reports: [.. LinuxEvents.Journal(journal.Since)]);
        if (command is SsdsCommand) return new(null, null, Ssds: [.. LinuxSsd.Read()]);
        if (command is not SearchPackagesCommand) return null;
        var packages = PackageManager.Search(out var warning);
        return new(null, null, Packages: [.. packages], Warning: warning);
    }

    private sealed class Working : IDisposable
    {
        public Working() => Interlocked.Increment(ref _busy);
        public void Dispose() => Interlocked.Decrement(ref _busy);
    }

    [DllImport("libc")]
    private static extern int prctl(int option, nuint argument);

    [DllImport("libc")]
    private static extern int setsid();

    [DllImport("libc")]
    private static extern uint umask(uint mask);
}

/// <summary>Côté interface : une demande au lancement par la fenêtre de mot de passe du bureau, puis un processus root gardé jusqu'à la fermeture.</summary>
public static class LinuxElevatedClient
{
    private const string Pkexec = "/usr/bin/pkexec";
    private static readonly SemaphoreSlim Sending = new(1);
    private static Process? _server;

    /// <summary>
    /// À appeler dans Main, avant d'ouvrir la fenêtre. Le fil qui lance pkexec doit durer autant que l'application : pkexec s'arrête avec lui.
    /// Lève SafetyException si l'autorisation est refusée. https://www.freedesktop.org/software/polkit/docs/latest/pkexec.1.html
    /// </summary>
    public static void Authorize()
    {
        if (Environment.IsPrivilegedProcess) throw new SafetyException(Messages.RootWindow);
        if (!File.Exists(Pkexec)) throw new SafetyException(Messages.PkexecMissing);
        LinuxTool.LimitOpenFiles();
        var server = Process.Start(new ProcessStartInfo(Pkexec, [Environment.ProcessPath!, LinuxElevatedServer.Flag, Language.Current]) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        try { ElevatedProtocol.ReadAsync<ElevatedReply>(server.StandardOutput.BaseStream, CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException)
        {
            server.WaitForExit();
            // 126 : fenêtre de mot de passe fermée. 127 : refus, ou aucune fenêtre de mot de passe dans cette session.
            throw new SafetyException(server.ExitCode == 126 ? Messages.AdminRefusedNothing : string.Format(Messages.PkexecFailed, server.ExitCode));
        }
        _server = server;
    }

    public static Task<IReadOnlyList<JournalEntry>> ExecuteAsync(Plan plan, IProgress<ActionProgress>? progress = null) => SendAsync(new ExecuteCommand(
        [.. plan.Items.Where(i => i.Snapshot is not null).Select(i => new ElevatedAction(i.Request, i.Snapshot!.Before))]), plan.Items.Count(i => i.Snapshot is not null), progress);

    public static Task<IReadOnlyList<JournalEntry>> UndoAsync(IReadOnlyCollection<string> ids) => SendAsync(new UndoCommand([.. ids]), ids.Count);

    public static Task<IReadOnlyList<JournalEntry>> PurgeAsync(IReadOnlyCollection<string> ids) => SendAsync(new PurgeCommand([.. ids]), ids.Count);

    /// <summary>N'installe rien, donc permis en mode simulation.</summary>
    public static async Task<(IReadOnlyList<PackageUpdate> Packages, string? Warning)> SearchPackagesAsync()
    {
        var reply = await CommandAsync(new SearchPackagesCommand());
        return (reply.Packages ?? throw new SafetyException(Messages.ReplyInvalid), reply.Warning);
    }

    /// <summary>null si le processus admin est occupé ou absent : la chronologie n'attend pas la fin d'une installation.</summary>
    public static async Task<IReadOnlyList<PcEvent>?> ReadJournalAsync(DateTimeOffset since) => (await TryReadAsync(new JournalCommand(since)))?.Reports;

    /// <summary>Liste vide si le processus admin est occupé, absent ou en échec : la batterie et le reste s'affichent quand même.</summary>
    public static List<SsdHealth> Ssds()
    {
        try { return [.. TryReadAsync(new SsdsCommand()).GetAwaiter().GetResult()?.Ssds ?? []]; }
        catch (SafetyException) { return []; }
    }

    /// <summary>Dix secondes suffisent pour laisser finir une autre lecture, pas pour attendre une installation.</summary>
    private static async Task<ElevatedReply?> TryReadAsync(ElevatedCommand command)
    {
        if (_server is not { HasExited: false } || !await Sending.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false)) return null;
        try { return await SendOneAsync(command, null).ConfigureAwait(false); }
        finally { Sending.Release(); }
    }

    private static async Task<IReadOnlyList<JournalEntry>> SendAsync(ElevatedCommand command, int count, IProgress<ActionProgress>? progress = null)
    {
        if (LinuxSafety.Simulation) throw new SafetyException(SafetyEngine.SimulationNotice(count));
        return (await CommandAsync(command, progress)).Entries ?? throw new SafetyException(Messages.ReplyInvalid);
    }

    /// <summary>Une commande à la fois : la suivante attend.</summary>
    private static async Task<ElevatedReply> CommandAsync(ElevatedCommand command, IProgress<ActionProgress>? progress = null)
    {
        await Sending.WaitAsync();
        try { return await SendOneAsync(command, progress); }
        finally { Sending.Release(); }
    }

    private static Task<ElevatedReply> SendOneAsync(ElevatedCommand command, IProgress<ActionProgress>? progress) => _server is { HasExited: false } server
        ? ExchangeAsync(server.StandardOutput.BaseStream, server.StandardInput.BaseStream, command, progress) : throw new SafetyException(Messages.AdminGone);

    internal static async Task<ElevatedReply> ExchangeAsync(Stream input, Stream output, ElevatedCommand command, IProgress<ActionProgress>? progress = null)
    {
        try
        {
            await ElevatedProtocol.WriteAsync(output, command, CancellationToken.None);
            ElevatedReply reply;
            while ((reply = await ElevatedProtocol.ReadAsync<ElevatedReply>(input, CancellationToken.None)).Progress is { } step) progress?.Report(step);
            return reply.Error is null ? reply : throw new SafetyException(reply.Error);
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException) { throw new SafetyException(Messages.AdminStopped); }
    }
}
