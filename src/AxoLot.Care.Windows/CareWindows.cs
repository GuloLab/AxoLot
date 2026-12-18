using AxoLot.UI;

namespace AxoLot.Care;

public static class CareWindows
{
    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
        new(Strings.ProgramsTab, Icons.App, Menus.Software, () => new ProgramsView()),
        new(Strings.UpdatesTab, Icons.Update, Menus.Software, () => new UpdatesView()),
        new(Strings.DiskTab, Icons.Disk, Menus.Storage, () => new DiskView()),
        new(Strings.DupTab, Icons.Copy, Menus.Storage, () => new DuplicatesView()),
        new(Strings.RepairTab, Icons.Wrench, Menus.Storage, () => new RepairView()),
        new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
        new(Strings.SecurityTab, Icons.Shield, Menus.Protection, () => new SecurityView()),
        new(Strings.PrivacyTab, Icons.Private, Menus.Protection, () => new PrivacyView()),
        new(Strings.SystemTab, Icons.Expert, Menus.Protection, () => new SystemView()),
    ];
}
