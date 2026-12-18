using AxoLot.Core;
using AxoLot.Linux;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Cache des paquets et anciens journaux, retirés par les outils de la distribution.</summary>
public sealed class LinuxSpaceView : ActionView
{
    public LinuxSpaceView() : base(Strings.SpaceTitle, Strings.SpaceIntro) => Children.Add(AxoTheme.Scroll(List));

    protected override async Task LoadAsync()
    {
        var tools = await Task.Run(LinuxTools.Read);
        List.Children.Clear();
        if (tools.Count == 0) List.Children.Add(AxoTheme.Empty(Icons.Package, Strings.SpaceNone, ""));
        foreach (var tool in tools)
        {
            var name = CareText.Get("Space_" + tool.Target);
            var button = Action(tool.Target == LinuxTools.Journal ? Strings.SpaceReduce : Strings.SpaceClean, name, () => Run(() => ApplyAsync(
                [new(ActionKind.RunTool, tool.Target, null, name, Risk.Low, tool.Source)], admin: true,
                CareText.Format(Strings.SpaceConfirm, name, CareText.Get("SpaceNote_" + tool.Target), CareText.Size(tool.Size)))));
            button.IsEnabled = tool.Files > 0;
            List.Children.Add(Row(tool.Target == LinuxTools.Journal ? Icons.File : Icons.Package, "AxoAccent", name, CareText.Get("SpaceNote_" + tool.Target),
                AxoTheme.Badge(CareText.Format(Strings.SpaceFacts, tool.Files, CareText.Size(tool.Size))), button));
        }
    }
}
