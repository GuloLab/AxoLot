using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

internal sealed record SsdWear(SsdHealth Health, List<WearPoint> Used, List<WearPoint> Written);

/// <param name="Capacity">Capacité à pleine charge, en % de la capacité d'origine.</param>
internal sealed record BatteryWear(BatteryHealth Health, List<WearPoint> Capacity);

/// <param name="Result">null : moins de 60 jours d'historique.</param>
internal sealed record CoolingWear(string Hardware, List<((int From, int To) Load, Comparison Result)>? Result, DateTimeOffset First);

internal sealed record WearSheet(List<SsdWear> Ssds, List<BatteryWear> Batteries, List<CoolingWear>? Cooling, DateTimeOffset Now);

internal sealed record WearLine(string Icon, string Color, string Title, string Details, string Badge);

/// <summary>Lit l'usure, garde le relevé du jour, puis calcule les tendances. Lecture seule, sans droits admin.</summary>
internal static class WearData
{
    public static WearSheet Read(DateTimeOffset now, bool cooling = true)
    {
        var ssds = HomeModule.Platform.Ssds();
        var batteries = HomeModule.Platform.Batteries();
        using var log = new WearLog(HomeModule.UserData);
        var ssdWear = ssds.Select(s =>
        {
            var key = "ssd:" + (s.Serial.Length > 0 ? s.Serial : s.Name);
            log.Record(now, key + ":used", s.Used);
            log.Record(now, key + ":written", s.WrittenTb);
            return new SsdWear(s, log.Read(key + ":used"), log.Read(key + ":written"));
        }).ToList();
        var batteryWear = batteries.Select(b =>
        {
            var key = "battery:" + b.Name + ":capacity";
            log.Record(now, key, 100.0 * b.Full / b.Design);
            // Historique de Windows, une valeur par semaine, complété par les relevés d'AxoLot.
            return new BatteryWear(b, [.. b.History.Select(w => new WearPoint(w.Time, 100.0 * w.Full / w.Design)), .. log.Read(key)]);
        }).ToList();
        return new(ssdWear, batteryWear, cooling ? Cooling(now) : null, now);
    }

    private static List<CoolingWear> Cooling(DateTimeOffset now)
    {
        var series = SensorArchive.Minutes(HomeModule.UserData, now - TimeSpan.FromDays(90), now, CrashView.Wanted);
        return [.. from temperature in series.Where(s => s.Unit == SensorUnit.Temperature)
            let load = series.Find(s => s.Unit == SensorUnit.Load && s.Hardware == temperature.Hardware)
            where load is not null
            select new CoolingWear(temperature.Hardware, Wear.Cooling(temperature.Points, load.Points, now), temperature.Points.Min(p => p.Time))];
    }

    /// <summary>Seuls les signaux définis par la norme NVMe déclenchent un avertissement. La batterie n'a pas de seuil reconnu : elle est seulement décrite.</summary>
    internal static IEnumerable<Check> Checks(WearSheet sheet)
    {
        if (sheet.Ssds.Count == 0) yield return new(CheckState.Unavailable, Strings.WearSsdNone, CareText.Os("WearSsdNoneText"), Destination.Wear);
        foreach (var s in sheet.Ssds.Select(s => s.Health))
        {
            var proof = Facts(s) + "\n" + CareText.Format(Strings.WearSourceLine, SsdHealth.Source);
            yield return Failing(s) ? new(CheckState.Important, CareText.Format(Strings.WearSsdFailing, s.Name), proof + "\n" + Strings.WearBackup, Destination.Wear)
                : s.Used >= 100 ? new(CheckState.Warning, CareText.Format(Strings.WearSsdWorn, s.Name), proof, Destination.Wear)
                : new(CheckState.Ok, CareText.Format(Strings.WearSsdOk, s.Name), proof, Destination.Wear);
        }
        foreach (var b in sheet.Batteries)
            yield return new(CheckState.Ok, CareText.Format(Strings.WearBatteryTitle, Percent(b.Health)), Capacity(b.Health), Destination.Wear);
    }

    /// <summary>Bit 0 de l'avertissement critique : réserve sous le seuil. Les autres : fiabilité, lecture seule, sauvegarde de secours.</summary>
    private static bool Failing(SsdHealth s) => s.Critical != 0 || s.Spare < s.SpareThreshold;

