using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>Réglages enregistrés une seule fois et suivis par toutes les fenêtres ouvertes.</summary>
public sealed class SettingsView : DockPanel
{
    public SettingsView(PulseMonitor monitor, params Control[] extra)
    {
        var data = monitor.Platform.UserData;
        Directory.CreateDirectory(data);
        var open = AxoTheme.OpenButton(Strings.SettingsOpenFolder, data, Icons.Folder);
        var tray = Option(monitor, Strings.PulseTray, Strings.SettingsTrayText, s => s.MinimizeToTray, (s, v) => s.MinimizeToTray = v);
        tray.IsVisible = PulseHost.HasTray;
        var path = AxoTheme.Text(data, 13);
        path.FontFamily = AxoTheme.CodeFont;
        var header = AxoTheme.Header(Strings.Settings, AxoTheme.Text(Strings.SettingsIntro, 13, secondary: true));
        SetDock(header, Dock.Top);
        Children.Add(header);
        var sections = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                AboutView.Section(Strings.Pulse,
                    AxoTheme.Text(monitor.Platform.Full is not { } full ? Strings.PulseKernel : full.DriverInstalled() ? Strings.SettingsDriverOn : Strings.SettingsDriverOff, 13, secondary: true),
                    tray,
                    Option(monitor, Strings.SettingsBlackBox, Strings.SettingsBlackBoxText, s => s.BlackBox, (s, v) => s.BlackBox = v)),
                AboutView.Section(Strings.SettingsData, path, AxoTheme.Text(Strings.SettingsDataText, 13, secondary: true), open),
                AboutView.Card(),
            },
        };
        sections.Children.InsertRange(1, extra);
        Children.Add(AxoTheme.Scroll(sections));
    }

    /// <summary>Interrupteur suivant le réglage enregistré, même s'il est changé depuis une autre fenêtre.</summary>
    private static DockPanel Option(PulseMonitor monitor, string text, string note, Func<PulseSettings, bool> get, Action<PulseSettings, bool> set)
    {
        var toggle = new ToggleSwitch { IsChecked = get(monitor.Settings), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        AutomationProperties.SetName(toggle, text);
        toggle.IsCheckedChanged += (_, _) =>
        {
            var value = toggle.IsChecked == true;
            if (value != get(monitor.Settings)) monitor.Change(s => set(s, value));
        };
        monitor.SettingsChanged += () => toggle.IsChecked = get(monitor.Settings);
        SetDock(toggle, Dock.Right);
        return new() { Children = { toggle, new StackPanel { Spacing = 2, Children = { AxoTheme.Text(text), AxoTheme.Text(note, 12, secondary: true) } } } };
    }
}
