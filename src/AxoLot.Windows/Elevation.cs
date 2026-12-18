using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxoLot.Core;

namespace AxoLot.Windows;

/// <summary>Commandes acceptées par le processus élevé. Toute autre forme est refusée.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(ExecuteCommand), "execute")]
[JsonDerivedType(typeof(UndoCommand), "undo")]
[JsonDerivedType(typeof(PurgeCommand), "purge")]
[JsonDerivedType(typeof(ReportsCommand), "reports")]
internal abstract record ElevatedCommand;

/// <param name="Before">État vu par l'utilisateur dans l'aperçu : s'il a changé, l'action est refusée.</param>
internal sealed record ElevatedAction(ActionRequest Request, string Before);

internal sealed record ExecuteCommand(ElevatedAction[] Actions) : ElevatedCommand;
internal sealed record UndoCommand(string[] Ids) : ElevatedCommand;
internal sealed record PurgeCommand(string[] Ids) : ElevatedCommand;

/// <summary>Lecture seule et sans paramètre : rapports d'écran bleu et durées de démarrage.</summary>
internal sealed record ReportsCommand : ElevatedCommand;

internal sealed record ElevatedReply(JournalEntry[]? Entries, string? Error, PcEvent[]? Reports = null, ActionProgress? Progress = null);

/// <summary>
/// Envoie l'avancement sans jamais retenir l'action : si l'interface ne lit pas encore le message précédent, celui-ci est sauté.
/// </summary>
internal sealed class ProgressSender(Stream stream, CancellationToken cancel) : IProgress<ActionProgress>
{
    private Task _sending = Task.CompletedTask;

    public void Report(ActionProgress value)
    {
        if (_sending.IsCompletedSuccessfully) _sending = ElevatedProtocol.WriteAsync(stream, new ElevatedReply(null, null, Progress: value), cancel);
    }

    /// <summary>À attendre avant la réponse finale, pour ne pas mélanger deux messages. Lève IOException si l'interface est partie.</summary>
    public Task Completion => _sending;
}

/// <summary>Messages JSON précédés de leur longueur.</summary>
internal static class ElevatedProtocol
{
    private const int MaxMessage = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) },
    };

    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancel)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Options);
        if (body.Length > MaxMessage) throw new SafetyException(Messages.TooManyActions);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, cancel);
        await stream.WriteAsync(body, cancel);
        await stream.FlushAsync(cancel);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken cancel)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancel);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaxMessage) throw new InvalidDataException("Message invalide.");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancel);
        return JsonSerializer.Deserialize<T>(body, Options) ?? throw new InvalidDataException("Message vide.");
    }
}

/// <summary>Côté admin : sert un seul processus, une connexion à la fois par canal, jusqu'à la fermeture de ce processus.</summary>
public static class ElevatedServer
{
    internal const string ActionsFlag = "--elevated", SensorsFlag = "--sensors";

