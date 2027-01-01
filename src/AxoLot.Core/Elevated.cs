using System.Buffers.Binary;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AxoLot.Core;

/// <summary>Commandes acceptées par le processus élevé. Toute autre forme est refusée.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(ExecuteCommand), "execute")]
[JsonDerivedType(typeof(UndoCommand), "undo")]
[JsonDerivedType(typeof(PurgeCommand), "purge")]
[JsonDerivedType(typeof(ReportsCommand), "reports")]
[JsonDerivedType(typeof(SearchPackagesCommand), "packages")]
[JsonDerivedType(typeof(JournalCommand), "journal")]
[JsonDerivedType(typeof(SsdsCommand), "ssds")]
[JsonDerivedType(typeof(SpaceCommand), "space")]
internal abstract record ElevatedCommand;

/// <param name="Before">État vu par l'utilisateur dans l'aperçu : s'il a changé, l'action est refusée.</param>
internal sealed record ElevatedAction(ActionRequest Request, string Before);

internal sealed record ExecuteCommand(ElevatedAction[] Actions) : ElevatedCommand;
internal sealed record UndoCommand(string[] Ids) : ElevatedCommand;
internal sealed record PurgeCommand(string[] Ids) : ElevatedCommand;

/// <summary>Lecture seule et sans paramètre : rapports d'écran bleu et durées de démarrage.</summary>
internal sealed record ReportsCommand : ElevatedCommand;

/// <summary>Linux : rafraîchit l'index des dépôts de la distribution, puis liste les mises à jour. N'installe rien.</summary>
internal sealed record SearchPackagesCommand : ElevatedCommand;

/// <summary>Linux : faits du journal du système depuis une date, pour un compte qui n'a pas le droit de le lire. Lecture seule.</summary>
internal sealed record JournalCommand(DateTimeOffset Since) : ElevatedCommand;

/// <summary>Linux : journal de santé des SSD NVMe, que le noyau réserve à root. Lecture seule et sans paramètre.</summary>
internal sealed record SsdsCommand : ElevatedCommand;

/// <summary>Windows : place tenue par une partie du système. Lecture seule.</summary>
internal sealed record SpaceCommand(SpacePart Part) : ElevatedCommand;

/// <summary>Place que Windows garde pour lui et que seul un administrateur peut mesurer.</summary>
public enum SpacePart { WindowsTemp, DeliveryCache, ComponentCleanup }

/// <param name="Size">Null si Windows ne l'a pas donnée.</param>
/// <param name="Worth">Il y a quelque chose à retirer, d'après Windows pour ses composants.</param>
/// <param name="Files">Seulement pour le dossier temporaire.</param>
public sealed record SpaceFacts(long? Size, bool Worth, SpaceFile[] Files);

/// <param name="Before">État vu par le processus admin : s'il change avant l'action, le fichier est laissé en place.</param>
public sealed record SpaceFile(string Path, long Size, string Before);

/// <param name="Version">Version installée.</param>
public sealed record PackageUpdate(string Name, string Id, string Version, string Available);

/// <param name="Warning">Avertissement de l'outil, quand la liste des paquets peut être incomplète.</param>
internal sealed record ElevatedReply(JournalEntry[]? Entries, string? Error, PcEvent[]? Reports = null, ActionProgress? Progress = null,
    PackageUpdate[]? Packages = null, string? Warning = null, SsdHealth[]? Ssds = null, SpaceFacts? Space = null);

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

/// <summary>Conversions écrites à la compilation. Les règles strictes sont dans <see cref="ElevatedProtocol"/>.</summary>
[JsonSerializable(typeof(ElevatedCommand)), JsonSerializable(typeof(ElevatedReply)), JsonSerializable(typeof(SensorFrame))]
internal sealed partial class ProtocolJson : JsonSerializerContext;

/// <summary>Messages JSON précédés de leur longueur.</summary>
internal static class ElevatedProtocol
{
    private const int MaxMessage = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        // Chaque énumération échangée, par son nom et jamais par un nombre. Un essai vérifie qu'il n'en manque pas.
        Converters = { Named<ActionKind>(), Named<Risk>(), Named<ActionState>(), Named<Reversibility>(), Named<ActionPhase>(), Named<SpacePart>(), Named<EventKind>(),
            Named<HardwareKind>(), Named<SensorUnit>() },
        TypeInfoResolver = ProtocolJson.Default,
    };

    private static JsonStringEnumConverter<T> Named<T>() where T : struct, Enum => new(null, allowIntegerValues: false);

    internal static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));

    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancel)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Info<T>());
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
        return JsonSerializer.Deserialize(body, Info<T>()) ?? throw new InvalidDataException("Message vide.");
    }
}

/// <summary>Boucle du processus élevé, la même sous Windows et Linux. Chacun fournit son canal, déjà contrôlé.</summary>
internal static class ElevatedLoop
{
    /// <param name="read">Répond aux commandes de lecture propres au système, ou null si la commande n'en est pas une.</param>
    /// <param name="busy">Empêche un arrêt demandé de l'extérieur pendant une commande.</param>
    /// <returns>Faux si le client est sorti du protocole : la session s'arrête.</returns>
    public static async Task<bool> RunAsync(Stream input, Stream output, Func<SafetyEngine> createEngine,
        Func<ElevatedCommand, ElevatedReply?> read, Func<IDisposable> busy, CancellationToken cancel)
    {
        SafetyEngine? engine = null;
        while (true)
        {
            ElevatedReply reply;
            try
            {
                var command = await ElevatedProtocol.ReadAsync<ElevatedCommand>(input, cancel);
                using var working = busy();
                if (read(command) is { } answer)
                {
                    await ElevatedProtocol.WriteAsync(output, answer, cancel);
                    continue;
                }
                if (engine is null)
                {
                    var created = createEngine();
                    created.Recover(); // refusée si une autre session travaille : nouvel essai à la commande suivante
                    engine = created;
                }
                var progress = new ProgressSender(output, cancel);
                try { reply = new([.. Run(engine, command, progress)], null); }
                finally { await progress.Completion; }
            }
            catch (EndOfStreamException) { return true; }
            catch (Exception e) when (e is JsonException or NotSupportedException or InvalidDataException)
            {
                await ElevatedProtocol.WriteAsync(output, new ElevatedReply(null, Messages.CommandRefused), cancel);
                return false; // un client qui sort du protocole n'a pas de deuxième chance
            }
            catch (Exception e) when (e is SafetyException or IOException or UnauthorizedAccessException or Win32Exception
                or Microsoft.Data.Sqlite.SqliteException)
            {
                reply = new(null, e.Message);
            }
            await ElevatedProtocol.WriteAsync(output, reply, cancel);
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
}
