using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.Pulse;

/// <summary>Réglages enregistrés une seule fois et suivis par toutes les fenêtres ouvertes.</summary>
public sealed class SettingsView : ScrollViewer
{
    public SettingsView(PulseMonitor monitor)
    {
        var open = new Button { Content = Strings.SettingsOpenFolder };
        open.Click += (_, _) =>
        {
            Directory.CreateDirectory(WindowsSafety.UserData);
            Process.Start(new ProcessStartInfo(WindowsSafety.UserData) { UseShellExecute = true })?.Dispose();
        };
        Content = new StackPanel
        {
            Margin = new Thickness(24, 16, 24, 16),
            Spacing = 16,
            Children =
            {
                AxoTheme.Text(Strings.Settings, 26, weight: FontWeight.SemiBold),
                AxoTheme.Text(Strings.SettingsIntro, 13, secondary: true),
                Section(Strings.Pulse,
                    Option(monitor, Strings.PulseExpert, s => s.Expert, (s, v) => s.Expert = v),
                    Option(monitor, Strings.PulseFullAtStart, s => s.FullAtStart, (s, v) => s.FullAtStart = v),
                    Option(monitor, Strings.PulseTray, s => s.MinimizeToTray, (s, v) => s.MinimizeToTray = v),
                    AxoTheme.Text(SensorReader.IsPawnIoInstalled ? Strings.SettingsDriverOn : Strings.SettingsDriverOff, 13, secondary: true)),
                Section(Strings.SettingsData,
                    AxoTheme.Text(WindowsSafety.UserData, 13), AxoTheme.Text(Strings.SettingsDataText, 13, secondary: true), open),
                Section(SensorText.Format(Strings.SettingsAbout, typeof(SettingsView).Assembly.GetName().Version!.ToString(3)),
                    AxoTheme.Text(Strings.SettingsPrivacy, 13), AxoTheme.Text(Strings.SettingsCredits, 13, secondary: true)),
            },
        };
    }

    /// <summary>Case suivant le réglage enregistré, même s'il est changé depuis une autre fenêtre.</summary>
    internal static CheckBox Option(PulseMonitor monitor, string text, Func<PulseSettings, bool> get, Action<PulseSettings, bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = get(monitor.Settings) };
        box.IsCheckedChanged += (_, _) =>
        {
            var value = box.IsChecked == true;
            if (value != get(monitor.Settings)) monitor.Change(s => set(s, value));
        };
        monitor.SettingsChanged += () => box.IsChecked = get(monitor.Settings);
        return box;
    }

    private static Border Section(string title, params Control[] content)
    {
        var panel = new StackPanel { Spacing = 8, Children = { AxoTheme.Text(title, 16, weight: FontWeight.SemiBold) } };
        panel.Children.AddRange(content);
        return AxoTheme.Card(panel);
    }
}
