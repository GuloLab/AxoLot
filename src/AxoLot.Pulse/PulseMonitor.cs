using AxoLot.Core;
using AxoLot.UI;
using Microsoft.Data.Sqlite;

namespace AxoLot.Pulse;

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
    private readonly string _settingsPath;
    private readonly Dictionary<string, SensorState> _byId = [];
    private CancellationTokenSource? _limited, _full;
    private Task _writing = Task.CompletedTask;
    private SensorHistory? _history;
    private DateTime _settingsTime;
    private DateTimeOffset _nextHistory;
    private bool _started, _disposed, _sourceChanged;

    public PulseMonitor(PulsePlatform platform)
    {
        Platform = platform;
        _settingsPath = Path.Combine(platform.UserData, "pulse.json");
        _settingsTime = File.GetLastWriteTimeUtc(_settingsPath);
        Settings = PulseSettings.Load(_settingsPath);
    }

    public PulsePlatform Platform { get; }
    public PulseSettings Settings { get; private set; }
    public List<SensorState> Sensors { get; } = [];
    public List<PulseAlert> Alerts { get; } = [];
    public bool IsFull { get; private set; }
    public bool IsStartingFull { get; private set; }
    public bool GpuPaused { get; private set; }
    public bool HasHistory => _history is not null;
    public string? Message { get; private set; }
    internal SessionRecorder? Recording { get; private set; }

    public event Action? Updated;
    public event Action<PulseAlert>? AlertRaised;
    public event Action? SettingsChanged;

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        Platform.UseSqlite();
        // Accès complet dès le départ : l'interface ne charge pas elle-même les bibliothèques de capteurs, d'où moins de mémoire.
        var full = Platform.Full?.DriverInstalled() == true;
        if (!full) RunLimited();
        await OpenHistoryAsync();
        if (full) await StartFullAsync();
    }

    /// <summary>Demande l'accès complet. Les relevés limités continuent tant qu'il n'a pas abouti.</summary>
    public async Task StartFullAsync()
    {
        if (IsFull || IsStartingFull || Platform.Full is not { } source) return;
        IsStartingFull = true;
        Message = null;
        Updated?.Invoke();
        using var cancel = _full = new CancellationTokenSource();
        try
        {
            await foreach (var frame in source.Read(cancel.Token))
            {
                if (!IsFull)
                {
                    (IsFull, IsStartingFull, _sourceChanged) = (true, false, true);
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
        Change(s =>
        {
            if (settings is null) s.Sensors.Remove(sensorId);
            else s.Sensors[sensorId] = settings;
        });
    }

    public void Change(Action<PulseSettings> change)
    {
        try
        {
            Settings = PulseSettings.Update(_settingsPath, change);
            _settingsTime = File.GetLastWriteTimeUtc(_settingsPath);
        }
        catch (Exception e) when (IsExpected(e))
        {
            change(Settings); // valable pour cette fenêtre, et l'échec est affiché
            Message = e.Message;
        }
        SettingsChanged?.Invoke();
        Updated?.Invoke();
    }

    /// <summary>Mesure principale du processeur, des cartes graphiques et de la mémoire.</summary>
    public IEnumerable<(string Title, string Name, string Value)> Summary() =>
        from card in Cards.Build(Sensors)
        where card.Kind is HardwareKind.Cpu or HardwareKind.Gpu or HardwareKind.Memory
        let metric = card.Metrics.FirstOrDefault(m => m.Reading.Value is not null)
        where metric is not null
        // « NVIDIA » ou « Intel » : un portable a souvent deux cartes graphiques.
        select (card.Kind == HardwareKind.Gpu ? card.Hardware.Split(' ', '(')[0] : SensorText.Kind(card.Kind),
            SensorText.Short(metric.Reading), SensorText.Value(metric.Reading.Unit, metric.Reading.Value));

    /// <returns>null si le système ne le dit pas.</returns>
    internal bool? OnBattery() => Platform.Power?.Read()?.OnBattery;

    public void StartSession()
    {
        Recording = new(DateTimeOffset.Now, OnBattery());
        Updated?.Invoke();
    }

    /// <returns>null si rien n'a été mesuré.</returns>
    public Session? StopSession()
    {
        if (Recording is not { } recording) return null;
        Recording = null;
        var session = recording.Stop(DateTimeOffset.Now, OnBattery());
        if (session.Values.Length == 0) return null;
        Change(s =>
        {
            s.Sessions.Insert(0, session);
            if (s.Sessions.Count > Session.Kept) s.Sessions.RemoveRange(Session.Kept, s.Sessions.Count - Session.Kept);
        });
        return session;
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
        _disposed = true;
        StopSession(); // fenêtre fermée pendant une session : elle est gardée
        _limited?.Cancel();
        _full?.Cancel();
        _writing.Wait(TimeSpan.FromSeconds(2));
        _history?.Dispose();
        _history = null;
    }

    internal async void RunLimited()
    {
        using var cancel = _limited = new CancellationTokenSource();
        _sourceChanged = true;
        try
        {
            await foreach (var frame in Platform.Read(cancel.Token))
            {
                // Un relevé déjà lancé se termine après l'arrêt : l'appliquer ferait réapparaître les disques sous leur ancien nom.
                if (cancel.IsCancellationRequested) break;
                Apply(frame);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException) // bibliothèque tierce : tout échec doit rester visible, sans fermer l'application
        {
            Message = e.Message;
            Updated?.Invoke();
        }
        finally { if (_limited == cancel) _limited = null; }
    }

    /// <summary>Une seule fenêtre enregistre. Les autres réessaient, pour prendre le relais quand elle se ferme.</summary>
    private async Task OpenHistoryAsync()
    {
        _nextHistory = DateTimeOffset.Now.AddSeconds(30);
        try
        {
            var history = await Task.Run(() => SensorHistory.TryOpen(Platform.UserData));
            if (_disposed) history?.Dispose();
            else _history = history;
            if (history is null) Message = Strings.PulseHistoryElsewhere;
            else if (Message == Strings.PulseHistoryElsewhere) Message = null;
        }
        catch (Exception e) when (IsExpected(e)) { Message = e.Message; }
    }

    private void ReloadSettings()
    {
        var time = File.GetLastWriteTimeUtc(_settingsPath);
        if (time == _settingsTime) return;
        _settingsTime = time;
        Settings = PulseSettings.Load(_settingsPath);
        SettingsChanged?.Invoke();
    }

    private void Apply(SensorFrame frame)
    {
        ReloadSettings();
        if (_history is null && frame.Time > _nextHistory) _ = OpenHistoryAsync();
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
        if (_sourceChanged)
        {
            // Relevés limités et complets ne nomment pas un disque pareil : sans ce tri, il apparaîtrait deux fois.
            _sourceChanged = false;
            foreach (var gone in Sensors.Where(s => !present.Contains(s.Reading.Id)).ToList())
            {
                Sensors.Remove(gone);
                _byId.Remove(gone.Reading.Id);
            }
        }
        foreach (var state in Sensors)
            if (!present.Contains(state.Reading.Id)) state.Add(frame.Time, state.Reading with { Value = null });

        Recording?.Add(Sensors);
        var blackBox = Settings.BlackBox;
        if (_history is { } history)
            _writing = _writing.ContinueWith(_ => { history.BlackBox = blackBox; history.Add(frame.Time, corrected); }, TaskScheduler.Default)
                .ContinueWith(t => { if (t.Exception?.InnerException is { } e) Message = e.Message; }, TaskScheduler.Default);
        Updated?.Invoke();
    }

    private void Raise(PulseAlert alert)
    {
        Alerts.Insert(0, alert);
        Recording?.Add(alert);
        if (Alerts.Count > 50) Alerts.RemoveAt(50);
        AlertRaised?.Invoke(alert);
    }

    private static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or SqliteException or SafetyException;
}
