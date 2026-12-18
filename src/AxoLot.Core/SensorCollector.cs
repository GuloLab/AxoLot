using System.Diagnostics;

namespace AxoLot.Core;

/// <summary>Base des lecteurs de capteurs de Linux et de macOS : liste des relevés et écarts entre deux lectures.</summary>
/// <param name="clock">Secondes écoulées, remplacées dans les tests.</param>
internal abstract class SensorCollector(Func<double>? clock)
{
    private readonly Func<double> _clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    private readonly Dictionary<string, (double Time, double[] Values)> _previous = [];
    protected readonly List<Reading> _readings = [];

    protected void Add(string device, string hardware, HardwareKind kind, string sensor, SensorUnit unit, double? value)
    {
        var first = $"{device}/{unit}/{sensor.Replace(' ', '-').Replace('/', '-')}".ToLowerInvariant();
        var id = first;
        for (var n = 2; _readings.Exists(r => r.Id == id); n++) id = $"{first}:{n}"; // deux sondes au même nom restent distinctes
        _readings.Add(new(id, hardware, kind, sensor, unit, Reading.Clean(kind, unit, (float?)value)));
    }

    /// <returns>Écart depuis le relevé précédent, ou null au premier.</returns>
    protected (double Seconds, double[] Change)? Delta(string key, double[] values)
    {
        var now = _clock();
        var known = _previous.TryGetValue(key, out var before);
        _previous[key] = (now, values);
        return known && now > before.Time ? (now - before.Time, [.. values.Zip(before.Values, (a, b) => a - b)]) : null;
    }
}
