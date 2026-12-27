using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Audit d'alimentation. Les états « dix-sept » et « vingt-sept » sont ceux d'un vrai ThinkPad P16, relevés en décembre 2026.</summary>
public sealed class AuditTests
{
    private static PowerSide Side(PowerMode mode, int preference, int minimum = 5, int maximum = 100, int boost = 2, bool fromMode = false) =>
        new(mode, new([preference, preference], fromMode), new([minimum, minimum]), new([maximum, maximum]), new([boost]));

    /// <summary>17 décembre : ventilateurs à fond, plan d'AtlasOS.</summary>
    private static readonly PowerState Seventeen = new("Atlas Power Scheme", ModeApplies: false, OnBattery: false,
        Side(PowerMode.BestPerformance, 0, minimum: 100), Side(PowerMode.BestPerformance, 0), ThrottlingOff: true);

    /// <summary>27 décembre : corrigé sur secteur, oublié sur batterie.</summary>
    private static readonly PowerState TwentySeven = new("Utilisation normale", ModeApplies: true, OnBattery: false,
        Side(PowerMode.Balanced, 33, boost: 3), Side(PowerMode.BestPerformance, 33, fromMode: true), ThrottlingOff: false);

    [Fact]
    public void The_four_causes_of_a_loud_PC_are_found()
    {
        var found = Audit.Settings(Seventeen);
        Assert.Equal([Strings.AuditHighMinimum, Strings.AuditLowPreference, Strings.AuditBestMode, Strings.AuditThrottling], found.Select(f => f.Title));
        Assert.Equal($"{Strings.AuditMains} : 100 %", found[0].Proof); // la batterie, à 5 %, n'est pas accusée
        Assert.Contains($"{Strings.AuditBattery} : 0 %", found[1].Proof);
        Assert.Equal(Strings.AuditModeIdle, found[2].Why);
        Assert.All(found, f => { Assert.NotNull(f.Trust); Assert.StartsWith("https://", f.Source); });
    }

    [Fact]
    public void Once_fixed_only_the_battery_mode_remains()
    {
        var only = Assert.Single(Audit.Settings(TwentySeven));
        Assert.Equal((CheckState.Warning, Strings.AuditBestMode, $"{Strings.AuditBattery} : {Strings.AuditModeBestPerformance}"), (only.State, only.Title, only.Proof));
        Assert.Equal((true, false), (Audit.Saving(TwentySeven, TwentySeven.Mains), Audit.Saving(TwentySeven, TwentySeven.Battery!)));
        Assert.Equal("33 %" + Strings.AuditFromMode, Audit.Show(TwentySeven.Battery!.Preference));
    }

    [Fact]
    public void Limits_that_slow_the_PC_are_advice_and_a_desktop_has_no_battery()
    {
        var desktop = TwentySeven with { Mains = Side(PowerMode.Efficiency, 60, maximum: 99, boost: 0), Battery = null };
        var found = Audit.Settings(desktop);
        Assert.Equal([Strings.AuditLowMaximum, Strings.AuditNoBoost, Strings.AuditSlowMode], found.Select(f => f.Title));
        Assert.All(found, f => { Assert.Equal(CheckState.Advice, f.State); Assert.DoesNotContain(Strings.AuditBattery, f.Proof); });
    }

    [Fact]
    public void What_Windows_does_not_give_is_unavailable_never_fine()
    {
        Assert.Equal(CheckState.Unavailable, Assert.Single(Audit.Settings(null)).State);
        var blind = TwentySeven with { Mains = new(PowerMode.Unknown, new([]), new([]), new([]), new([])), Battery = null };
        Assert.Contains(Audit.Settings(blind), f => f.State == CheckState.Unavailable && f.Proof == Strings.AuditMains);
        Assert.Equal(Strings.Unavailable, Audit.Show(blind.Mains.Minimum));
        Assert.Null(Audit.Saving(blind, blind.Mains));
    }

    private static SessionValue Value(HardwareKind kind, SensorUnit unit, string name, float average, float? max = null) => new(kind, "Composant", name, unit, 0, average, max ?? average);

    private static Session Session(params SessionValue[] values) => new(DateTimeOffset.Now.AddMinutes(-2), DateTimeOffset.Now, values, []);

    private static SessionValue Load(float value) => Value(HardwareKind.Cpu, SensorUnit.Load, "CPU Total", value);

    private static SessionValue Heat(float average, float? max = null) => Value(HardwareKind.Cpu, SensorUnit.Temperature, "CPU Package", average, max);

    [Theory]
    [InlineData(3, 50, true, CheckState.Ok, "AuditCool")]
    [InlineData(3, 68, true, CheckState.Warning, "AuditWarm")]
    [InlineData(28, 90, true, CheckState.Unavailable, "AuditHeatUnclear")] // l'installation d'un logiciel ne prouve rien sur le repos
    public void Heat_is_judged_only_at_rest(float load, float heat, bool fine, CheckState state, string title)
    {
        var found = Audit.AtRest(new(Session(Load(load), Heat(heat)), [("Installateur", load)], Full: true), fine);
        Assert.Contains(found, f => f.State == state && f.Title == Strings.ResourceManager.GetString(title));
        Assert.Contains(found, f => f.Proof.Contains("Installateur"));
        Assert.Contains(found, f => f.Title == Strings.KindFans && f.State == CheckState.Unavailable);
    }

