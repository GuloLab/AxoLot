using AxoLot.UI;

namespace AxoLot.Care;

public static class CareModule
{
    public static Page[] Pages { get; } =
    [
        new(Strings.CleanTab, Icons.Clean, Strings.Care, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Strings.Care, () => new StartupView()),
        new(Strings.DiskTab, Icons.Disk, Strings.Care, () => new DiskView()),
        new(Strings.History, Icons.History, Strings.Care, () => new HistoryView()),
    ];
}
