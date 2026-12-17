using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoKit.Core;
using AxoKit.UI;
using AxoKit.Windows;

namespace AxoKit.Care;

/// <summary>Programmes lancés à l'ouverture de session, avec un interrupteur réversible.</summary>
public sealed class StartupView : DockPanel
{
    private readonly StackPanel _list = new() { Spacing = 12 };
    private readonly TextBlock _status = AxoTheme.Text(Strings.StartupIntro, 13, secondary: true);

    public StartupView()
    {
        Margin = new Thickness(12);
        var refresh = new Button { Content = Strings.Refresh };
        refresh.Click += (_, _) => Run(() => Task.FromResult<string?>(Strings.StartupIntro));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 14),
            Children = { AxoTheme.Text(Strings.StartupTitle, 26, weight: FontWeight.SemiBold), _status, refresh },
        };
        SetDock(header, Dock.Top);
        Children.Add(header);
        Children.Add(new ScrollViewer { Content = _list });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run(() => Task.FromResult<string?>(null));
    }

    private async void Run(Func<Task<string?>> operation)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        try
        {
            _status.Text = await operation() ?? _status.Text;
            var programs = await Task.Run(StartupPrograms.Read);
            _list.Children.Clear();
            foreach (var program in programs) _list.Children.Add(Build(program));
            if (programs.Count == 0) _list.Children.Add(AxoTheme.Text(Strings.StartupEmpty));
        }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        IsEnabled = true;
    }

    private Border Build(StartupProgram program)
    {
        var toggle = new Button { Content = program.Enabled ? Strings.StartupDisable : Strings.StartupEnable, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, $"{toggle.Content} : {program.Name}");
        toggle.Click += (_, _) => Run(() => ToggleAsync(program));
        DockPanel.SetDock(toggle, Dock.Right);

        var signature = program switch
        {
            { File: null } => Strings.StartupUnknownFile,
            { FileExists: false } => "⚠ " + Strings.StartupMissingFile,
            { Signature: SignatureState.Valid } => Strings.StartupSigned,
            { Signature: SignatureState.Missing } => Strings.StartupUnsigned,
            _ => "⚠ " + Strings.StartupBadSignature,
        };
        var text = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 0, 16, 0),
            Children =
            {
                AxoTheme.Text($"{program.Name} · {(program.Enabled ? Strings.StartupOn : Strings.StartupOff)}", 15, weight: FontWeight.SemiBold),
                AxoTheme.Text($"{program.Publisher ?? Strings.StartupNoPublisher} · {signature}" + (program.Admin ? " · " + Strings.StartupAllUsers : ""), 13),
                AxoTheme.Text(program.Command, 12, secondary: true),
            },
        };
        return AxoTheme.Card(new DockPanel { Children = { toggle, text } });
    }

    private async Task<string?> ToggleAsync(StartupProgram program)
    {
        var description = CareText.Format(program.Enabled ? Strings.StartupDisableAction : Strings.StartupEnableAction, program.Name);
        var request = program.Toggle(description, Strings.StartupSource);
        var engine = program.Admin ? null : await Task.Run(WindowsSafety.CreateUserEngine);
        var plan = await Task.Run(() => engine?.Preview([request]) ?? WindowsSafety.PreviewAdminStartup(request));
        if (plan.Items[0].Refusal is { } refusal) return refusal;
        if (!await CareText.AskAsync(this, CareText.Format(Strings.StartupConfirm, description, program.Command, Strings.StartupSource)
            + (program.Admin ? Strings.AdminNotice : ""))) return null;
        var results = engine is null ? await ElevatedClient.ExecuteAsync(plan) : await Task.Run(() => engine.Execute(plan.Confirm()));
        return results[0].State == ActionState.Verified ? CareText.Format(Strings.StartupDone, description) : results[0].Error;
    }
}
