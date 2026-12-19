using Avalonia.Controls;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Outils de réparation de Microsoft, dans l'ordre conseillé, avec leur rapport complet.</summary>
public sealed class RepairView : ActionView
{
    private const string SystemFiles = "https://support.microsoft.com/topic/use-the-system-file-checker-tool-to-repair-missing-or-corrupted-system-files-79aa86cb-ca52-166a-92a3-966e85d4094e";
    private const string Disk = "https://learn.microsoft.com/windows-server/administration/windows-commands/chkdsk";
    private const string Network = "https://support.microsoft.com/windows/fix-wi-fi-connection-issues-in-windows-9424a1f7-6a3b-65a6-4d78-7f07eee84d2c";
    private const string Updates = "https://learn.microsoft.com/troubleshoot/windows-client/installing-updates-features-roles/additional-resources-for-windows-update";

    private sealed record Tool(RepairTool Id, string Icon, string Group, Risk Risk, string Source);

    private static readonly Tool[] Tools =
    [
        new(RepairTool.RestorePoint, Icons.Undo, Strings.RepairBefore, Risk.Low, "https://learn.microsoft.com/windows/win32/sr/createrestorepoint-systemrestore"),
        new(RepairTool.ExportDrivers, Icons.Archive, Strings.RepairBefore, Risk.Low, "https://learn.microsoft.com/windows-hardware/drivers/devtest/pnputil-command-syntax"),
        new(RepairTool.WindowsImage, Icons.Windows, Strings.RepairWindows, Risk.Medium, SystemFiles),
        new(RepairTool.SystemFiles, Icons.Wrench, Strings.RepairWindows, Risk.Medium, SystemFiles),
        new(RepairTool.DiskScan, Icons.Disk, Strings.RepairDisk, Risk.Low, Disk),
        new(RepairTool.DiskFix, Icons.Disk, Strings.RepairDisk, Risk.Medium, Disk),
        new(RepairTool.Trim, Icons.Disk, Strings.RepairDisk, Risk.Low, Trim.Source),
        new(RepairTool.Winsock, Icons.Network, Strings.RepairNetwork, Risk.Medium, Network),
        new(RepairTool.TcpIp, Icons.Network, Strings.RepairNetwork, Risk.High, Network),
        new(RepairTool.VirusScan, Icons.Shield, Strings.VirusGroup, Risk.Low, Antivirus),
    ];

    private const string Antivirus = "https://learn.microsoft.com/defender-endpoint/command-line-arguments-microsoft-defender-antivirus";

    private readonly StackPanel _report = new() { Spacing = 10, IsVisible = false }, _trim = new() { Spacing = 8 };
    private readonly bool _showTrim;

