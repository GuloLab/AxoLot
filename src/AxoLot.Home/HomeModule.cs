using AxoLot.Pulse;
using AxoLot.UI;

namespace AxoLot.Home;

public static class HomeModule
{
    /// <summary>Écrans qui croisent maintenance et monitoring : ils n'existent que dans AxoLot.</summary>
    public static Page[] Understand =>
    [
        new(Strings.TimelineTab, Icons.Clock, Strings.Understand, () => new TimelineView()),
        new(Strings.CrashTab, Icons.Warning, Strings.Understand, () => new CrashView(PulseModule.Host)),
        new(Strings.CompareTab, Icons.Gauge, Strings.Understand, () => new CompareView()),
        new(Strings.WearTab, Icons.Trend, Strings.Understand, () => new WearView()),
        new(Strings.ReportTab, Icons.File, Strings.Understand, () => new HealthReportView(PulseModule.Host)),
    ];

    public static Page Page => new(Strings.Home, Icons.Home, null, () => new HomeView(PulseModule.Host));
}
