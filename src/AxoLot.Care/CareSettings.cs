using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Réglages de la maintenance : mode simulation.</summary>
public static class CareSettings
{
    public static Border Simulation()
    {
        var toggle = new ToggleSwitch { IsChecked = CareModule.Platform.Simulation.On, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, Strings.SimulationTitle);
        toggle.IsCheckedChanged += (_, _) =>
        {
            CareModule.Platform.Simulation.On = toggle.IsChecked == true;
            ShowNotice();
        };
        return AboutView.Section(Strings.SimulationTitle, Line(Strings.SimulationText, toggle));
    }

    /// <summary>Rappel permanent en haut de la fenêtre tant que la simulation est active.</summary>
    public static void ShowNotice() => AxoApp.Notice = CareModule.Platform.Simulation.On ? Strings.SimulationNotice : null;

    internal static DockPanel Line(string text, Control control)
    {
        control.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(control, Dock.Right);
        return new() { Children = { control, AxoTheme.Text(text, 13, secondary: true) } };
    }
}