    /// <summary>À appeler en tout premier dans Main. Renvoie false pour un lancement normal.</summary>
    /// <param name="actions">Autorise les modifications. Faux pour AxoPulse, qui ne fait que lire.</param>
    /// <param name="sensors">Autorise la lecture des capteurs.</param>
    public static bool TryRun(string[] args, bool actions, bool sensors, out int exitCode)
    {
        exitCode = 1;
        if (args.Length == 0 || args[0] is not (ActionsFlag or SensorsFlag)) return false;
        if (!(args[0] == ActionsFlag ? actions : sensors)) return true;
        try
        {
            if (args is not [_, _, _, _, "fr" or "en"] || !Guid.TryParseExact(args[1], "N", out _) || !int.TryParse(args[2], out var pid)) return true;
            var user = new SecurityIdentifier(args[3]);
            if (!Environment.IsPrivilegedProcess) return true;
            Language.Use(args[4]);

            // Garder ce processus ouvert empêche Windows de réattribuer son numéro à un autre.
            using var client = Process.GetProcessById(pid);
            _ = client.SafeHandle;
            if (!string.Equals(ImageOf(client), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return true;

            using var stop = new CancellationTokenSource();
            _ = client.WaitForExitAsync(stop.Token).ContinueWith(_ => stop.Cancel(), TaskScheduler.Default);
            ClosingWindow.Start();
            var serve = args[0] == ActionsFlag
                ? ServeSessionAsync(args[1], pid, user, WindowsSafety.CreateAdminEngine, sensors, stop.Token)
                : ServeSensorSessionAsync(args[1], pid, user, stop.Token);
            serve.GetAwaiter().GetResult();
            exitCode = 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Aucun détail affiché : l'interface signale l'arrêt du processus.
        }
        return true;
    }

    /// <summary>Chemin donné par le noyau. Celui de MainModule vient de la mémoire du client, qui peut mentir.</summary>
    private static string ImageOf(Process process)
    {
        var size = 32768;
        var path = new char[size];
        return QueryFullProcessImageNameW(process.SafeHandle, 0, path, ref size) ? new(path, 0, size) : "";
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeHandle process, uint flags, [Out] char[] path, ref int size);

    internal static string[] Arguments(string flag, string pipe) =>
        [flag, pipe, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            WindowsIdentity.GetCurrent().User!.Value, Language.Current];

    internal static string SensorPipe(string pipe) => pipe + "-capteurs";

    /// <summary>Actions, et relevés en parallèle. Seules les actions sont attendues : une action commencée se termine toujours.</summary>
    internal static async Task ServeSessionAsync(string pipe, int clientPid, SecurityIdentifier user,
        Func<SafetyEngine> createEngine, bool sensors, CancellationToken cancel)
    {
        // ponytail: un seul processus pour les deux ; une bibliothèque de capteurs qui planterait en natif couperait aussi une action (le journal la reprend). Deux processus si cela arrive.
        if (sensors) _ = Task.Run(() => ServeSensorSessionAsync(pipe, clientPid, user, cancel), cancel);
        while (true)
        {
            try { if (!await ServeAsync(pipe, clientPid, user, createEngine, cancel)) return; }
            catch (IOException) { await Task.Delay(200, cancel); } // client parti avant sa réponse
        }
    }

    internal static async Task ServeSensorSessionAsync(string pipe, int clientPid, SecurityIdentifier user, CancellationToken cancel)
    {
        while (true)
        {
            try { await ServeSensorsAsync(SensorPipe(pipe), clientPid, user, cancel); }
            // Client parti, ou échec d'une bibliothèque tierce : le canal est rouvert pour la prochaine demande.
            catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { await Task.Delay(200, cancel); }
        }
    }

    /// <summary>Lecture seule : envoie les relevés et n'écoute aucune commande.</summary>
    internal static async Task ServeSensorsAsync(string pipe, int clientPid, SecurityIdentifier user, CancellationToken cancel)
    {
        using var server = await ListenAsync(pipe, clientPid, user, cancel);
        if (server is null) return;
        await foreach (var frame in SensorReader.ReadLocalAsync(cancel))
            await ElevatedProtocol.WriteAsync(server, frame, cancel);
    }

    /// <returns>null si le client n'est pas le processus attendu.</returns>
    private static async Task<NamedPipeServerStream?> ListenAsync(string pipe, int clientPid, SecurityIdentifier user, CancellationToken cancel)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new(user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        var server = NamedPipeServerStreamAcl.Create(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);

        try
        {
            await server.WaitForConnectionAsync(cancel); // annulé à la fermeture du client
            if (GetNamedPipeClientProcessId(server.SafePipeHandle, out var actual) && actual == clientPid) return server;
        }
        catch
        {
            server.Dispose();
            throw;
        }
        server.Dispose();
        return null;
    }

    /// <returns>Faux si le client est sorti du protocole : la session s'arrête.</returns>
    internal static async Task<bool> ServeAsync(string pipe, int clientPid, SecurityIdentifier user,
        Func<SafetyEngine> createEngine, CancellationToken cancel)
    {
        using var server = await ListenAsync(pipe, clientPid, user, cancel);
        if (server is null) return true;

        SafetyEngine? engine = null;
        while (true)
        {
            ElevatedReply reply;
            try
            {
                var command = await ElevatedProtocol.ReadAsync<ElevatedCommand>(server, cancel);
                if (command is ReportsCommand)
                {
                    await ElevatedProtocol.WriteAsync(server, new ElevatedReply(null, null, [.. CrashDumps.Read(), .. EventCollector.Boots()]), cancel);
                    continue;
                }
                using var busy = ClosingWindow.Busy();
                if (engine is null)
                {
                    engine = createEngine();
                    engine.Recover();
                }
                var progress = new ProgressSender(server, cancel);
                try { reply = new([.. Run(engine, command, progress)], null); }
                finally { await progress.Completion; }
            }
            catch (EndOfStreamException) { return true; }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidDataException)
            {
                await ElevatedProtocol.WriteAsync(server, new ElevatedReply(null, Messages.CommandRefused), cancel);
                return false; // un client qui sort du protocole n'a pas de deuxième chance
            }
            catch (Exception e) when (e is SafetyException or IOException or UnauthorizedAccessException or Win32Exception
                or Microsoft.Data.Sqlite.SqliteException)
            {
                reply = new(null, e.Message);
            }
            await ElevatedProtocol.WriteAsync(server, reply, cancel);
        }
    }

    private static IReadOnlyList<JournalEntry> Run(SafetyEngine engine, ElevatedCommand command, IProgress<ActionProgress> progress)
    {
        switch (command)
        {
            case ExecuteCommand execute:
                var expected = execute.Actions.Select(a => a.Before).ToArray();
                return engine.Execute(engine.Preview(execute.Actions.Select(a => a.Request)).Expecting(expected).Confirm(), steps: progress);
            case UndoCommand undo: return engine.Undo(undo.Ids);
            case PurgeCommand purge: return engine.Purge(purge.Ids);
            default: throw new InvalidDataException();
        }
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafeHandle pipe, out uint pid);
}

/// <summary>Côté interface : une demande UAC au lancement, puis un processus admin gardé jusqu'à la fermeture.</summary>
public static class ElevatedClient
{
    private static readonly SemaphoreSlim Opening = new(1), Sending = new(1);
    private static (string Pipe, int Pid)? _session;
    private static string _flag = ElevatedServer.ActionsFlag;

