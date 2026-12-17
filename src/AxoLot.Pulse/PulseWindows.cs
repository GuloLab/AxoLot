using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AxoLot.UI;

namespace AxoLot.Pulse;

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
        foreach (var (title, _, value) in _monitor.Summary()) _lines.Children.Add(AxoTheme.Text($"{title}{Strings.Colon}{value}", 13));
    }
}
