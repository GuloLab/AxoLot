using Avalonia.Automation;
using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <param name="Proof">Valeurs lues et leur origine.</param>
/// <param name="Why">Ce que cela change pour l'utilisateur, ou null si le constat se suffit.</param>
internal sealed record Finding(CheckState State, string Title, string Proof, string? Why = null, Confidence? Trust = null, string? Source = null);

/// <param name="Programs">Part moyenne du processeur, le plus gourmand d'abord.</param>
/// <param name="Full">Relevés complets pendant la mesure : un capteur absent n'existe pas, au lieu de demander le pilote.</param>
/// <param name="GpuAwake">Part du temps où la carte graphique dédiée était éveillée : endormie, elle n'est pas lue.</param>
internal sealed record RestResult(Session Session, (string Name, double Share)[] Programs, bool Full, double GpuAwake = 0);

/// <summary>Pourquoi ce PC chauffe, souffle, ralentit ou se décharge. Ne fait que comparer des valeurs déjà lues.</summary>
internal static class Audit
{
    /// <summary>Choix d'AxoLot, faute de source, écrits au bas de l'écran.</summary>
    internal const int HighMinimum = 50, LowPreference = 10, Calm = 10, WarmAtRest = 65;

    private const string Learn = "https://learn.microsoft.com/windows-hardware/customize/";
    internal const string Engine = Learn + "power-settings/options-for-perf-state-engine-";
    internal const string Throttling = "https://learn.microsoft.com/windows/client-management/mdm/policy-csp-admx-power";
    private const string Nvml = "https://docs.nvidia.com/deploy/nvml-api/";

    internal static IEnumerable<(string Name, PowerSide Side)> Sides(PowerState power) =>
        power.Battery is { } battery ? [(Strings.AuditMains, power.Mains), (Strings.AuditBattery, battery)] : [(Strings.AuditMains, power.Mains)];

    public static List<Finding> Settings(PowerState? power)
    {
        if (power is null) return [new(CheckState.Unavailable, Strings.AuditSettings, Strings.Unavailable)];
        var sides = Sides(power).ToList();
        var found = new List<Finding>();
        void Look(CheckState state, string title, string why, Confidence trust, string source, Func<PowerSide, bool> wrong, Func<PowerSide, string> show)
        {
            var lines = sides.Where(s => wrong(s.Side)).Select(s => s.Name + Strings.Colon + show(s.Side)).ToList();
            if (lines.Count > 0) found.Add(new(state, title, string.Join("\n", lines), why, trust, source));
        }
        static bool Any(PowerValue value, Func<int, bool> wrong) => value.Values.Any(wrong);

        Look(CheckState.Warning, Strings.AuditHighMinimum, Strings.AuditHighMinimumWhy, Confidence.High, Engine + "minperformance", s => Any(s.Minimum, v => v >= HighMinimum), s => Show(s.Minimum));
        Look(CheckState.Warning, Strings.AuditLowPreference, Strings.AuditLowPreferenceWhy, Confidence.Medium, Engine + "perfenergypreference", s => Any(s.Preference, v => v <= LowPreference), s => Show(s.Preference));
        // Sur batterie, ce choix coûte de l'autonomie. Sur secteur, il peut être voulu.
        Look(power.Battery?.Mode == PowerMode.BestPerformance ? CheckState.Warning : CheckState.Advice, Strings.AuditBestMode,
            power.ModeApplies ? Strings.AuditBestModeWhy : Strings.AuditModeIdle, Confidence.Medium, Learn + "desktop/customize-power-slider", s => s.Mode == PowerMode.BestPerformance, s => Show(s.Mode));
        if (power.ThrottlingOff) found.Add(new(CheckState.Advice, Strings.AuditThrottling, "PowerThrottlingOff = 1", Strings.AuditThrottlingWhy, Confidence.Medium, Throttling));
        Look(CheckState.Advice, Strings.AuditLowMaximum, Strings.AuditLowMaximumWhy, Confidence.High, Engine + "maxperformance", s => Any(s.Maximum, v => v < 100), s => Show(s.Maximum));
        Look(CheckState.Advice, Strings.AuditNoBoost, Strings.AuditNoBoostWhy, Confidence.High, Engine + "perfboostmode", s => Any(s.Boost, v => v == 0), s => ShowBoost(s.Boost));
        if (power is { ModeApplies: true, Mains.Mode: PowerMode.Efficiency })
            found.Add(new(CheckState.Advice, Strings.AuditSlowMode, Strings.AuditMains + Strings.Colon + Show(PowerMode.Efficiency), Strings.AuditSlowModeWhy, Confidence.Medium, Learn + "desktop/customize-power-slider"));

        if (found.Count == 0) found.Add(new(CheckState.Ok, Strings.AuditSettingsOk, Strings.AuditSettingsOkProof));
        var missing = sides.Where(s => s.Side.Mode == PowerMode.Unknown || new[] { s.Side.Preference, s.Side.Minimum, s.Side.Maximum, s.Side.Boost }.Any(v => v.Values.Length == 0)).Select(s => s.Name).ToList();
        if (missing.Count > 0) found.Add(new(CheckState.Unavailable, Strings.AuditSettingsMissing, string.Join(", ", missing)));
        return found;
    }

