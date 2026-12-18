using AxoLot.UI;

namespace AxoLot.Care;

public static class CareWindows
{
    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Strings.Care, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Strings.Care, () => new StartupView()),
        new(Strings.ProgramsTab, Icons.App, Strings.Care, () => new ProgramsView()),
        new(Strings.UpdatesTab, Icons.Update, Strings.Care, () => new UpdatesView()),
        new(Strings.DiskTab, Icons.Disk, Strings.Care, () => new DiskView()),
        new(Strings.DupTab, Icons.Copy, Strings.Care, () => new DuplicatesView()),
        new(Strings.RepairTab, Icons.Wrench, Strings.Care, () => new RepairView()),
        new(Strings.History, Icons.History, Strings.Care, () => new HistoryView()),
        new(Strings.SecurityTab, Icons.Shield, Strings.Protection, () => new SecurityView()),
        new(Strings.PrivacyTab, Icons.Private, Strings.Protection, () => new PrivacyView()),
        new(Strings.SystemTab, Icons.Expert, Strings.Protection, () => new SystemView()),
    ];
}
