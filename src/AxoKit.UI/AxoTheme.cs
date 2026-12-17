using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AxoKit.UI;

/// <summary>Accès aux jetons de la charte (docs/brand/AxoBrandTokens.axaml) depuis le code.</summary>
public static class AxoTheme
{
    public static FontFamily Font { get; } = FontFamily.Parse("fonts:Inter#Inter, $Default");

    /// <summary>Chiffres de même largeur : une valeur qui change toutes les 2 s ne fait pas bouger le texte.</summary>
    public static FontFeatureCollection TabularDigits { get; } = [FontFeature.Parse("tnum")];

    public static IBrush Brush(string key) => (IBrush)Application.Current!.FindResource(key)!;

    public static TextBlock Text(string text, double size = 14, bool secondary = false, FontWeight weight = FontWeight.Normal) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Brush(secondary ? "AxoTextSecondary" : "AxoTextPrimary"),
        FontFeatures = TabularDigits,
        TextWrapping = TextWrapping.Wrap,
    };

    public static Border Card(Control child) => new()
    {
        Background = Brush("AxoBgSurface"),
        BorderBrush = Brush("AxoBorderSubtle"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(16),
        Child = child,
    };
}