    /// <param name="settingsFine">Aucun réglage signalé : la chaleur vient donc d'ailleurs.</param>
    public static List<Finding> AtRest(RestResult result, bool settingsFine)
    {
        var (session, programs, full, gpuAwake) = result;
        var found = new List<Finding>();
        var load = Find(session, HardwareKind.Cpu, SensorUnit.Load);
        var calm = load?.Average < Calm;
        if (load is null) found.Add(new(CheckState.Unavailable, Strings.AuditLoad, Strings.Unavailable));
        else
        {
            var top = string.Join(", ", programs.Take(3).Where(p => p.Share >= 0.1).Select(p => SensorText.Format("{0} {1:0.0} %", p.Name, p.Share)));
            var proof = SensorText.Format(Strings.AuditLoadProof, load.Average, top.Length > 0 ? top : Strings.Unavailable);
            found.Add(calm ? new(CheckState.Ok, Strings.AuditCalm, proof) : new(CheckState.Warning, Strings.AuditBusy, proof, Strings.AuditBusyWhy, Confidence.High));
        }

        if (Find(session, HardwareKind.Cpu, SensorUnit.Temperature) is not { } heat) found.Add(NoTemperature(full ? Strings.CheckNoSensor : Strings.CheckNeedsFull));
        else
        {
            var proof = Heat(heat) + (Find(session, HardwareKind.Cpu, SensorUnit.Power) is { } power ? SensorText.Format(Strings.AuditWatts, SensorText.Value(power.Unit, power.Average)) : "");
            found.Add(!calm ? new(CheckState.Unavailable, Strings.AuditHeatUnclear, proof, Strings.AuditHeatUnclearWhy)
                : heat.Average >= WarmAtRest ? new(CheckState.Warning, Strings.AuditWarm, proof, settingsFine ? Strings.AuditWarmElsewhere : Strings.AuditWarmSettings, settingsFine ? Confidence.Low : Confidence.Medium)
                : new(CheckState.Ok, Strings.AuditCool, proof));
        }

        foreach (var gpu in session.Values.Where(v => v.Kind == HardwareKind.Gpu && v.Unit == SensorUnit.Load && v.Average >= Calm))
            found.Add(new(CheckState.Advice, Strings.AuditGpuBusy, $"{SensorText.Name(gpu.Hardware)}{Strings.Colon}{SensorText.Value(gpu.Unit, gpu.Average)}", Strings.AuditGpuBusyWhy, Confidence.Medium));
        // Une carte dédiée inactive s'endort si une autre gère l'écran. AxoLot ne la lit que déjà éveillée : ce n'est donc pas lui qui la réveille.
        // ponytail: NVIDIA seulement, seule carte essayée. À étendre à AMD avec un PC pour le vérifier.
        if (gpuAwake >= 0.5 && session.Values.Where(v => v.Kind == HardwareKind.Gpu).Select(v => v.Hardware).Distinct().Count() > 1
            && session.Values.FirstOrDefault(v => v.Name == "GPU Package" && v.Unit == SensorUnit.Power && v.Hardware.StartsWith("NVIDIA", StringComparison.Ordinal)) is { } awake
            && session.Values.FirstOrDefault(v => v.Hardware == awake.Hardware && v.Unit == SensorUnit.Load) is { Average: < Calm } idle)
            found.Add(new(CheckState.Advice, Strings.AuditGpuAwake,
                SensorText.Format(Strings.AuditGpuAwakeProof, SensorText.Name(awake.Hardware), SensorText.Value(awake.Unit, awake.Average), SensorText.Value(idle.Unit, idle.Average), gpuAwake * 100), Strings.AuditGpuAwakeWhy, Confidence.Low));
        Memory(session, found);
        var fans = session.Values.Where(v => v.Unit == SensorUnit.Fan).ToList();
        found.Add(fans.Count == 0 ? new(CheckState.Unavailable, Strings.KindFans, full ? Strings.PulseNoFan : Strings.CheckNeedsFull)
            : new(CheckState.Ok, Strings.KindFans, string.Join("\n", fans.Select(f => $"{SensorText.Name(f.Name)}{Strings.Colon}{SensorText.Value(f.Unit, f.Average)}"))));
        return found;
    }

