using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxoLot.Core;
using Microsoft.Win32;

namespace AxoLot.Windows;

/// <summary>Contenu typé d'une valeur de registre. Les octets sont en hexadécimal.</summary>
public sealed record RegistryData(RegistryValueKind Kind, string[] Data)
{
    /// <summary>Forme écrite dans l'argument d'une action et dans le journal.</summary>
    internal string ToJson() => JsonSerializer.Serialize(this, WindowsJson.Default.RegistryData);
}

/// <summary>Conversions écrites à la compilation : sans elles, Native AOT ne lit ni n'écrit de JSON.</summary>
[JsonSerializable(typeof(RegistryData)), JsonSerializable(typeof(RegistryHandler.State)), JsonSerializable(typeof(RegistryEntryHandler.Node))]
[JsonSerializable(typeof(List<string>)), JsonSerializable(typeof(List<CustomFolder>))]
internal sealed partial class WindowsJson : JsonSerializerContext;

/// <summary>
/// Modifie une valeur dans une liste fermée : une clé entière, ou « clé|valeur » pour cette seule valeur.
/// Cible : « HKCU\chemin|nom ». Argument : <see cref="RegistryData"/> en JSON, ou null pour supprimer.
/// </summary>
internal sealed class RegistryHandler(params string[] allowedKeys) : IActionHandler
{
    /// <summary>Autres cibles admises, reconnues par leur forme.</summary>
    public Func<string, bool> Also { get; init; } = _ => false;

    internal sealed record State(bool KeyExists, RegistryData? Value);

    /// <summary>Interrupteurs de démarrage de Windows, ceux qu'utilise le Gestionnaire des tâches.</summary>
    public static string[] StartupKeys(string hive) =>
        [.. new[] { "Run", "Run32", "StartupFolder" }.Select(n =>
            $@"{hive}\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\{n}")];

    public ActionKind Kind => ActionKind.SetRegistryValue;
    public Reversibility Reversibility => Reversibility.Full;

    public Snapshot Capture(ActionRequest request)
    {
        var state = Read(request.Target);
        if (Same(state.Value, Wanted(request))) throw new SafetyException(Messages.AlreadyDone);
        return new(JsonSerializer.Serialize(state, WindowsJson.Default.State), 0);
    }

    public string? Prepare(string id, ActionRequest request) => null; // l'état exact est dans le journal

    public void Execute(JournalEntry entry) => Write(entry.Request.Target, Wanted(entry.Request));

    public void Undo(JournalEntry entry)
    {
        if (Inspect(entry) != ActualState.After)
            throw new SafetyException(Messages.ValueChanged);
        var before = Before(entry);
        Write(entry.Request.Target, before.Value);
        if (before.KeyExists) return;

        // La clé avait été créée par AxoLot : retirée seulement si elle est restée vide.
        var (root, path, _) = Parse(entry.Request.Target);
        using (var key = root.OpenSubKey(path))
            if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0) return;
        root.DeleteSubKey(path, throwOnMissingSubKey: false);
    }

    public void Purge(JournalEntry entry) => throw new SafetyException(Messages.NothingToPurge);

    public ActualState Inspect(JournalEntry entry)
    {
        var current = Read(entry.Request.Target).Value;
        return Same(current, Wanted(entry.Request)) ? ActualState.After
            : Same(current, Before(entry).Value) ? ActualState.Before
            : ActualState.Unknown;
    }

    private static State Before(JournalEntry entry) => JsonSerializer.Deserialize(entry.Before, WindowsJson.Default.State)!;

    private static RegistryData? Wanted(ActionRequest request)
    {
        if (request.Argument is null) return null;
        try
        {
            var data = JsonSerializer.Deserialize(request.Argument, WindowsJson.Default.RegistryData)!;
            ToRaw(data);
            return data;
        }
        catch (Exception e) when (e is JsonException or FormatException or OverflowException or IndexOutOfRangeException or NullReferenceException)
        {
            throw new SafetyException(Messages.ValueInvalid);
        }
    }

    private static bool Same(RegistryData? a, RegistryData? b) =>
        a is null || b is null ? a is null && b is null : a.Kind == b.Kind && a.Data.SequenceEqual(b.Data);

    private State Read(string target)
    {
        var (root, path, name) = Parse(target);
        using var key = root.OpenSubKey(path);
        var value = key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return new(key is not null, value is null ? null : FromRaw(key!.GetValueKind(name), value));
    }

    private void Write(string target, RegistryData? data)
    {
        var (root, path, name) = Parse(target);
        if (data is null)
        {
            using var key = root.OpenSubKey(path, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
        else
        {
            using var key = root.CreateSubKey(path);
            key.SetValue(name, ToRaw(data), data.Kind);
        }
    }

    private (RegistryKey Root, string Path, string Name) Parse(string target)
    {
        var bar = target.IndexOf('|');
        var key = bar < 0 ? target : target[..bar];
        if (bar < 0 || (!allowedKeys.Contains(key, StringComparer.OrdinalIgnoreCase) && !allowedKeys.Contains(target, StringComparer.OrdinalIgnoreCase) && !Also(target)))
            throw new SafetyException(string.Format(Messages.KeyForbidden, key));
        var hive = key.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
        return (RegistryKey.OpenBaseKey(hive, RegistryView.Registry64), key[5..], target[(bar + 1)..]);
    }

    internal static RegistryData FromRaw(RegistryValueKind kind, object value) => new(kind, value switch
    {
        byte[] bytes => [Convert.ToHexString(bytes)],
        string[] lines => lines,
        string text => [text],
        int number => [number.ToString(CultureInfo.InvariantCulture)],
        long number => [number.ToString(CultureInfo.InvariantCulture)],
        _ => throw new SafetyException(Messages.ValueType),
    });

    internal static object ToRaw(RegistryData data) => data.Kind switch
    {
        RegistryValueKind.Binary => Convert.FromHexString(data.Data[0]),
        RegistryValueKind.MultiString => data.Data,
        RegistryValueKind.String or RegistryValueKind.ExpandString => data.Data[0],
        RegistryValueKind.DWord => int.Parse(data.Data[0], CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => long.Parse(data.Data[0], CultureInfo.InvariantCulture),
        _ => throw new SafetyException(Messages.ValueType),
    };
}