    /// <param name="shown">Outils de cet écran : réparation, récupération, ou antivirus dans l'écran Sécurité.</param>
    public RepairView(ScreenTitle? title, string intro, params RepairTool[] shown) : base(title, intro)
    {
        Children.Add(AxoTheme.Scroll(new StackPanel { Spacing = 16, Children = { _report, List } }));
        if (shown.Contains(RepairTool.SystemFiles)) // un seul bouton pour créer un point : il est dans Récupération
            List.Children.Add(Row(Icons.Undo, "AxoAccent", Strings.ToolRestorePoint, Strings.RepairFirst, Action(Strings.RecoveryOpen, Strings.RecoveryTab, () => AxoApp.Open(Strings.RecoveryTab))));
        foreach (var group in Tools.Where(t => shown.Contains(t.Id)).GroupBy(t => t.Group))
        {
            List.Children.Add(Section(group.Key));
            if (group.Key == Strings.RepairDisk) List.Children.Add(AxoTheme.Text(Strings.DiskCareIntro, 13, secondary: true));
            if (group.Key == Strings.RepairNetwork) List.Children.Add(AxoTheme.Text(Strings.NetworkIntro, 13, secondary: true));
            foreach (var tool in group)
            {
                if (tool.Id == RepairTool.Trim) // une ligne par SSD, avec son état
                {
                    _showTrim = true;
                    List.Children.Add(_trim);
                    continue;
                }
                var name = CareText.Get($"Tool{tool.Id}");
                List.Children.Add(Row(tool.Icon, "AxoAccent", name, CareText.Get($"Tool{tool.Id}Text"), Action(Strings.RepairRun, name, () => Run(() => LaunchAsync(tool, name, Targets(tool.Id))))));
            }
            if (group.Key == Strings.RepairWindows) // seul élément réversible de cet écran : l'ancien cache est gardé
                List.Children.Add(Row(Icons.Update, "AxoAccent", Strings.ToolUpdateCache, Strings.ToolUpdateCacheText,
                    Action(Strings.RepairRun, Strings.ToolUpdateCache, () => Run(() => ApplyAsync(
                        [new(ActionKind.ResetUpdateCache, "Windows Update", null, Strings.ToolUpdateCache, Risk.Medium, Updates)],
                        admin: true, Strings.ToolUpdateCache + "\n" + Strings.ToolUpdateCacheText)))));
        }
        if (shown.Contains(RepairTool.VirusScan))
            List.Children.Add(Row(Icons.Windows, "AxoAccent", Strings.VirusWindows, Strings.VirusWindowsText, Action(Strings.RecoveryOpen, Strings.VirusWindows, () => Open("windowsdefender://threat"))));
        if (!shown.Contains(RepairTool.ExportDrivers)) return;
        List.Children.Add(Section(Strings.RecoveryBack));
        List.Children.Add(Row(Icons.History, "AxoAccent", Strings.RecoveryJournal, Strings.RecoveryJournalText, Action(Strings.RecoveryOpen, Strings.RecoveryJournal, () => AxoApp.Open(Strings.History))));
        List.Children.Add(Row(Icons.Windows, "AxoAccent", Strings.RecoveryWindows, Strings.RecoveryWindowsText, Action(Strings.RecoveryOpen, Strings.RecoveryWindows, () => Open("ms-settings:recovery"))));
    }

    protected override async Task LoadAsync()
    {
        if (!_showTrim) return;
        var drives = await Task.Run(Trim.Read);
        _trim.Children.Clear();
        var tool = Tools.Single(t => t.Id == RepairTool.Trim);
        foreach (var d in drives)
        {
            var name = CareText.Format(Strings.ToolTrimOf, d.Drive);
            var on = d is { Supported: true, Enabled: true };
            var state = d.Supported switch { null => Strings.TrimUnknown, false => Strings.TrimMissing, true => d.Enabled ? Strings.TrimOn : Strings.TrimOff };
            var last = d.Last is { } time ? CareText.Format(Strings.TrimLast, time.LocalDateTime) : Strings.TrimNever;
            var run = Action(Strings.RepairRun, name, () => Run(() => LaunchAsync(tool, Strings.ToolTrim, [$"{tool.Id} {d.Drive}"])));
            run.IsVisible = d.Supported == true;
            _trim.Children.Add(Row(on ? Icons.Ok : Icons.Info, on ? "AxoStatusReversible" : "AxoStatusPartial", name, d.Supported == true ? state + " " + last + "\n" + Strings.TrimText : state, run));
        }
    }

    private static string[] Targets(RepairTool tool) => tool switch
    {
        RepairTool.DiskScan => [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS").Select(d => $"{tool} {d.Name[..2]}")],
        RepairTool.DiskFix => [$"{tool} {Environment.SystemDirectory[..2].ToUpperInvariant()}"],
        _ => [tool.ToString()],
    };

    private async Task<string?> LaunchAsync(Tool tool, string name, string[] targets)
    {
        string? message = null;
        var results = await ApplyAsync([.. targets.Select(t => new ActionRequest(ActionKind.RunTool, t, null, t.Contains(' ') ? $"{name} ({t[^2..]})" : name, tool.Risk, tool.Source))],
            admin: true, name + "\n" + CareText.Get($"Tool{tool.Id}Text") + "\n\n" + Strings.RepairWarning, text => message = text);
        if (results is not null) Show(results);
        return message;
    }

    private void Show(IReadOnlyList<JournalEntry> results)
    {
        _report.Children.Clear();
        foreach (var entry in results.Where(r => File.Exists(r.Backup)))
        {
            var text = new SelectableTextBlock { Text = File.ReadAllText(entry.Backup!).Trim(), FontFamily = AxoTheme.CodeFont, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            _report.Children.Add(AboutView.Section(CareText.Format(Strings.RepairReport, entry.Request.Description), text));
        }
        _report.IsVisible = _report.Children.Count > 0;
    }
}