    [Fact]
    public void Warm_without_a_guilty_setting_points_elsewhere()
    {
        Finding Warm(bool fine) => Audit.AtRest(new(Session(Load(3), Heat(70)), [], Full: true), fine).Single(f => f.Title == Strings.AuditWarm);
        Assert.Equal((Strings.AuditWarmElsewhere, Strings.AuditWarmSettings), (Warm(true).Why, Warm(false).Why));
    }

    /// <summary>Sans relevés complets, seule une zone de la carte mère est lisible : elle n'est jamais prise pour le processeur.</summary>
    [Fact]
    public void A_board_zone_is_never_the_processor_temperature()
    {
        var found = Audit.AtRest(new(Session(Load(3), Value(HardwareKind.Motherboard, SensorUnit.Temperature, "Thermal Zone #0", 91)), [], Full: false), true);
        Assert.DoesNotContain(found, f => f.Proof.Contains("91"));
        Assert.Contains(found, f => f.State == CheckState.Unavailable && f.Proof == Strings.CheckNeedsFull);
    }

    /// <summary>Relevé sur un vrai portable : 29 W à 0 % de charge. Endormie, la carte n'est pas lue : seule une carte restée éveillée est signalée.</summary>
    [Fact]
    public void Only_a_card_that_stays_awake_for_nothing_is_reported()
    {
        SessionValue Gpu(string card, SensorUnit unit, string name, float value) => new(HardwareKind.Gpu, card, name, unit, 0, value, value);
        SessionValue[] nvidia = [Gpu("NVIDIA RTX", SensorUnit.Load, "GPU Core", 0), Gpu("NVIDIA RTX", SensorUnit.Power, "GPU Package", 29)];
        Finding? Awake(double share, params SessionValue[] values) => Audit.AtRest(new(Session([Load(3), .. values]), [], Full: true, share), true).SingleOrDefault(f => f.Title == Strings.AuditGpuAwake);
        SessionValue[] both = [Gpu("Intel UHD", SensorUnit.Load, "D3D 3D", 1), .. nvidia];
        Assert.Equal((CheckState.Advice, Confidence.Low), (Awake(0.9, both)?.State, Awake(0.9, both)?.Trust));
        Assert.Null(Awake(0.2, both)); // réveillée un instant, puis rendormie
        Assert.Null(Awake(1, nvidia)); // seule carte du PC : elle gère l'écran et ne dort pas
    }

    [Fact]
    public void A_session_shows_only_the_limits_reached()
    {
        var hot = Audit.InUse(Session(Load(90), Heat(80, 97), Value(HardwareKind.Gpu, SensorUnit.Temperature, "GPU Core", 70, 80), Value(HardwareKind.Gpu, SensorUnit.Flag, "Limited By Temperature", 0.25f, 1)));
        Assert.Equal([CheckState.Warning, CheckState.Ok, CheckState.Warning], hot.Select(f => f.State));
        Assert.Contains("25 %", hot[2].Proof);
        Assert.Equal([CheckState.Ok], Audit.InUse(Session(Load(90), Heat(80, 85))).Select(f => f.State));
        Assert.Contains(Audit.InUse(Session(Load(90))), f => f.State == CheckState.Unavailable && f.Proof == Strings.AuditNotRecorded);
    }

    /// <summary>Les valeurs du plan de ce PC, comparées à l'outil de Windows. Lecture seule.</summary>
    [Fact]
    public void The_plan_is_read_like_powercfg_does()
    {
        var power = PowerReader.Read()!;
        Assert.NotEmpty(power.Plan);
        (int Mains, int Battery) Tool(string setting)
        {
            using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), ["/qh", "SCHEME_CURRENT", "SUB_PROCESSOR", setting]) { RedirectStandardOutput = true, CreateNoWindow = true })!;
            var values = Regex.Matches(tool.StandardOutput.ReadToEnd(), "0x([0-9a-f]{8})").Select(m => int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
            return (values[^2], values[^1]);
        }
        foreach (var (setting, value) in new (string, Func<PowerSide, PowerValue>)[] { ("PERFEPP", s => s.Preference), ("PROCTHROTTLEMIN", s => s.Minimum), ("PROCTHROTTLEMAX", s => s.Maximum), ("PERFBOOSTMODE", s => s.Boost) })
        {
            var (mains, battery) = Tool(setting);
            if (!value(power.Mains).FromMode) Assert.Equal(mains, value(power.Mains).Values[0]);
            if (power.Battery is { } side && !value(side).FromMode) Assert.Equal(battery, value(side).Values[0]);
        }
    }

    [Fact]
    public void Each_kind_of_core_has_its_own_setting() =>
        Assert.Equal("36687f9e-e3a5-4dbf-b1dc-15eb381c6864", PowerReader.SettingId(PowerSetting.Preference, 1).ToString());
}
