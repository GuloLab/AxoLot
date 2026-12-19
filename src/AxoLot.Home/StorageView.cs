using Avalonia.Controls;
using AxoLot.Care;
using AxoLot.Core;
using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

/// <summary>Place libre relevée une fois par jour, quand AxoLot s'ouvre ou qu'une analyse planifiée tourne.</summary>
internal static class StorageLog
{
    private const double Gigabyte = 1L << 30;

    private static string Key(string drive) => $"disk:{drive}:free";

    public static void Record(IEnumerable<DriveInfo> drives, DateTimeOffset now)
    {
        using var log = new WearLog(HomeModule.UserData);
        foreach (var drive in drives) log.Record(now, Key(drive.Name), drive.TotalFreeSpace / Gigabyte);
    }

    public static List<WearPoint> Read(string drive)
    {
        using var log = new WearLog(HomeModule.UserData);
        return log.Read(Key(drive));
    }

    /// <summary>Écart en Go avec le relevé le plus proche de cette date, s'il y en a un à moins d'un quart de la durée.</summary>
    internal static double? Change(IReadOnlyList<WearPoint> points, int days)
    {
        if (points.Count < 2) return null;
        var wanted = points[^1].Time.AddDays(-days);
        var then = points.MinBy(p => Math.Abs((p.Time - wanted).TotalDays));
        return Math.Abs((then.Time - wanted).TotalDays) <= days / 4.0 ? points[^1].Value - then.Value : null;
    }
}

/// <summary>Évolution de la place libre de chaque disque. Lecture seule.</summary>
public sealed class StorageView : ActionView
{
    /// <param name="part">Vrai dans Espace disque, sous Windows.</param>
    public StorageView(bool part = false) : base(part ? default(ScreenTitle?) : new ScreenTitle(Strings.StorageTab), Strings.StorageIntro) => Children.Add(AxoTheme.Scroll(List));

    protected override async Task LoadAsync()
    {
        var drives = await Task.Run(() =>
        {
            var found = HomeModule.Platform.Drives().ToList();
            StorageLog.Record(found, DateTimeOffset.Now);
            return found.Select(d => (Name: HomeModule.Label(d), d.TotalFreeSpace, d.TotalSize, Points: StorageLog.Read(d.Name))).ToList();
        });
        List.Children.Clear();
        foreach (var (name, free, total, points) in drives)
        {
            var changes = new[] { 7, 30, 90 }.Select(days => StorageLog.Change(points, days) is { } change
                ? CareText.Format(Strings.StorageChange, days, (change < 0 ? "−" : "+") + CareText.Size((long)(Math.Abs(change) * (1L << 30)))) : null).OfType<string>().ToList();
            var since = points[0].Time.LocalDateTime;
            List.Children.Add(Row(Icons.Disk, "AxoAccent", CareText.Format(Strings.DiskDrive, name, CareText.Size(free), CareText.Size(total)),
                changes.Count > 0 ? string.Join(" · ", changes) : CareText.Format(Strings.StorageWait, since, points.Count)));
            if (points.Count < 2) continue;
            var chart = new SensorChart { Height = 140 };
            chart.Show(name, [.. points.Select(p => new SeriesPoint(p.Time, (float)p.Value, (float)p.Value, (float)p.Value))], points[^1].Time - points[0].Time, SensorUnit.Data, null, points[^1].Time);
            List.Children.Add(AxoTheme.Card(chart));
        }
    }
}
