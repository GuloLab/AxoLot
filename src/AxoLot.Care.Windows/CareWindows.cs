using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

public static class CareWindows
{
    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
        new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
        new(Strings.RegTab, Icons.Archive, Menus.Clean, () => new RegistryCleanView()),
        new(Strings.SecurityTab, Icons.Shield, Menus.Protection, () => new SecurityView()),
        new(Strings.PrivacyTab, Icons.Private, Menus.Protection, () => new PrivacyView()),
        new(Strings.UpdatesTab, Icons.Update, Menus.Software, () => new UpdatesView()),
        new(Strings.SystemDrivers, Icons.Cpu, Menus.Software, () => new DriversView()),
        new(Strings.ProgramsTab, Icons.Trash, Menus.Software, () => new ProgramsView()),
        new(Strings.DiskTab, Icons.Disk, Menus.Storage, () => new DiskView()),
        new(Strings.BigTab, Icons.File, Menus.Storage, () => new DiskView(filesOnly: true)),
        new(Strings.DupTab, Icons.Copy, Menus.Storage, () => new DuplicatesView()),
        new(Strings.ShredTab, Icons.Trash, Menus.Storage, () => new ShredderView()),
        new(Strings.DiskCareTab, Icons.Wrench, Menus.Storage, () => new RepairView(Strings.DiskCareTab, Strings.DiskCareIntro, RepairTool.DiskScan, RepairTool.DiskFix)),
        new(Strings.RepairTab, Icons.Wrench, Menus.System, () => new RepairView(Strings.RepairTitle, Strings.RepairIntro, RepairTool.RestorePoint, RepairTool.WindowsImage, RepairTool.SystemFiles)),
        new(Strings.RepairNetwork, Icons.Network, Menus.System, () => new RepairView(Strings.NetworkTitle, Strings.NetworkIntro, RepairTool.Winsock, RepairTool.TcpIp)),
        new(Strings.SystemServices, Icons.Expert, Menus.System, () => new SystemView(tasks: false)),
        new(Strings.SystemTasks, Icons.Clock, Menus.System, () => new SystemView(tasks: true)),
        new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
        new(Strings.RecoveryTab, Icons.Undo, Menus.Activity, () => new RepairView(Strings.RecoveryTitle, Strings.RecoveryIntro, RepairTool.RestorePoint, RepairTool.ExportDrivers)),
    ];
}