    /// <summary>Pendant un jeu ou un rendu, seules comptent les limites atteintes : la chaleur y est normale.</summary>
    public static List<Finding> InUse(Session session)
    {
        var found = new List<Finding>();
        foreach (var heat in session.Values.Where(v => v.Unit == SensorUnit.Temperature && v.Kind is HardwareKind.Cpu or HardwareKind.Gpu))
        {
            if (AlertRule.Default(heat.Unit, heat.Name)?.Above is not { } limit) continue;
            var (part, proof) = (SensorText.Name(heat.Hardware), Heat(heat) + SensorText.Format(Strings.AuditLimit, SensorText.Value(heat.Unit, limit)));
            found.Add(heat.Max >= limit ? new(CheckState.Warning, SensorText.Format(Strings.AuditHot, part), proof, Strings.AuditHotWhy, Confidence.Medium)
                : new(CheckState.Ok, SensorText.Format(Strings.AuditHotOk, part), proof));
        }
        if (Find(session, HardwareKind.Cpu, SensorUnit.Temperature) is null) found.Add(NoTemperature(Strings.AuditNotRecorded));
        foreach (var slowed in session.Values.Where(v => v.Unit == SensorUnit.Flag && v.Name == Cards.SlowedByHeat && v.Max > 0))
            found.Add(new(CheckState.Warning, SensorText.Format(Strings.AuditSlowed, SensorText.Name(slowed.Hardware)), SensorText.Format(Strings.AuditSlowedProof, slowed.Average * 100), Strings.AuditSlowedWhy, Confidence.High, Nvml));
        Memory(session, found);
        return found;
    }

    public static string Show(PowerMode mode) => mode == PowerMode.Unknown ? Strings.Unavailable : Strings.ResourceManager.GetString("AuditMode" + mode)!;

    public static string Show(PowerValue value) => value.Values.Length == 0 ? Strings.Unavailable
        : string.Join(" / ", value.Values.Distinct().Select(v => SensorText.Value(SensorUnit.Load, v))) + (value.FromMode ? Strings.AuditFromMode : "");

    public static string ShowBoost(PowerValue value) => value.Values.Length == 0 ? Strings.Unavailable : value.Values[0] == 0 ? Strings.AuditOff : Strings.AuditOn;

    /// <summary>Microsoft : Windows freine les programmes en arrière-plan dans tous les modes, sauf « Meilleures performances ». Rien n'est dit des plans sans mode.</summary>
    public static bool? Saving(PowerState power, PowerSide side) =>
        power.ThrottlingOff ? false : !power.ModeApplies || side.Mode == PowerMode.Unknown ? null : side.Mode != PowerMode.BestPerformance;

    private static SessionValue? Find(Session session, HardwareKind kind, SensorUnit unit) => session.Values.FirstOrDefault(v => v.Kind == kind && v.Unit == unit);

    /// <summary>Le capteur est toujours nommé : une zone de la carte mère n'est pas la température du processeur.</summary>
    private static string Heat(SessionValue heat) =>
        SensorText.Format(Strings.AuditHeatProof, SensorText.Name(heat.Name), SensorText.Value(heat.Unit, heat.Average), SensorText.Value(heat.Unit, heat.Max));

    private static Finding NoTemperature(string proof) => new(CheckState.Unavailable, SensorText.Format(Strings.CheckNoTemperature, SensorText.Kind(HardwareKind.Cpu)), proof);

    private static void Memory(Session session, List<Finding> found)
    {
        if (Find(session, HardwareKind.Memory, SensorUnit.Load) is { } memory && memory.Average >= ProgramsCard.Full)
            found.Add(new(CheckState.Warning, Strings.AuditMemory, SensorText.Value(memory.Unit, memory.Average), Strings.AuditMemoryWhy, Confidence.High));
    }
}

