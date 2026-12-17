using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AxoKit.UI;

namespace AxoKit.Pulse;

/// <summary>Petite fenêtre toujours visible. Se déplace à la souris, se ferme par double-clic ou Échap.</summary>
internal sealed class MiniWindow : Window
{
    private readonly PulseMonitor _monitor;
    private readonly StackPanel _lines = new() { Spacing = 2 };

    public MiniWindow(PulseMonitor monitor)
    {
        _monitor = monitor;
        Title = "AxoPulse";
        Icon = AxoApp.LoadIcon("AxoPulse");
        Topmost = true;
        CanResize = false;
        ShowInTaskbar = false;
        WindowDecorations = WindowDecorations.None;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = AxoTheme.Brush("AxoBgSurface");
        Content = new Border { Padding = new Thickness(14, 10), BorderThickness = new Thickness(1), BorderBrush = AxoTheme.Brush("AxoBorderSubtle"), Child = _lines };
        PointerPressed += (_, e) =>
        {
            if (e.ClickCount == 2) Close();
            else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        monitor.Updated += Refresh;
        Closed += (_, _) => monitor.Updated -= Refresh;
        Refresh();
    }

    private void Refresh()
    {
        _lines.Children.Clear();
        foreach (var (title, _, value) in _monitor.Summary()) _lines.Children.Add(AxoTheme.Text($"{title} : {value}", 13));
    }
}

/// <summary>Alerte en bas à droite de l'écran, sans prendre le clavier à l'application en cours.</summary>
internal sealed class AlertWindow : Window
{
    public AlertWindow(string text)
    {
        Title = Strings.PulseAlertTitle;
        Icon = AxoApp.LoadIcon("AxoPulse");
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        (Width, SizeToContent) = (380, SizeToContent.Height);
        Background = AxoTheme.Brush("AxoBgElevated");
        var close = new Button { Content = Strings.PulseClose };
        close.Click += (_, _) => Close();
        Content = new Border
        {
            Padding = new Thickness(16),
            BorderThickness = new Thickness(1),
            BorderBrush = AxoTheme.Brush("AxoStatusPartial"),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { AxoTheme.Text("⚠ " + Strings.PulseAlertTitle, 15, weight: FontWeight.SemiBold), AxoTheme.Text(text, 13), close },
            },
        };
        Opened += (_, _) =>
        {
            if (Screens.Primary is not { } screen) return;
            var size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
            Position = new(screen.WorkingArea.Right - size.Width - 16, screen.WorkingArea.Bottom - size.Height - 16);
        };
        DispatcherTimer.RunOnce(Close, TimeSpan.FromSeconds(20));
    }
}
