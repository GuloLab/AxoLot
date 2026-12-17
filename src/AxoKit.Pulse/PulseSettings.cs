using System.Text.Json;
using AxoKit.Core;

namespace AxoKit.Pulse;

/// <param name="Offset">Correction ajoutée à la valeur lue, pour un capteur réel qui dérive.</param>
/// <param name="Rule">Alerte choisie par l'utilisateur, ou null pour aucune.</param>
public sealed record SensorSettings(float Offset, AlertRule? Rule);

public sealed class PulseSettings
{
    public bool Expert { get; set; }
    public bool FullAtStart { get; set; }
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Seuls les capteurs personnalisés y figurent, les autres suivent les réglages par défaut.</summary>
    public Dictionary<string, SensorSettings> Sensors { get; set; } = [];

    public static PulseSettings Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<PulseSettings>(File.ReadAllText(path), JsonSerializerOptions.Web) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new(); // réglages illisibles : valeurs par défaut plutôt qu'un refus de démarrer
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(this, JsonSerializerOptions.Web));
        File.Move(path + ".new", path, overwrite: true); // jamais de fichier à moitié écrit
    }
}
