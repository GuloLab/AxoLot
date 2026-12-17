using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Réglages de la maintenance : simulation, et analyses planifiées quand l'exe sait les faire.</summary>
public static class CareSettings
{
    public static Border Simulation()
    {
        var toggle = new ToggleSwitch { IsChecked = WindowsSafety.Simulation, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, Strings.SimulationTitle);
        toggle.IsCheckedChanged += (_, _) =>
        {
            WindowsSafety.Simulation = toggle.IsChecked == true;
            ShowNotice();
        };
        return AboutView.Section(Strings.SimulationTitle, Line(Strings.SimulationText, toggle));
    }

    /// <summary>Rappel permanent en haut de la fenêtre tant que la simulation est active.</summary>
    public static void ShowNotice() => AxoApp.Notice = WindowsSafety.Simulation ? Strings.SimulationNotice : null;

    /// <summary>La tâche passe par le moteur de sécurité : confirmée, journalisée et annulable.</summary>
    public static Border Schedule()
    {
        ScanFrequency?[] values = [null, ScanFrequency.Daily, ScanFrequency.Weekly];
        var choice = new ComboBox { ItemsSource = new[] { Strings.ScheduleNever, Strings.ScheduleDaily, Strings.ScheduleWeekly }, MinWidth = 170, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(choice, Strings.ScheduleTitle);
        var status = AxoTheme.Text("", 12, secondary: true);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var current = 0;
        Load();
        // Pas à chaque flèche du clavier : seulement quand la liste se referme sur un autre choix.
        choice.DropDownClosed += async (_, _) =>
        {
            if (choice.SelectedIndex < 0 || choice.SelectedIndex == current) return;
            choice.IsEnabled = false;
            try { status.Text = await ApplyAsync(values[choice.SelectedIndex], (string)choice.SelectedItem!); }
            catch (Exception e) when (CareText.IsExpected(e)) { status.Text = e.Message; }
            Load();
            choice.IsEnabled = true;
        };
        return AboutView.Section(Strings.ScheduleTitle, Line(Strings.ScheduleText, choice), status);

        void Load()
        {
            try { choice.SelectedIndex = current = Array.IndexOf(values, ScanScheduleHandler.Current()); }
            catch (Exception e) when (CareText.IsExpected(e)) { status.Text = e.Message; }
        }

        async Task<string?> ApplyAsync(ScanFrequency? frequency, string name)
        {
            var description = CareText.Format(Strings.ScheduleAction, name);
            if (!await CareText.AskAsync(choice, CareText.Format(Strings.ScheduleConfirm, description, Environment.ProcessPath!))) return null;
            var request = new ActionRequest(ActionKind.SetScanSchedule, ScanScheduleHandler.Target, frequency?.ToString(), description, Risk.Low, ScheduledTasks.Source);
            var result = await Task.Run(() =>
            {
                var engine = WindowsSafety.CreateUserEngine();
                return engine.Execute(engine.Preview([request]).Confirm())[0];
            });
            return result.Error ?? CareText.Report([result], 1, ActionState.Verified);
        }
    }

    private static DockPanel Line(string text, Control control)
    {
        control.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(control, Dock.Right);
        return new() { Children = { control, AxoTheme.Text(text, 13, secondary: true) } };
    }
}
