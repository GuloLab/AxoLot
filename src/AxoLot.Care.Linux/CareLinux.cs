using AxoLot.UI;

namespace AxoLot.Care;

public static class CareLinux
{
    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
        new(Strings.UpdatesTab, Icons.Update, Menus.Software, () => new LinuxUpdatesView()),
        new(Strings.SpaceTab, Icons.Package, Menus.Clean, () => new LinuxSpaceView()),
        new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
    ];
}
