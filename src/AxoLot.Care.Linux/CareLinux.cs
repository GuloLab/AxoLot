using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using AxoLot.UI;

namespace AxoLot.Care;

public static class CareLinux
{
    /// <summary>Après sa mise à jour : la nouvelle version s'ouvre, l'ancienne se ferme avec son processus admin.</summary>
    public static void Reopen()
    {
        Process.Start(Environment.ProcessPath!)?.Dispose();
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    public static Page[] Pages =>
    [
        new(Strings.CleanTab, Icons.Clean, Menus.Clean, () => new CleaningView()),
        new(Strings.QuarTab, Icons.Archive, Menus.Clean, () => new QuarantineView()),
        new(Strings.StartupTab, Icons.Startup, Menus.Clean, () => new StartupView()),
        new(Strings.UpdatesTab, Icons.Update, Menus.Software, () => new LinuxUpdatesView()),
        new(Strings.SpaceTab, Icons.Package, Menus.Clean, () => new LinuxSpaceView()),
        new(Strings.History, Icons.History, Menus.Activity, () => new HistoryView()),
    ];
}
