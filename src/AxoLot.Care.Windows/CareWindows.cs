using Avalonia.Controls;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

public static class CareWindows
{
    /// <param name="freeSpace">Évolution de la place libre, quand le programme la suit.</param>
    public static AxoLot.UI.Page[] Pages(Func<Control>? freeSpace = null) =>
    [
        new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
        new(Strings.QuarTab, Icons.Archive, Menus.Clean, () => new QuarantineView()),
        new(Strings.WinSpaceTab, Icons.Windows, Menus.Clean, () => new WindowsSpaceView()),
        new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
        new(Strings.RegTab, Icons.Archive, Menus.Clean, () => new RegistryCleanView()),
        new(Strings.EmptyTab, Icons.Folder, Menus.Clean, () => new EmptyFoldersView()),
        new(Strings.CustomTab, Icons.File, Menus.Clean, () => new CustomFoldersView()),
        new(Strings.ContextTab, Icons.App, Menus.Clean, () => new ContextMenuView()),
        new(Strings.SecurityTab, Icons.Shield, Menus.Protection, () => new SecurityView()),
        new(Strings.PrivacyTab, Icons.Private, Menus.Protection, () => new PrivacyView(new(Strings.PrivacyTab, Strings.PrivacyTitle), Strings.PrivacyIntro, PrivacySetting.All)),
        new(Strings.HardenTab, Icons.Expert, Menus.Protection, () => new PrivacyView(new(Strings.HardenTab, Strings.HardenTitle), Strings.HardenIntro, PrivacySetting.Hardening)),
        new(Strings.FirewallTab, Icons.Network, Menus.Protection, () => new FirewallView()),
        new(Strings.UpdatesTab, Icons.Update, Menus.Software, () => new UpdatesView()),
        new(Strings.VersionTab, Icons.Windows, Menus.Software, () => new WindowsVersionView()),
        new(Strings.SystemDrivers, Icons.Cpu, Menus.Software, () => new DriversView()),
        new(Strings.ProgramsTab, Icons.Trash, Menus.Software, () => new ProgramsView()),
        new(Strings.AppsTab, Icons.Package, Menus.Software, () => new StoreAppsView()),
        new(Strings.DiskTab, Icons.Disk, Menus.Storage, () => new DiskView(freeSpace?.Invoke())),
        new(Strings.DupTab, Icons.Copy, Menus.Storage, () => new DuplicatesView()),
        new(Strings.ShredTab, Icons.Trash, Menus.Storage, () => new ShredderView()),
        new(Strings.RepairTab, Icons.Wrench, Menus.System, () => new RepairView(new ScreenTitle(Strings.RepairTab), Strings.RepairIntro,
            RepairTool.WindowsImage, RepairTool.SystemFiles, RepairTool.DiskScan, RepairTool.DiskFix, RepairTool.Trim, RepairTool.Winsock, RepairTool.TcpIp)),
        new(Strings.SystemServices, Icons.Expert, Menus.System, () => new SystemView(tasks: false)),
        new(Strings.SystemTasks, Icons.Clock, Menus.System, () => new SystemView(tasks: true)),
        new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
        new(Strings.RecoveryTab, Icons.Undo, Menus.Activity, () => new RepairView(new ScreenTitle(Strings.RecoveryTab, Strings.RecoveryTitle), Strings.RecoveryIntro, RepairTool.RestorePoint, RepairTool.ExportDrivers)),
    ];
}
