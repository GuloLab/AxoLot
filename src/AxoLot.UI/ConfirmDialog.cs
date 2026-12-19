using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AxoLot.UI;

/// <summary>Demande un accord explicite. Échap, Entrée par défaut et fermeture valent refus.</summary>
public static class ConfirmDialog
{
    public static Task<bool> AskAsync(Window owner, string message, string? yes = null, string? no = null)
    {
        var cancel = new Button { Content = no ?? Strings.Cancel, IsCancel = true, IsDefault = true };
        var confirm = new Button { Content = yes ?? Strings.Confirm };
        var dialog = new Window
        {
            Title = Strings.ConfirmTitle,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = AxoTheme.Brush("AxoBgSurface"),
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 20,
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 14,
                        Children = { AxoTheme.IconTile(Icons.Shield, "AxoAccent"), Centered(AxoTheme.Title(Strings.ConfirmTitle, 20)) },
                    },
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 21 },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { confirm, cancel },
                    },
                },
            },
        };
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);
        dialog.Opened += (_, _) => cancel.Focus();
        return dialog.ShowDialog<bool>(owner);
    }

    private static TextBlock Centered(TextBlock text)
    {
        text.VerticalAlignment = VerticalAlignment.Center;
        return text;
    }
}
