using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Réglages d'alimentation : liste fermée, retour en arrière, dérive, objectifs et bilan. Rien n'est écrit dans Windows.</summary>
public sealed class PowerTests : IDisposable
{
    private static readonly Guid Plan = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly string Mode = "Mains|Mode", Preference = $"Mains|Preference|{Plan}", Maximum = $"Battery|Maximum|{Plan}";

    private readonly string _root = Directory.CreateTempSubdirectory("axolot-alimentation").FullName;
    private readonly Dictionary<string, string> _windows = new() { [Mode] = "Balanced", [Preference] = "33/33", [Maximum] = "100/100" };
    private readonly SafetyEngine _engine;
    private bool _simulated;

    public PowerTests()
    {
        WindowsSafety.UseWindowsSqlite();
        _engine = new(_root, [new PowerHandler(t => _windows.GetValueOrDefault(t.ToString()), (t, v) => _windows[t.ToString()] = v)]) { Simulated = () => _simulated };
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_root, true);
    }

    private static ActionRequest Request(string target, string value) => new(ActionKind.SetPowerSetting, target, value, "Essai", Risk.Low, "Test");

    private JournalEntry Apply(string target, string value) => _engine.Execute(_engine.Preview([Request(target, value)]).Confirm()).Single();

    private List<PowerMark> Marks() => PowerMark.Read(_engine.Journal.OfKind(ActionKind.SetPowerSetting), t => _windows.GetValueOrDefault(t));

    [Fact]
    public void Applying_then_undoing_gives_back_each_value()
    {
        var before = new Dictionary<string, string>(_windows);
        var plan = _engine.Preview([Request(Mode, "Efficiency"), Request(Preference, "60/60"), Request(Maximum, "80/80")]);
        var done = _engine.Execute(plan.Confirm());
        Assert.All(done, e => Assert.Equal(ActionState.Verified, e.State));
        Assert.Equal(["Efficiency", "60/60", "80/80"], _windows.Values);
        Assert.All(_engine.Undo([.. done.Select(e => e.Id)]), e => Assert.Equal(ActionState.Undone, e.State));
        Assert.Equal(before, _windows);
        Assert.Empty(Marks());
    }

    /// <summary>Le gestionnaire refuse, même si l'écran le demande.</summary>
    [Theory]
    [InlineData("Preference", "101/101")]
    [InlineData("Preference", "-1/33")]
    [InlineData("Preference", "60")] // ce processeur a deux sortes de cœurs
    [InlineData("Preference", " 60/60")]
    [InlineData("Preference", null)]
    [InlineData("Boost", "5")]
    [InlineData("Cooling", "1/1")]
    [InlineData("99", "1/1")]
    public void Anything_outside_the_list_or_the_bounds_is_refused(string setting, string? value)
    {
        _windows[$"Mains|Boost|{Plan}"] = "2";
        var before = new Dictionary<string, string>(_windows);
        var plan = _engine.Preview([Request($"Mains|{setting}|{Plan}", value!)]);
        Assert.NotNull(plan.Items.Single().Refusal);
        Assert.Equal(before, _windows);
    }

    [Theory]
    [InlineData("Mains|Mode", "BetterPerformance")] // Windows ne sait pas le remettre
    [InlineData("Mains|Mode", "Unknown")]
    [InlineData("Mains|Mode", "1")]
    [InlineData("Mains|Mode|381b4222-f694-41f0-9685-ff5bb260df2e", "Efficiency")]
    [InlineData("mains|Mode", "Efficiency")]
    [InlineData("Mains|Preference", "60/60")]
    [InlineData("Mains|Preference|SCHEME_CURRENT", "60/60")]
    [InlineData("Battery|Mode", "Efficiency")] // illisible ici : rien à remettre
    public void An_unknown_target_or_mode_is_refused(string target, string value) =>
        Assert.NotNull(_engine.Preview([Request(target, value)]).Items.Single().Refusal);

    /// <summary>Le freinage en arrière-plan demande les droits admin : le moteur de l'utilisateur ne le connaît pas, et celui d'AxoPulse ne connaît que lui.</summary>
    [Fact]
    public void Each_engine_keeps_to_its_own_settings()
    {
        var windows = new Dictionary<string, string>(_windows) { ["Pc|Throttling"] = "NotSet" };
        SafetyEngine admin = new(Path.Combine(_root, "admin"), [new PowerHandler(t => windows.GetValueOrDefault(t.ToString()), (t, v) => windows[t.ToString()] = v, admin: true)]);
        string? Refusal(SafetyEngine engine, string target, string value) => engine.Preview([Request(target, value)]).Items.Single().Refusal;

        _windows["Pc|Throttling"] = "NotSet";
        Assert.NotNull(Refusal(_engine, "Pc|Throttling", "1"));
        Assert.All(new[] { (Mode, "Efficiency"), (Preference, "60/60"), ("Pc|Throttling", "2"), ("Pc|Throttling", "NotSet/1"), ("Mains|Throttling", "1"), ("Pc|Mode", "Efficiency"), ($"Pc|Throttling|{Plan}", "1") },
            r => Assert.NotNull(Refusal(admin, r.Item1, r.Item2)));

        var done = admin.Execute(admin.Preview([Request("Pc|Throttling", "1")]).Confirm()).Single();
        Assert.Equal((ActionState.Verified, "1"), (done.State, windows["Pc|Throttling"]));
        Assert.Equal(ActionState.Undone, admin.Undo([done.Id]).Single().State);
        Assert.Equal("NotSet", windows["Pc|Throttling"]);
        windows["Pc|Throttling"] = "0";
        Assert.Null(Refusal(admin, "Pc|Throttling", "1")); // 0, écrit par une stratégie : remis tel quel ensuite
    }

    /// <summary>Le vrai processus admin d'AxoPulse n'a aucune des actions d'AxoCare.</summary>
    [Fact]
    public void The_admin_process_of_AxoPulse_accepts_one_kind_of_action()
    {
        var handlers = WindowsSafety.PowerHandlers().ToDictionary(h => h.Kind);
        Assert.Equal([ActionKind.SetPowerSetting], handlers.Keys);
        var requests = Enum.GetValues<ActionKind>().Select(k => new ActionRequest(k, Mode, "Efficiency", "Essai", Risk.Low, "Test"));
        Assert.All(SafetyEngine.Preview(handlers, requests).Items, i => Assert.NotNull(i.Refusal));
    }

    [Fact]
    public void Simulation_writes_nothing()
    {
        _simulated = true;
        Assert.Throws<SafetyException>(() => Apply(Preference, "60/60"));
        Assert.Equal("33/33", _windows[Preference]);
    }

    /// <summary>Cas vécu : 35 posé, 33 retrouvé quelques jours plus tard.</summary>
    [Fact]
    public void A_value_changed_by_someone_else_is_a_drift_and_can_still_go_back()
    {
        _windows[Preference] = "0/0";
        var entry = Apply(Preference, "35/35");
        Assert.False(Assert.Single(Marks()).Drifted);

        _windows[Preference] = "33/33";
        var mark = Assert.Single(Marks());
        Assert.Equal((true, "0/0", "35/35", "33/33"), (mark.Drifted, mark.Origin, mark.Set, mark.Current));
        Assert.NotEqual(ActionState.Undone, _engine.Undo([entry.Id]).Single().State); // l'annulation refuse d'écraser une valeur inconnue
        Assert.Equal("33/33", _windows[Preference]);

        // Le retour passe donc par un nouveau plan d'actions, vers la valeur d'origine.
        Assert.Equal(ActionState.Verified, Apply(Preference, mark.Origin).State);
        Assert.Equal("0/0", _windows[Preference]);
        Assert.Empty(Marks());
    }

    [Fact]
    public void The_origin_is_the_value_before_the_first_change()
    {
        Apply(Preference, "60/60");
        Apply(Preference, "70/70");
        Assert.Equal(("33/33", "70/70"), (Marks().Single().Origin, Marks().Single().Set));
        Apply(Preference, "33/33");
        Assert.Empty(Marks());
        Apply(Preference, "50/50");
        Assert.Equal("33/33", Assert.Single(Marks()).Origin);
        _windows.Remove(Preference); // plan supprimé
        Assert.Null(Assert.Single(Marks()).Current);
    }

    private static PowerChoices Choices(PowerMode mode, bool applies = true, int preference = 33, int minimum = 5, int boost = 2, bool canSet = true)
    {
        PowerOptions options = new(
            new Dictionary<PowerSetting, int[]> { [PowerSetting.Preference] = [preference, preference], [PowerSetting.Minimum] = [minimum, minimum], [PowerSetting.Maximum] = [100, 100], [PowerSetting.Boost] = [boost] },
            new Dictionary<PowerSetting, int[]> { [PowerSetting.Preference] = [33, 33], [PowerSetting.Minimum] = [5, 5], [PowerSetting.Maximum] = [100, 100], [PowerSetting.Boost] = [2] },
            new Dictionary<(PowerMode, PowerSetting), int[]> { [(PowerMode.Efficiency, PowerSetting.Preference)] = [60, 60], [(PowerMode.BestPerformance, PowerSetting.Preference)] = [25, 25] }, canSet);
        PowerSide side = new(mode, new([preference, preference]), new([minimum, minimum]), new([100, 100]), new([boost]));
        return new(Plan, new("Utilisation normale", applies, false, side, side, false), options, options);
    }

    private static string[] Propose(PowerChoices choices, PowerGoal goal) => [.. Goals.Propose(choices, false, goal).Select(c => $"{c.Target.Setting} {c.Current} > {c.Wanted}")];

    [Fact]
    public void Each_goal_proposes_only_what_changes_something()
    {
        // Le mode choisi remplace la préférence du plan : la proposer serait sans effet.
        Assert.Equal(["Mode Balanced > Efficiency", "Boost 2 > 0"], Propose(Choices(PowerMode.Balanced), PowerGoal.Silence));
        Assert.Equal(["Mode Balanced > Efficiency"], Propose(Choices(PowerMode.Balanced), PowerGoal.Endurance));
        Assert.Equal(["Mode Balanced > BestPerformance"], Propose(Choices(PowerMode.Balanced), PowerGoal.Performance));
        Assert.Empty(Propose(Choices(PowerMode.Balanced, boost: 3), PowerGoal.Balance)); // d'après Microsoft, 3 vaut 1
        Assert.Equal(["Boost 0 > 2"], Propose(Choices(PowerMode.Balanced, boost: 0), PowerGoal.Balance));
        Assert.Equal(["Mode BestPerformance > Balanced", "Preference 0/0 > 33/33", "Minimum 100/100 > 5/5"], Propose(Choices(PowerMode.BestPerformance, preference: 0, minimum: 100), PowerGoal.Balance));
    }

    /// <summary>Le plan du 17 décembre : bruyant, et sourd aux modes de Windows.</summary>
    [Fact]
    public void A_plan_without_modes_gets_the_values_of_the_mode()
    {
        var atlas = Choices(PowerMode.BestPerformance, applies: false, preference: 0, minimum: 100);
        Assert.Equal(["Preference 0/0 > 60/60", "Minimum 100/100 > 5/5", "Boost 2 > 0"], Propose(atlas, PowerGoal.Silence));
        Assert.Equal(["Preference 0/0 > 33/33", "Minimum 100/100 > 5/5"], Propose(atlas, PowerGoal.Balance));
    }

    /// <summary>Windows 10, ou un mode que Windows ne saurait pas remettre.</summary>
    [Fact]
    public void A_mode_that_cannot_be_set_is_never_proposed() =>
        Assert.Equal(["Boost 2 > 0"], Propose(Choices(PowerMode.Balanced, canSet: false), PowerGoal.Silence));

    [Fact]
    public void Every_change_is_explained_and_sourced()
    {
        foreach (var goal in Enum.GetValues<PowerGoal>())
            foreach (var choices in new[] { Choices(PowerMode.Balanced), Choices(PowerMode.Balanced, boost: 0), Choices(PowerMode.BestPerformance, preference: 0, minimum: 100), Choices(PowerMode.BestPerformance, applies: false, preference: 90, minimum: 0) })
                foreach (var change in Goals.Propose(choices, true, goal))
                {
                    Assert.False(string.IsNullOrEmpty(change.Why), change.Title);
                    Assert.Equal((Strings.AuditBattery, Risk.Low, change.Wanted), (change.Side, change.Request.Risk, change.Request.Argument));
                    Assert.StartsWith("https://learn.microsoft.com/", change.Request.Source);
                    Assert.True(change.Target.Accepts(change.Wanted));
                }
        foreach (var setting in new[] { "Preference", "Minimum", "Maximum", "Boost" })
            Assert.All(new[] { "PowerUp", "PowerDown" }, k => Assert.NotNull(Strings.ResourceManager.GetString(k + setting)));
    }

    private static Session Measure(bool? battery, float load, params (SensorUnit Unit, float Average)[] values) => new(DateTimeOffset.Now, DateTimeOffset.Now,
        [new(HardwareKind.Cpu, "Processeur", "CPU Total", SensorUnit.Load, 0, load, load), .. values.Select(v => new SessionValue(HardwareKind.Cpu, "Processeur", v.Unit.ToString(), v.Unit, 0, v.Average, v.Average))], [], battery);

    [Theory]
    [InlineData(60, 20, "Better")]
    [InlineData(68, 20, "Unclear")] // 2 °C d'écart : dans la marge
    [InlineData(80, 20, "Worse")]
    [InlineData(60, 30, "Unclear")] // moins chaud, mais plus de watts
    public void The_verdict_follows_the_measures(float heat, float watts, string verdict)
    {
        var result = Outcome.Compare(Measure(false, 4, (SensorUnit.Temperature, 70), (SensorUnit.Power, 20)), Measure(false, 6, (SensorUnit.Temperature, heat), (SensorUnit.Power, watts)));
        Assert.Equal(verdict, result.Verdict.ToString());
        Assert.Equal(3, result.Rows.Count);
    }

    [Fact]
    public void Measures_that_cannot_be_compared_prove_nothing()
    {
        var before = Measure(false, 4, (SensorUnit.Temperature, 70));
        string Reason(Session after, Session? from = null)
        {
            var result = Outcome.Compare(from ?? before, after);
            Assert.Equal(Verdict.Unclear, result.Verdict);
            return result.Reason;
        }
        Assert.Equal(Strings.PowerVsSource, Reason(Measure(true, 4, (SensorUnit.Temperature, 50))));
        Assert.Equal(Strings.PowerVsSource, Reason(Measure(null, 4, (SensorUnit.Temperature, 50)), Measure(null, 4, (SensorUnit.Temperature, 70))));
        Assert.Equal(Strings.PowerVsLoad, Reason(Measure(false, 20, (SensorUnit.Temperature, 50))));
        Assert.Equal(Strings.PowerVsNothing, Reason(Measure(false, 4)));
        var gaming = before with { Values = [.. before.Values, new(HardwareKind.Gpu, "Carte", "GPU Core", SensorUnit.Load, 0, 80, 99)] };
        Assert.Equal(Strings.PowerVsLoad, Reason(Measure(false, 4, (SensorUnit.Temperature, 50)), gaming)); // la carte travaillait, puis dormait
    }
}
