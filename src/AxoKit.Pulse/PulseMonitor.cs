using AxoKit.Core;
using AxoKit.UI;
using AxoKit.Windows;
using Microsoft.Data.Sqlite;

namespace AxoKit.Pulse;

public sealed class SensorState(Reading reading)
{
    private const int RecentCount = 300; // 10 minutes à 2 s

    private readonly Queue<SeriesPoint> _recent = new();

    public Reading Reading { get; private set; } = reading;
    public SensorStats Stats { get; } = new();
    public AlertTracker Alert { get; } = new();
    public IReadOnlyCollection<SeriesPoint> Recent => _recent;

    internal void Add(DateTimeOffset time, Reading reading)
    {
        Reading = reading;
        Stats.Add(reading.Value);
        if (reading.Value is { } v) _recent.Enqueue(new(time, v, v, v));
        while (_recent.Count > RecentCount) _recent.Dequeue();
    }
}

public sealed record PulseAlert(DateTimeOffset Time, Reading Reading, AlertRule Rule);

/// <summary>Relevés en direct, statistiques, alertes et historique. À n'utiliser que depuis le fil de l'interface.</summary>
public sealed class PulseMonitor : IDisposable
{
    private readonly string _settingsPath = Path.Combine(WindowsSafety.UserData, "pulse.json");
    private readonly Dictionary<string, SensorState> _byId = [];
    private CancellationTokenSource? _limited, _full;
    private Task _writing = Task.CompletedTask;
    private SensorHistory? _history;

    public PulseMonitor() => Settings = PulseSettings.Load(_settingsPath);

    public PulseSettings Settings { get; }
    public List<SensorState> Sensors { get; } = [];
    public List<PulseAlert> Alerts { get; } = [];
    public bool IsFull { get; private set; }
    public bool IsStartingFull { get; private set; }
    public bool GpuPaused { get; private set; }
    public bool HasHistory => _history is not null;
    public string? Message { get; private set; }

    public event Action? Updated;
    public event Action<PulseAlert>? AlertRaised;

    public async Task StartAsync()
    {
        WindowsSafety.UseWindowsSqlite();
        // Accès complet dès le départ : l'interface ne charge pas elle-même les bibliothèques de capteurs, d'où moins de mémoire.
        var full = Settings.FullAtStart && SensorReader.IsPawnIoInstalled;
        if (!full) RunLimited();
        try
        {
            _history = await Task.Run(() => SensorHistory.TryOpen(WindowsSafety.UserData));
            if (_history is null) Message = Strings.PulseHistoryElsewhere;
        }
        catch (Exception e) when (IsExpected(e)) { Message = e.Message; }
        if (full) await StartFullAsync();
    }

    /// <summary>Demande l'accès complet. Les relevés limités continuent tant qu'il n'a pas abouti.</summary>
    public async Task StartFullAsync()
    {
        if (IsFull || IsStartingFull) return;
        IsStartingFull = true;
        Message = null;
        Updated?.Invoke();
        using var cancel = _full = new CancellationTokenSource();
        try
        {
            await foreach (var frame in ElevatedClient.ReadSensorsAsync(cancel.Token))
            {
                if (!IsFull)
                {
                    (IsFull, IsStartingFull) = (true, false);
                    _limited?.Cancel();
                }
                Apply(frame);
            }
        }
        catch (OperationCanceledException) { return; } // fermeture de la fenêtre
        catch (SafetyException e) { Message = e.Message; }
        finally { _full = null; }

        IsStartingFull = false;
        IsFull = false;
        if (_limited is null or { IsCancellationRequested: true }) RunLimited();
        Updated?.Invoke();
    }

    public float Offset(Reading reading) => Settings.Sensors.GetValueOrDefault(reading.Id)?.Offset ?? 0;

    public AlertRule? Rule(Reading reading) =>
        Settings.Sensors.TryGetValue(reading.Id, out var custom) ? custom.Rule : AlertRule.Default(reading);

