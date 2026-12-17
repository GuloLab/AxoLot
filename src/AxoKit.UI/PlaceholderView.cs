using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AxoKit.UI;

/// <summary>Écran provisoire du lot 0, remplacé par les vrais écrans lot après lot.</summary>
public sealed class PlaceholderView : StackPanel
{
    public PlaceholderView(string title, string text)
    {
        Spacing = 8;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(new TextBlock { Text = title, FontSize = 32, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center });
        Children.Add(new TextBlock { Text = text, FontSize = 16, Opacity = 0.8, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
    }
}