    internal static List<WearLine> Lines(WearSheet sheet)
    {
        var lines = new List<WearLine>();
        foreach (var (s, used, written) in sheet.Ssds)
        {
            var details = Facts(s) + "\n";
            if (Wear.Trend(used) is { } trend)
            {
                details += CareText.Format(Strings.WearSsdTrend, trend.PerYear, Math.Max(0, trend.Last + trend.PerYear), Basis(trend));
                if (Wear.Trend(written) is { } w) details += " " + CareText.Format(Strings.WearWrittenTrend, w.PerYear);
            }
            else details += Waiting(used, sheet.Now);
            var (color, badge) = Failing(s) ? ("AxoStatusIrreversible", Strings.WearBadgeFailing)
                : s.Used >= 100 ? ("AxoStatusPartial", Strings.WearBadgeWorn) : ("AxoStatusReversible", Strings.WearBadgeOk);
            lines.Add(new(Icons.Disk, color, s.Name, details, badge));
        }
        if (sheet.Ssds.Count == 0) lines.Add(new(Icons.Disk, "AxoTextSecondary", Strings.WearSsdNone, CareText.Os("WearSsdNoneText"), Strings.Unavailable));
        foreach (var (b, capacity) in sheet.Batteries)
        {
            var details = Capacity(b) + "\n" + (Wear.Trend(capacity) is { } trend
                ? CareText.Format(Strings.WearBatteryTrend, trend.PerYear, Math.Max(0, trend.Last + trend.PerYear), Basis(trend))
                : Waiting(capacity, sheet.Now));
            lines.Add(new(Icons.Battery, "AxoPulseCyan", CareText.Format(Strings.WearBattery, b.Name), details, Percent(b)));
        }
        if (sheet.Cooling is null) return lines;
        foreach (var c in sheet.Cooling)
        {
            var title = CareText.Format(Strings.WearCooling, SensorText.Name(c.Hardware));
            if (c.Result is null)
            {
                lines.Add(new(Icons.Temperature, "AxoTextSecondary", title,
                    CareText.Format(Strings.WearCoolingWait, c.First.LocalDateTime, (c.First + Wear.Enough).LocalDateTime), Strings.WearBadgeWait));
                continue;
            }
            var bands = c.Result.Select(r => CompareView.Line(Icons.Temperature, "", r.Result, d => SensorText.Value(SensorUnit.Temperature, (float)d), ""))
                .Zip(c.Result, (l, r) => CareText.Format(Strings.WearCoolingBand, r.Load.From, Math.Min(r.Load.To, 100), l.Before, l.After, l.Delta ?? Strings.CompareNothing));
            lines.Add(new(Icons.Temperature, "AxoAccent", title, string.Join("\n", bands) + "\n" + Strings.WearCoolingNote, Strings.WearBadgeMeasured));
        }
        if (sheet.Cooling.Count == 0) lines.Add(new(Icons.Temperature, "AxoTextSecondary", Strings.CompareNoTemperature, Strings.CompareNoTemperatureText, Strings.Unavailable));
        return lines;
    }

    private static string Facts(SsdHealth s) =>
        CareText.Format(Strings.WearSsdFacts, s.Used, s.Spare, s.SpareThreshold, s.WrittenTb, s.Hours, s.MediaErrors);

    private static string Percent(BatteryHealth b) => CareText.Format(Strings.WearPercent, 100.0 * b.Full / b.Design);

    private static string Capacity(BatteryHealth b) =>
        CareText.Format(Strings.WearBatteryFacts, b.Full, 100.0 * b.Full / b.Design, b.Design, b.Cycles?.ToString("N0", null) ?? Strings.Unavailable)
        + (b.Full > b.Design ? " " + Strings.WearBatteryNew : "");

    private static string Basis(WearTrend t) => CareText.Format(Strings.WearBasis, t.Count, t.From.LocalDateTime, t.To.LocalDateTime);

    private static string Waiting(List<WearPoint> points, DateTimeOffset now) =>
        CareText.Format(Strings.WearWait, Wear.ReadyOn(points, now).LocalDateTime, points.Count);
}

/// <summary>Tendances d'usure : SSD, batterie, refroidissement. Aucun pronostic sans 60 jours de relevés.</summary>
public sealed class WearView : ActionView
{
    public WearView() : base(Strings.WearTitle, Strings.WearIntro) => Children.Add(AxoTheme.Scroll(List));

    protected override async Task LoadAsync()
    {
        var sheet = await Task.Run(() => WearData.Read(DateTimeOffset.Now));
        List.Children.Clear();
        foreach (var line in WearData.Lines(sheet)) List.Children.Add(Row(line.Icon, line.Color, line.Title, line.Details, AxoTheme.Badge(line.Badge, line.Color)));
        List.Children.Add(AxoTheme.Text(OperatingSystem.IsWindows()
            ? CareText.Format(Strings.WearSources, SsdHealth.Source, HomeModule.Platform.BatterySource) : CareText.Format(Strings.WearSourceLine, HomeModule.Platform.BatterySource), 12, secondary: true));
    }
}