    /// <param name="settings">null pour revenir aux réglages par défaut.</param>
    public void Configure(string sensorId, SensorSettings? settings)
    {
        if (settings is null) Settings.Sensors.Remove(sensorId);
        else Settings.Sensors[sensorId] = settings;
        Save();
    }

    public void Save()
    {
        try { Settings.Save(_settingsPath); }
        catch (Exception e) when (IsExpected(e))
        {
            Message = e.Message;
            Updated?.Invoke();
        }
    }

    public void ResetStats()
    {
        foreach (var s in Sensors) s.Stats.Reset();
        Updated?.Invoke();
    }

    /// <summary>Courbe sur la durée demandée. Les 10 dernières minutes viennent de la mémoire.</summary>
    public async Task<List<SeriesPoint>> SeriesAsync(SensorState sensor, TimeSpan span, int buckets)
    {
        var to = DateTimeOffset.Now;
        var from = to - span;
        if (span <= TimeSpan.FromMinutes(10) || _history is not { } history || sensor.Reading.IsDetail)
            return [.. sensor.Recent.Where(p => p.Time >= from)];
        return await Task.Run(() => SeriesPoint.Bucket(history.Read(sensor.Reading.Id, from, to), from, to, buckets));
    }

    public async Task<int> ExportAsync(Stream stream)
    {
        if (_history is not { } history) return 0;
        return await Task.Run(() =>
        {
            using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return history.ExportCsv(writer, DateTimeOffset.Now, (hardware, name, unit) =>
                $"{SensorText.Name(hardware)} - {SensorText.Name(name)} ({SensorText.Symbol(unit)})");
        });
    }

    public void Dispose()
    {
        _limited?.Cancel();
        _full?.Cancel();
        _writing.Wait(TimeSpan.FromSeconds(2));
        _history?.Dispose();
        _history = null;
    }

    private async void RunLimited()
    {
        using var cancel = _limited = new CancellationTokenSource();
        try
        {
            await foreach (var frame in SensorReader.ReadLocalAsync(cancel.Token)) Apply(frame);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException) // bibliothèque tierce : tout échec doit rester visible, sans fermer l'application
        {
            Message = e.Message;
            Updated?.Invoke();
        }
        finally { if (_limited == cancel) _limited = null; }
    }

    private void Apply(SensorFrame frame)
    {
        GpuPaused = frame.GpuPaused;
        var corrected = new List<Reading>(frame.Readings.Length);
        foreach (var raw in frame.Readings)
        {
            var offset = Offset(raw);
            var reading = offset == 0 ? raw : raw with { Value = raw.Value + offset };
            corrected.Add(reading);
            if (!_byId.TryGetValue(reading.Id, out var state))
            {
                _byId[reading.Id] = state = new(reading);
                Sensors.Add(state);
            }
            state.Add(frame.Time, reading);
            var rule = Rule(reading);
            if (state.Alert.Update(frame.Time, reading.Value, rule)) Raise(new(frame.Time, reading, rule!));
        }
        // Capteur disparu, par exemple un disque débranché : inconnu, pas figé sur sa dernière valeur.
        var present = corrected.Select(r => r.Id).ToHashSet();
        foreach (var state in Sensors)
            if (!present.Contains(state.Reading.Id)) state.Add(frame.Time, state.Reading with { Value = null });

        if (_history is { } history)
            _writing = _writing.ContinueWith(_ => history.Add(frame.Time, corrected), TaskScheduler.Default)
                .ContinueWith(t => { if (t.Exception?.InnerException is { } e) Message = e.Message; }, TaskScheduler.Default);
        Updated?.Invoke();
    }

    private void Raise(PulseAlert alert)
    {
        Alerts.Insert(0, alert);
        if (Alerts.Count > 50) Alerts.RemoveAt(50);
        AlertRaised?.Invoke(alert);
    }

    private static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or SqliteException or SafetyException;
}
