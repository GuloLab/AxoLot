using AxoLot.Core;

namespace AxoLot.Pulse;

/// <summary>Les mesures essentielles d'un composant, la plus importante d'abord.</summary>
/// <param name="All">Toutes les mesures du composant.</param>
internal sealed record Card(HardwareKind Kind, string Hardware, List<SensorState> Metrics, List<SensorState> All);

internal static class Cards
{
    /// <summary>Capteur oui ou non : la carte graphique se freine parce qu'elle est trop chaude.</summary>
    internal const string SlowedByHeat = "Limited By Temperature";

    /// <summary>Par composant, les noms utiles. « a|b » : le premier qui existe.</summary>
    private static readonly Dictionary<HardwareKind, (SensorUnit Unit, string Names)[]> Wanted = new()
    {
        [HardwareKind.Cpu] =
        [
            (SensorUnit.Temperature, "CPU Package|Core (Tctl/Tdie)|Core Max|Core Average"), (SensorUnit.Load, "CPU Total"),
            (SensorUnit.Power, "CPU Package|Package"), (SensorUnit.Voltage, "CPU Core|Core (SVI2 TFN)"),
        ],
        [HardwareKind.Gpu] =
        [
            (SensorUnit.Temperature, "GPU Core"), (SensorUnit.Load, "GPU Core|D3D 3D"), (SensorUnit.Power, "GPU Package|GPU Power"),
            (SensorUnit.Clock, "GPU Core"), (SensorUnit.SmallData, "GPU Memory Used|D3D Shared Memory Used"),
        ],
        [HardwareKind.Memory] =
        [
            (SensorUnit.Load, "Memory"), (SensorUnit.Data, "Memory Used"), (SensorUnit.Data, "Memory Available"),
        ],
        [HardwareKind.Storage] =
        [
            (SensorUnit.Temperature, "Composite Temperature|Temperature"), (SensorUnit.Level, "Life"), (SensorUnit.Load, "Used Space"),
            (SensorUnit.Data, "Data Written"), (SensorUnit.Count, "Power On Hours"), (SensorUnit.Milliseconds, "Average Latency"),
        ],
        [HardwareKind.Battery] =
        [
            (SensorUnit.Level, "Charge Level"), (SensorUnit.Power, "Charge/Discharge Rate|Charge Rate|Discharge Rate"),
            (SensorUnit.Energy, "Fully-Charged Capacity"), (SensorUnit.Energy, "Designed Capacity"),
        ],
        [HardwareKind.Network] = [(SensorUnit.Throughput, "Download Speed"), (SensorUnit.Throughput, "Upload Speed")],
    };

    public static List<Card> Build(IReadOnlyList<SensorState> sensors)
    {
        var cards = new List<Card>();
        foreach (var group in sensors.GroupBy(s => (s.Reading.Kind, s.Reading.Hardware, Device(s.Reading.Id))).OrderBy(g => g.Key.Kind))
        {
            // Mémoire virtuelle et barrettes : réservées à la page Capteurs.
            if (!Wanted.TryGetValue(group.Key.Kind, out var wanted) || group.Key.Hardware == "Virtual Memory") continue;
            var metrics = wanted.Select(w => w.Names.Split('|')
                    .Select(n => group.FirstOrDefault(s => s.Reading.Unit == w.Unit && s.Reading.Name == n))
                    .OfType<SensorState>().OrderBy(s => s.Reading.Value is null).FirstOrDefault())
                .OfType<SensorState>().ToList();
            if (metrics.Count > 0) cards.Add(new(group.Key.Kind, group.Key.Hardware, metrics, [.. group]));
        }
        return cards;
    }

    public static List<SensorState> Fans(IReadOnlyList<SensorState> sensors) => [.. sensors.Where(s => s.Reading.Unit == SensorUnit.Fan)];

    /// <summary>« /nvme/0/temperature/1 » vient du composant « /nvme/0 » : deux disques identiques restent séparés.</summary>
    internal static string Device(string id)
    {
        var parts = id.Split('/');
        return parts.Length > 3 ? string.Join('/', parts[..^2]) : id;
    }
}
