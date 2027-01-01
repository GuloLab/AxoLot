using System.Text.Json;
using System.Text.Json.Serialization;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <param name="Offset">Correction ajoutée à la valeur lue, pour un capteur réel qui dérive.</param>
/// <param name="Rule">Alerte choisie par l'utilisateur, ou null pour aucune.</param>
public sealed record SensorSettings(float Offset, AlertRule? Rule);

public sealed class PulseSettings
{
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Boîte noire : activation volontaire, car elle écrit plus souvent sur le disque.</summary>
    public bool BlackBox { get; set; }

    /// <summary>Seuls les capteurs personnalisés y figurent, les autres suivent les réglages par défaut.</summary>
    public Dictionary<string, SensorSettings> Sensors { get; set; } = [];

    /// <summary>Présentation d'AxoLot déjà lue.</summary>
    public bool Welcomed { get; set; }

    /// <summary>Les plus récentes d'abord.</summary>
    public List<Session> Sessions { get; set; } = [];

    /// <summary>Mesures au repos de l'audit, les plus récentes d'abord : elles servent à comparer avant et après un réglage.</summary>
    public List<Session> RestSessions { get; set; } = [];

    public static PulseSettings Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJson.Default.PulseSettings) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new(); // réglages illisibles : valeurs par défaut plutôt qu'un refus de démarrer
        }
    }

    /// <summary>Relit, modifie puis enregistre d'un seul tenant : deux fenêtres ouvertes n'écrasent pas leurs réglages.</summary>
    public static PulseSettings Update(string path, Action<PulseSettings> change)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var mutex = new Mutex(false, @"Local\AxoLot.Settings");
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5))) throw new IOException(Strings.SettingsBusy);
        }
        catch (AbandonedMutexException) { } // l'autre fenêtre a été arrêtée : le fichier reste entier, le verrou est à nous
        try
        {
            var settings = Load(path);
            change(settings);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(settings, SettingsJson.Default.PulseSettings));
            File.Move(path + ".new", path, overwrite: true); // jamais de fichier à moitié écrit
            return settings;
        }
        finally { mutex.ReleaseMutex(); }
    }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PulseSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
