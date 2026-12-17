using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxoKit.Core;

namespace AxoKit.Windows;

/// <summary>Commandes acceptées par le processus élevé. Toute autre forme est refusée.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(ExecuteCommand), "execute")]
[JsonDerivedType(typeof(UndoCommand), "undo")]
[JsonDerivedType(typeof(PurgeCommand), "purge")]
internal abstract record ElevatedCommand;

/// <param name="Before">État vu par l'utilisateur dans l'aperçu : s'il a changé, l'action est refusée.</param>
internal sealed record ElevatedAction(ActionRequest Request, string Before);

internal sealed record ExecuteCommand(ElevatedAction[] Actions) : ElevatedCommand;
internal sealed record UndoCommand(string[] Ids) : ElevatedCommand;
internal sealed record PurgeCommand(string[] Ids) : ElevatedCommand;

internal sealed record ElevatedReply(JournalEntry[]? Entries, string? Error);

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
        if (body.Length > MaxMessage) throw new SafetyException("Trop d'actions en une seule fois.");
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

/// <summary>Côté admin : une seule connexion, d'un seul processus, puis arrêt.</summary>
public static class ElevatedServer
{
    private const string Flag = "--elevated";

    /// <summary>À appeler en tout premier dans Main. Renvoie false pour un lancement normal.</summary>
    public static bool TryRun(string[] args, out int exitCode)
    {
        exitCode = 1;
        if (args.Length == 0 || args[0] != Flag) return false;
        try
        {
            if (args.Length != 4 || !Guid.TryParseExact(args[1], "N", out _) || !int.TryParse(args[2], out var pid)) return true;
            var user = new SecurityIdentifier(args[3]);
            if (!Environment.IsPrivilegedProcess) return true;

            // Garder ce processus ouvert empêche Windows de réattribuer son numéro à un autre.
            using var client = Process.GetProcessById(pid);
            _ = client.SafeHandle;
            if (!string.Equals(client.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return true;

            using var stop = new CancellationTokenSource();
            _ = client.WaitForExitAsync(stop.Token).ContinueWith(_ => stop.Cancel(), TaskScheduler.Default);
            ServeAsync(args[1], pid, user, WindowsSafety.CreateAdminEngine, stop.Token).GetAwaiter().GetResult();
            exitCode = 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Aucun détail affiché : l'interface signale l'arrêt du processus.
        }
        return true;
    }

    internal static string[] Arguments(string pipe) =>
        [Flag, pipe, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            WindowsIdentity.GetCurrent().User!.Value];

    internal static async Task ServeAsync(string pipe, int clientPid, SecurityIdentifier user,
        Func<SafetyEngine> createEngine, CancellationToken cancel)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new(user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        using var server = NamedPipeServerStreamAcl.Create(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, security);

        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            await server.WaitForConnectionAsync(timeout.Token);
        }
        if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out var actual) || actual != clientPid) return;

        SafetyEngine? engine = null;
        while (true)
        {
            ElevatedReply reply;
            try
            {
                var command = await ElevatedProtocol.ReadAsync<ElevatedCommand>(server, cancel);
                if (engine is null)
                {
                    engine = createEngine();
                    engine.Recover();
                }
                reply = new([.. Run(engine, command)], null);
            }
            catch (EndOfStreamException) { return; }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidDataException)
            {
                await ElevatedProtocol.WriteAsync(server, new ElevatedReply(null, "Commande refusée."), cancel);
                return; // un client qui sort du protocole n'a pas de deuxième chance
            }
            catch (Exception e) when (e is SafetyException or IOException or UnauthorizedAccessException or Win32Exception
                or Microsoft.Data.Sqlite.SqliteException)
            {
                reply = new(null, e.Message);
            }
            await ElevatedProtocol.WriteAsync(server, reply, cancel);
        }
    }

    private static IReadOnlyList<JournalEntry> Run(SafetyEngine engine, ElevatedCommand command)
    {
        switch (command)
        {
            case ExecuteCommand execute:
                var expected = execute.Actions.Select(a => a.Before).ToArray();
                return engine.Execute(engine.Preview(execute.Actions.Select(a => a.Request)).Expecting(expected).Confirm());
            case UndoCommand undo: return engine.Undo(undo.Ids);
            case PurgeCommand purge: return engine.Purge(purge.Ids);
            default: throw new InvalidDataException();
        }
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafeHandle pipe, out uint pid);
}

/// <summary>Côté interface : une demande UAC, une opération, puis arrêt du processus élevé.</summary>
public static class ElevatedClient
{
    public static Task<IReadOnlyList<JournalEntry>> ExecuteAsync(Plan plan) => SendAsync(new ExecuteCommand(
        [.. plan.Items.Where(i => i.Snapshot is not null).Select(i => new ElevatedAction(i.Request, i.Snapshot!.Before))]));

    public static Task<IReadOnlyList<JournalEntry>> UndoAsync(IEnumerable<string> ids) => SendAsync(new UndoCommand([.. ids]));

    public static Task<IReadOnlyList<JournalEntry>> PurgeAsync(IEnumerable<string> ids) => SendAsync(new PurgeCommand([.. ids]));

    private static async Task<IReadOnlyList<JournalEntry>> SendAsync(ElevatedCommand command)
    {
        var pipe = Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var argument in ElevatedServer.Arguments(pipe)) start.ArgumentList.Add(argument);

        Process process;
        try
        {
            process = await Task.Run(() => Process.Start(start)) ?? throw new SafetyException("Windows n'a pas lancé le processus administrateur.");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new SafetyException("Autorisation administrateur refusée. Rien n'a été modifié.");
        }
        using (process)
            return await ExchangeAsync(pipe, process.Id, command, CancellationToken.None);
    }

    internal static async Task<IReadOnlyList<JournalEntry>> ExchangeAsync(string pipe, int serverPid, ElevatedCommand command, CancellationToken cancel)
    {
        // Identification seule : le serveur ne peut pas agir au nom de l'utilisateur.
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        try
        {
            await client.ConnectAsync(TimeSpan.FromSeconds(20), cancel);
            if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out var actual) || actual != serverPid)
                throw new SafetyException("Le processus administrateur n'a pas pu être identifié.");
            await ElevatedProtocol.WriteAsync(client, command, cancel);
            var reply = await ElevatedProtocol.ReadAsync<ElevatedReply>(client, cancel);
            return reply.Entries ?? throw new SafetyException(reply.Error ?? "Réponse invalide.");
        }
        catch (Exception e) when (e is IOException or TimeoutException or JsonException)
        {
            throw new SafetyException("Le processus administrateur s'est arrêté. Consulte l'historique pour voir ce qui a été fait.");
        }
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafeHandle pipe, out uint pid);
}
