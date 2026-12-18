using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Étape, numéro, pourcentage et nom de ce qui avance. Sans pourcentage fourni par l'outil, la barre défile.</summary>
internal sealed class ProgressCard : Border
{
    private readonly TextBlock _phase = AxoTheme.Text("", 14, weight: FontWeight.SemiBold), _percent = AxoTheme.Text("", 13, secondary: true), _name = AxoTheme.Text("", 12, secondary: true);
    private readonly ProgressBar _bar = new() { Height = 6, MinHeight = 6, CornerRadius = new(3), Margin = new(0, 10, 0, 8) };

    public ProgressCard()
    {
        _percent.FontFamily = AxoTheme.CodeFont;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _name.TextWrapping = TextWrapping.NoWrap;
        AutomationProperties.SetLiveSetting(_phase, AutomationLiveSetting.Polite);
        DockPanel.SetDock(_percent, Dock.Right);
        var card = AxoTheme.Card(new StackPanel { Children = { new DockPanel { Children = { _percent, _phase } }, _bar, _name } });
        Child = card;
        Margin = new(0, 0, 0, 12);
        IsVisible = false;
    }

    public void Show(string phase, string name, int? percent = null)
    {
        _phase.Text = phase;
        _name.Text = name;
        _percent.Text = percent is { } value ? CareText.Format(Strings.Percent, value) : "";
        _bar.IsIndeterminate = percent is null;
        _bar.Value = percent ?? 0;
        AutomationProperties.SetName(_bar, phase);
        IsVisible = true;
    }

    public void Show(ActionProgress step)
    {
        var phase = CareText.Get("Phase" + step.Phase);
        Show(step.Total > 1 ? $"{phase} ({step.Index}/{step.Total})" : phase, step.Description, step.Percent);
    }
}