    /// <summary>À appeler avant d'ouvrir la fenêtre. Lève SafetyException si l'autorisation est refusée.</summary>
    /// <param name="actions">Faux pour AxoPulse : son processus admin ne sait que lire les capteurs.</param>
    public static void Authorize(bool actions)
    {
        _flag = actions ? ElevatedServer.ActionsFlag : ElevatedServer.SensorsFlag;
        OpenAsync().GetAwaiter().GetResult();
    }

    /// <summary>Session en cours. Si son processus s'est arrêté, Windows redemande l'autorisation.</summary>
    private static async Task<(string Pipe, int Pid)> OpenAsync()
    {
        await Opening.WaitAsync();
        try
        {
            if (_session is { } current && IsAlive(current.Pid)) return current;
            var pipe = Guid.NewGuid().ToString("N");
            using var process = await LaunchAsync(_flag, pipe);
            var opened = (pipe, process.Id);
            _session = opened;
            return opened;
        }
        finally { Opening.Release(); }
    }

    /// <summary>Sans ouvrir le processus : l'interface n'en a pas toujours le droit. Le canal vérifie ensuite le numéro de son serveur.</summary>
    private static bool IsAlive(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return true; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Une commande à la fois : la suivante attend, même derrière une réparation de plusieurs minutes.</summary>
    private static async Task<ElevatedReply> CommandAsync(ElevatedCommand command, IProgress<ActionProgress>? progress = null)
    {
        await Sending.WaitAsync();
        try
        {
            var (pipe, pid) = await OpenAsync();
            return await ReplyAsync(pipe, pid, command, CancellationToken.None, progress);
        }
        finally { Sending.Release(); }
    }

    public static Task<IReadOnlyList<JournalEntry>> ExecuteAsync(Plan plan, IProgress<ActionProgress>? progress = null) => SendAsync(new ExecuteCommand(
        [.. plan.Items.Where(i => i.Snapshot is not null).Select(i => new ElevatedAction(i.Request, i.Snapshot!.Before))]), plan.Items.Count(i => i.Snapshot is not null), progress);

    public static Task<IReadOnlyList<JournalEntry>> UndoAsync(IReadOnlyCollection<string> ids) => SendAsync(new UndoCommand([.. ids]), ids.Count);

    public static Task<IReadOnlyList<JournalEntry>> PurgeAsync(IReadOnlyCollection<string> ids) => SendAsync(new PurgeCommand([.. ids]), ids.Count);

    /// <summary>Ce que Windows ne montre qu'à un administrateur. Ne modifie rien, donc permis en mode simulation.</summary>
    public static async Task<IReadOnlyList<PcEvent>> ReadReportsAsync() =>
        (await CommandAsync(new ReportsCommand())).Reports ?? throw new SafetyException(Messages.ReplyInvalid);

    private static async Task<IReadOnlyList<JournalEntry>> SendAsync(ElevatedCommand command, int count, IProgress<ActionProgress>? progress = null)
    {
        if (WindowsSafety.Simulation) throw new SafetyException(SafetyEngine.SimulationNotice(count));
        return (await CommandAsync(command, progress)).Entries ?? throw new SafetyException(Messages.ReplyInvalid);
    }

    /// <summary>
    /// Windows élève AxoLotAdmin, un lanceur natif : .NET chargerait une bibliothèque nommée par certaines variables
    /// d'environnement (CORECLR_PROFILER, DOTNET_GCPath) avant la première ligne d'AxoLot. Le lanceur repart d'un
    /// environnement neuf, lance le processus admin, puis rend son numéro comme code de sortie.
    /// </summary>
    private static async Task<Process> LaunchAsync(string flag, string pipe)
    {
        var launcher = Path.Combine(AppContext.BaseDirectory, "AxoLotAdmin.exe");
        if (!File.Exists(launcher)) throw new SafetyException(Messages.AdminLauncherMissing);
        var start = new ProcessStartInfo(launcher) { UseShellExecute = true, Verb = "runas" };
        start.ArgumentList.Add(Path.GetFileNameWithoutExtension(Environment.ProcessPath!));
        foreach (var argument in ElevatedServer.Arguments(flag, pipe)) start.ArgumentList.Add(argument);

        int pid;
        try
        {
            using var started = await Task.Run(() => Process.Start(start)) ?? throw new SafetyException(Messages.AdminNotStarted);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await started.WaitForExitAsync(timeout.Token);
            pid = started.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new SafetyException(Messages.AdminRefusedNothing);
        }
        catch (Exception e) when (e is Win32Exception or OperationCanceledException)
        {
            throw new SafetyException(Messages.AdminNotStarted);
        }
        // Le canal vérifie ensuite que son serveur est bien ce processus.
        try { return pid > 0 ? Process.GetProcessById(pid) : throw new SafetyException(Messages.AdminNotStarted); }
        catch (ArgumentException) { throw new SafetyException(Messages.AdminNotStarted); }
    }

    /// <summary>Relevés complets, jusqu'à l'annulation.</summary>
    public static async IAsyncEnumerable<SensorFrame> ReadSensorsAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        var (pipe, pid) = await OpenAsync();
        await foreach (var frame in ReceiveSensorsAsync(ElevatedServer.SensorPipe(pipe), pid, cancel)) yield return frame;
    }

