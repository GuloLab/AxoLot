using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Care;

/// <summary>Programmes lancés à l'ouverture de session, avec un interrupteur réversible.</summary>
public sealed class StartupView : DockPanel
{
    private static string Intro => OperatingSystem.IsWindows() ? Strings.StartupIntro : Strings.StartupIntroLinux;
    private static string Source => OperatingSystem.IsWindows() ? Strings.StartupSource : Strings.StartupSourceLinux;

    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly TextBlock _status = AxoTheme.Text(Intro, 13, secondary: true);
    private readonly TextBlock _count = AxoTheme.Text("", 13);

    public StartupView()
    {
        var refresh = AxoTheme.Button(Strings.Refresh, Icons.Refresh);
        refresh.Click += (_, _) => Run(() => Task.FromResult<string?>(Intro));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var header = AxoTheme.Header(Strings.StartupTitle, _status, refresh);
        _count.Margin = new Thickness(0, 0, 0, 12);
        SetDock(header, Dock.Top);
        SetDock(_count, Dock.Top);
        Children.AddRange([header, _count, AxoTheme.Scroll(_list)]);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run(() => Task.FromResult<string?>(null));
    }

    /// <summary>Après l'opération, réussie ou non, la liste est relue : un interrupteur montre toujours l'état réel.</summary>
    private async void Run(Func<Task<string?>> operation)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        try { _status.Text = await operation() ?? _status.Text; }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        try
        {
            var programs = await Task.Run(CareModule.Platform.Startup);
            _list.Children.Clear();
            foreach (var program in programs.OrderByDescending(p => p.Enabled)) _list.Children.Add(Build(program));
            _count.Text = programs.Count == 0 ? Strings.StartupEmpty
                : CareText.Format(Strings.StartupCount, programs.Count(p => p.Enabled), programs.Count(p => !p.Enabled));
        }
        catch (Exception e) when (CareText.IsExpected(e)) { _status.Text = e.Message; }
        IsEnabled = true;
    }

    private Border Build(StartupProgram program)
    {
        var toggle = new ToggleSwitch { IsChecked = program.Enabled, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(toggle, CareText.Format(Strings.StartupToggle, program.Name));
        toggle.IsCheckedChanged += (_, _) => Run(() => ToggleAsync(program));

        var (signature, color) = program switch
        {
            { File: null } => (Strings.StartupUnknownFile, "AxoTextSecondary"),
            { FileExists: false } => ("⚠ " + Strings.StartupMissingFile, "AxoStatusPartial"),
            { Signature: SignatureState.NotApplicable } => ("", ""),
            { Signature: SignatureState.Valid } => (Strings.StartupSigned, "AxoStatusReversible"),
            { Signature: SignatureState.Missing } => (Strings.StartupUnsigned, "AxoTextSecondary"),
            _ => ("⚠ " + Strings.StartupBadSignature, "AxoStatusIrreversible"),
        };
        var initial = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = AxoTheme.Brush("AxoBgElevated"), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = program.Name[..1].ToUpperInvariant(), FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = AxoTheme.Brush("AxoTextSecondary"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var command = AxoTheme.Text(program.Command, 12, secondary: true).OneLine();
        command.FontFamily = AxoTheme.CodeFont;
        ToolTip.SetTip(command, program.Command);
        var text = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                AxoTheme.Text(program.Name, 14, weight: FontWeight.SemiBold),
                AxoTheme.Text((program.Publisher ?? (OperatingSystem.IsWindows() ? Strings.StartupNoPublisher : Strings.StartupNoDescription)) + (program.Admin ? " · " + Strings.StartupAllUsers : ""), 12, secondary: true),
                command,
            },
        };
        var row = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 14 };
        Control[] cells = [initial, text, signature.Length == 0 ? new Control() : AxoTheme.Badge(signature, color), toggle];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        var card = AxoTheme.Card(row);
        card.Padding = new Thickness(16, 10);
        return card;
    }

    private async Task<string?> ToggleAsync(StartupProgram program)
    {
        var description = CareText.Format(program.Enabled ? Strings.StartupDisableAction : Strings.StartupEnableAction, program.Name);
        var request = CareModule.Platform.ToggleStartup(program, description, Source);
        var engine = program.Admin ? null : await Task.Run(() => CareModule.Platform.CreateUserEngine());
        var plan = await Task.Run(() => engine?.Preview([request]) ?? CareModule.Platform.PreviewAdmin([request]));
        if (plan.Items[0].Refusal is { } refusal) return refusal;
        if (!await CareText.AskAsync(this, CareText.Format(Strings.StartupConfirm, description, program.Command, Source)
            + (program.Admin ? Strings.AdminNotice : ""))) return null;
        var results = engine is null ? await CareModule.Platform.ExecuteAdmin(plan, null) : await Task.Run(() => engine.Execute(plan.Confirm()));
        return results[0].State == ActionState.Verified ? CareText.Format(Strings.StartupDone, description) : results[0].Error;
    }
}
