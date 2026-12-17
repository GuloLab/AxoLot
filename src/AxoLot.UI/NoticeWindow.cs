using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AxoLot.UI;

/// <summary>Message en bas à droite de l'écran, sans prendre le clavier à l'application en cours.</summary>
public sealed class NoticeWindow : Window
{
    /// <param name="duration">null : reste affiché jusqu'à sa fermeture.</param>
    public NoticeWindow(string app, string title, string text, TimeSpan? duration, Button? action = null)
    {
        Title = title;
        Icon = AxoApp.LoadIcon(app);
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        (Width, SizeToContent) = (380, SizeToContent.Height);
        Background = AxoTheme.Brush("AxoBgElevated");
        var close = new Button { Content = Strings.PulseClose };
        close.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (action is not null)
        {
            action.Click += (_, _) => Close();
            buttons.Children.Add(action);
        }
        buttons.Children.Add(close);
        Content = new Border
        {
            Padding = new Thickness(16),
            BorderThickness = new Thickness(1),
            BorderBrush = AxoTheme.Brush("AxoStatusPartial"),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { AxoTheme.Text("⚠ " + title, 15, weight: FontWeight.SemiBold), AxoTheme.Text(text, 13), buttons },
            },
        };
        // La hauteur définitive n'est connue qu'après l'ouverture.
        Opened += (_, _) => Place();
        SizeChanged += (_, _) => Place();
        if (duration is { } time) DispatcherTimer.RunOnce(Close, time);
    }

    private void Place()
    {
        if (Screens.Primary is not { } screen) return;
        var size = PixelSize.FromSize(Bounds.Size, screen.Scaling);
        Position = new(screen.WorkingArea.Right - size.Width - 16, screen.WorkingArea.Bottom - size.Height - 16);
    }
}