    internal static async IAsyncEnumerable<SensorFrame> ReceiveSensorsAsync(string pipe, int serverPid, [EnumeratorCancellation] CancellationToken cancel)
    {
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await ConnectAsync(client, serverPid, cancel);
        while (true)
        {
            SensorFrame frame;
            try { frame = await ElevatedProtocol.ReadAsync<SensorFrame>(client, cancel); }
            catch (Exception e) when (e is IOException or JsonException)
            {
                throw new SafetyException(Messages.SensorsStopped);
            }
            yield return frame;
        }
    }

    private static async Task ConnectAsync(NamedPipeClientStream client, int serverPid, CancellationToken cancel)
    {
        try { await client.ConnectAsync(TimeSpan.FromSeconds(20), cancel); }
        catch (Exception e) when (e is IOException or TimeoutException)
        {
            throw new SafetyException(Messages.AdminSilent);
        }
        if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out var actual) || actual != serverPid)
            throw new SafetyException(Messages.AdminUnknown);
    }

    internal static async Task<IReadOnlyList<JournalEntry>> ExchangeAsync(string pipe, int serverPid, ElevatedCommand command, CancellationToken cancel)
    {
        var reply = await ReplyAsync(pipe, serverPid, command, cancel);
        return reply.Entries ?? throw new SafetyException(Messages.ReplyInvalid);
    }

    /// <returns>Une réponse sans erreur.</returns>
    internal static async Task<ElevatedReply> ReplyAsync(string pipe, int serverPid, ElevatedCommand command, CancellationToken cancel, IProgress<ActionProgress>? progress = null)
    {
        // Identification seule : le serveur ne peut pas agir au nom de l'utilisateur.
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            await ConnectAsync(client, serverPid, cancel);
            await ElevatedProtocol.WriteAsync(client, command, cancel);
            ElevatedReply reply;
            while ((reply = await ElevatedProtocol.ReadAsync<ElevatedReply>(client, cancel)).Progress is { } step) progress?.Report(step);
            return reply.Error is null ? reply : throw new SafetyException(reply.Error);
        }
        catch (Exception e) when (e is IOException or TimeoutException or JsonException)
        {
            throw new SafetyException(Messages.AdminStopped);
        }
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafeHandle pipe, out uint pid);
}
