using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Bouton qui télécharge et installe une nouvelle version d'AxoLot, dans « À propos ».</summary>
/// <param name="text">Ce que fait le bouton.</param>
/// <param name="confirm">Question posée avant d'installer ; {0} est la version.</param>
/// <param name="admin">Sous Linux, le processus admin installe le paquet. Sous Windows, l'installateur demande lui-même l'autorisation.</param>
/// <param name="done">Après une installation vérifiée : sous Linux, la fenêtre tourne encore sur les anciens fichiers et doit se relancer.</param>
public sealed class InstallUpdateView : ActionView
{
    public InstallUpdateView(string version, string text, string confirm, bool admin, Action? done = null) : base(null, text)
    {
        var install = AxoTheme.Button(Strings.UpdateInstall, Icons.Update, accent: true);
        install.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        install.Click += (_, _) => Run(async () =>
        {
            string? message = null;
            var results = await ApplyAsync([new(ActionKind.UpdateAxoLot, version, null, CareText.Format(Strings.UpdateAction, version), Risk.Medium, Releases.PageOf(version))],
                admin, CareText.Format(confirm, version), report => message = report);
            if (results is [{ State: ActionState.Verified }]) done?.Invoke();
            return message;
        });
        Children.Add(install);
    }

    protected override Task LoadAsync() => Task.CompletedTask;
}
