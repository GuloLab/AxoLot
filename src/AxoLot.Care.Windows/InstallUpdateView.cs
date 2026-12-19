using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Bouton qui télécharge et installe une nouvelle version d'AxoLot, dans « À propos ».</summary>
public sealed class InstallUpdateView : ActionView
{
    public InstallUpdateView(string version) : base(null, Strings.UpdateInstallText)
    {
        var install = AxoTheme.Button(Strings.UpdateInstall, Icons.Update, accent: true);
        install.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        install.Click += (_, _) => Run(() => ApplyAsync(
            [new(ActionKind.UpdateAxoLot, version, null, CareText.Format(Strings.UpdateAction, version), Risk.Medium, Releases.PageOf(version))],
            admin: false, CareText.Format(Strings.UpdateConfirm, version)));
        Children.Add(install);
    }

    protected override Task LoadAsync() => Task.CompletedTask;
}