/// <summary>Mesure au repos. Vit avec la fenêtre : changer d'écran ne l'arrête pas.</summary>
internal sealed class RestAudit
{
    /// <summary>Le clic de départ et l'ouverture de l'écran occupent le processeur : leur trace est laissée passer. Les tests raccourcissent les deux durées.</summary>
    internal static TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(20);
    internal static TimeSpan Length { get; set; } = TimeSpan.FromSeconds(100);

    /// <summary>Au-delà, le PC s'est mis en veille ou les relevés se sont arrêtés.</summary>
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(15);

    private readonly PulseMonitor _monitor;
    private readonly Dictionary<string, double> _programs = [];
    private SessionRecorder? _recorder;
    private DateTimeOffset _start, _last;
    private bool? _battery;
    private bool _reading;
    private int _reads, _ticks, _awake;

    public RestAudit(PulseMonitor monitor)
    {
        _monitor = monitor;
        monitor.Updated += Tick;
    }

    public bool Running { get; private set; }
    public TimeSpan Left => _start + Settle + Length - DateTimeOffset.Now is { Ticks: > 0 } left ? left : TimeSpan.Zero;
    public RestResult? Result { get; private set; }

    /// <summary>Pourquoi la dernière mesure ne prouve rien, ou null.</summary>
    public string? Problem { get; private set; }

    public event Action? Changed;

    public void Start()
    {
        _programs.Clear();
        (_recorder, _reads, _ticks, _awake, _start, _last, _battery) = (null, 0, 0, 0, DateTimeOffset.Now, DateTimeOffset.Now, _monitor.OnBattery());
        (Running, Result, Problem) = (true, null, null);
        Changed?.Invoke();
    }

    public void Stop(string? problem = null)
    {
        (Running, Problem) = (false, problem);
        Changed?.Invoke();
    }

    /// <summary>Bouton de départ et d'arrêt, avec le temps restant.</summary>
    public static Button Button(PulseMonitor monitor, RestAudit rest, bool accent)
    {
        var button = AxoTheme.Button(Strings.AuditStart, Icons.Gauge, accent);
        button.Click += (_, _) => { if (rest.Running) rest.Stop(); else rest.Start(); };
        monitor.Updated += Update;
        rest.Changed += Update;
        Update();
        return button;

        void Update()
        {
            var text = rest.Running ? SensorText.Format(Strings.AuditStop, rest.Left.ToString(@"m\:ss", null)) : Strings.AuditStart;
            if (AutomationProperties.GetName(button) != text) AxoTheme.SetContent(button, text, rest.Running ? Icons.Close : Icons.Gauge);
        }
    }

    private async void Tick()
    {
        if (!Running) return;
        var now = DateTimeOffset.Now;
        if (now - _last > MaxGap)
        {
            Stop(Strings.AuditInterrupted);
            return;
        }
        if (_monitor.OnBattery() != _battery)
        {
            Stop(Strings.AuditChanged);
            return;
        }
        _last = now;
        if (now - _start >= Settle)
        {
            (_recorder ??= new(now, _battery)).Add(_monitor.Sensors);
            _ticks++;
            if (!_monitor.GpuPaused) _awake++;
        }
        if (now - _start >= Settle + Length)
        {
            var session = _recorder!.Stop(now, _battery);
            Result = new(session, [.. _programs.Select(p => (p.Key, p.Value / Math.Max(1, _reads))).OrderByDescending(p => p.Item2)], _monitor.IsFull || _monitor.Platform.Full is null, (double)_awake / _ticks);
            Running = false; // enregistrer prévient les écrans, donc rappelle cette méthode
            _monitor.Change(s =>
            {
                s.RestSessions.Insert(0, session);
                if (s.RestSessions.Count > Session.Kept) s.RestSessions.RemoveRange(Session.Kept, s.RestSessions.Count - Session.Kept);
            });
            Stop();
            return;
        }
        if (_recorder is null || _reading || _monitor.Platform.Programs is not { } watch) return;
        _reading = true;
        try
        {
            if (await Task.Run(watch.Read) is not { } programs) return;
            _reads++;
            foreach (var program in programs) _programs[ProgramsCard.Explained(program)] = _programs.GetValueOrDefault(ProgramsCard.Explained(program)) + program.Processor;
        }
        catch (SafetyException) { } // compteurs illisibles : la charge totale reste mesurée, sans nom de programme
        finally { _reading = false; }
    }
}
