using AxoLot.UI;

namespace AxoLot.Care;

public static class CareLinux
{
    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Strings.Care, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Strings.Care, () => new StartupView()),
        new(Strings.UpdatesTab, Icons.Update, Strings.Care, () => new LinuxUpdatesView()),
        new(Strings.SpaceTab, Icons.Package, Strings.Care, () => new LinuxSpaceView()),
        new(Strings.History, Icons.History, Strings.Care, () => new HistoryView()),
    ];
}
