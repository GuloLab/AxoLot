using Avalonia.Controls;
using AxoLot.Core;
using AxoLot.UI;
using AxoLot.Windows;

namespace AxoLot.Care;

/// <summary>Place tenue par Windows : mesurée à la demande, puis rendue par la quarantaine ou par les outils de Microsoft. Remesurée après chaque action.</summary>
public sealed class WindowsSpaceView : ActionView
{
    private readonly Dictionary<SpacePart, SpaceFacts> _facts = [];

    public WindowsSpaceView() : this(AxoTheme.Button(Strings.OldWindowsMeasure, Icons.Refresh, accent: true)) { }

    private WindowsSpaceView(Button measure) : base(new ScreenTitle(Strings.WinSpaceTab, Strings.WinSpaceTitle), Strings.WinSpaceIntro, measure)
    {
        measure.Click += (_, _) => Run(async () =>
        {
            foreach (var part in Enum.GetValues<SpacePart>()) await MeasureAsync(part);
            return null;
        });
        Children.Add(AxoTheme.Scroll(List));
    }

    private async Task MeasureAsync(SpacePart part)
    {
        _facts.Remove(part); // mesure ratée : l'ancienne n'est plus sûre
        _facts[part] = await CareModule.Platform.Space!(part);
    }

    protected override Task LoadAsync()
    {
        List.Children.Clear();
        foreach (var part in Enum.GetValues<SpacePart>())
        {
            var (facts, name, details) = (_facts.GetValueOrDefault(part), CareText.Get($"Tool{part}"), CareText.Get($"Tool{part}Text"));
            if (facts is { Worth: false, Size: not null }) details += "\n" + (part == SpacePart.ComponentCleanup ? Strings.WinSpaceNotAdvised : Strings.WinSpaceNothing);
            var run = Action(part == SpacePart.WindowsTemp ? Strings.CleanRun : Strings.RepairRun, name, () => Run(() => CleanAsync(part, facts!, name)));
            run.IsEnabled = facts?.Worth == true;
            List.Children.Add(Row(part == SpacePart.WindowsTemp ? Icons.Folder : part == SpacePart.DeliveryCache ? Icons.Update : Icons.Windows, "AxoAccent", name, details,
                AxoTheme.Badge(facts is null ? Strings.WinSpaceUnread : Size(facts)), run));
        }
        return Task.CompletedTask;
    }

    private static string Size(SpaceFacts facts) => facts.Size is { } size ? CareText.Size(size) : Strings.Unavailable;

    private async Task<string?> CleanAsync(SpacePart part, SpaceFacts before, string name)
    {
        string? message = null;
        var details = $"{name} ({Size(before)})\n{CareText.Get($"Tool{part}Text")}";
        if (part == SpacePart.WindowsTemp)
        {
            if (await ApplyAsync(WindowsSpace.Quarantine(before, CareText.Format(Strings.CleanAction, name)), null, details, _ => { }) is not { } moved) return null;
            var kept = moved.ToLookup(r => r.State == ActionState.Verified);
            message = CleaningView.Report([], [.. kept[true]], [.. kept[false]]);
            await MeasureAsync(part);
            return message;
        }
        if (await ApplyAsync([new(ActionKind.RunTool, part.ToString(), null, name, part == SpacePart.DeliveryCache ? Risk.Low : Risk.Medium, WindowsSpace.Source(part))],
            admin: true, details + "\n\n" + Strings.RepairWarning, text => message = text) is null) return message;
        await MeasureAsync(part);
        return message + " " + CareText.Format(Strings.WinSpaceResult, Size(before), Size(_facts[part]));
    }
}
