using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace AxoLot.UI;

/// <summary>Du plus grave au plus rassurant : cet ordre est celui de l'accueil et de l'audit.</summary>
public enum CheckState { Important, Warning, Advice, Unavailable, Ok }

/// <summary>Accès aux jetons de la charte (docs/brand/AxoBrandTokens.axaml) et composants communs à tous les écrans.</summary>
public static class AxoTheme
{
    public static FontFamily Font { get; } = FontFamily.Parse("fonts:Inter#Inter, $Default");
    public static FontFamily TitleFont { get; } = FontFamily.Parse("avares://AxoLot.UI/Fonts#Outfit");
    public static FontFamily CodeFont { get; } = FontFamily.Parse("Consolas");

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

    public static TextBlock Title(string text, double size = 28)
    {
        var title = Text(text, size, weight: FontWeight.Bold);
        (title.FontFamily, title.LetterSpacing) = (TitleFont, -0.02 * size);
        return title;
    }

    /// <summary>Petit titre de section, en capitales espacées.</summary>
    public static TextBlock Heading(string text)
    {
        var heading = Text(text.ToUpper(), 11, secondary: true, FontWeight.SemiBold);
        heading.LetterSpacing = 1.2;
        AutomationProperties.SetName(heading, text);
        return heading;
    }

    public static TextBlock OneLine(this TextBlock text)
    {
        (text.TextWrapping, text.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        return text;
    }

    public static Border Card(Control child) => new()
    {
        Background = Brush("AxoBgSurface"),
        BorderBrush = Brush("AxoBorderSubtle"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(18),
        Child = child,
    };

    /// <param name="brush">null : la couleur du texte voisin, donc celle d'une entrée sélectionnée.</param>
    public static Control Icon(string data, double size = 18, IBrush? brush = null)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data), StrokeThickness = 2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        };
        if (brush is not null) path.Stroke = brush;
        else path[!Shape.StrokeProperty] = path[!TextBlock.ForegroundProperty];
        return new Viewbox
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { path } },
        };
    }

    /// <summary>Icône dans un carré teinté.</summary>
    public static Border IconTile(string icon, string color, double size = 40) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
        Background = Soft(color),
        Child = Icon(icon, size / 2, Brush(color)),
    };

    /// <summary>Étiquette courte. Le texte porte le sens, la couleur ne fait que le souligner.</summary>
    public static Border Badge(string text, string color = "AxoTextSecondary") => new()
    {
        Background = Soft(color), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 12, Foreground = Brush(color), FontFeatures = TabularDigits },
    };

    /// <summary>Icône, couleur et mot d'un constat. Sans mot, l'icône suffit : rien à faire.</summary>
    public static (string Icon, string Color, string? State) Look(CheckState state) => state switch
    {
        CheckState.Important => (Icons.Warning, "AxoStatusIrreversible", Strings.HomeImportant),
        CheckState.Warning => (Icons.Warning, "AxoStatusPartial", Strings.HomeWarning),
        CheckState.Advice => (Icons.Info, "AxoPulseCyan", Strings.HomeAdvice),
        CheckState.Unavailable => (Icons.Unknown, "AxoTextSecondary", null),
        _ => (Icons.Ok, "AxoStatusReversible", null),
    };

    public static Button Button(string text, string? icon = null, bool accent = false)
    {
        var button = new Button();
        SetContent(button, text, icon);
        if (accent) button.Classes.Add("accent");
        return button;
    }

    /// <summary>Ouvre un dossier ou un document avec l'application du système. Un Linux sans bureau complet peut n'en avoir aucune.</summary>
    public static Button OpenButton(string text, string path, string? icon = null)
    {
        var button = Button(text, icon);
        button.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) when (e is Win32Exception or FileNotFoundException) { SetContent(button, string.Format(Strings.OpenFailed, path), icon); }
        };
        return button;
    }

    public static void SetContent(Button button, string text, string? icon)
    {
        button.Content = icon is null ? text : new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { Icon(icon, 16), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
        };
        AutomationProperties.SetName(button, text);
    }

    /// <summary>En-tête commun : titre, phrase d'état, actions à droite.</summary>
    public static Control Header(ScreenTitle title, Control status, params Control[] actions)
    {
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.AddRange(actions);
        var left = new StackPanel { Spacing = 6, MinWidth = 260, Children = { Title(title.Name) } };
        if (title.Motto is { } motto) left.Children.Add(Text(motto, 15, weight: FontWeight.SemiBold));
        left.Children.Add(status);
        var header = new Grid { ColumnDefinitions = new("*,Auto"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 24, RowSpacing = 12, Margin = new Thickness(0, 0, 0, 20), Children = { left, buttons } };
        Grid.SetColumn(buttons, 1);
        // Fenêtre étroite ou boutons nombreux : les actions passent sous le titre plutôt que de l'écraser.
        header.SizeChanged += (_, e) =>
        {
            var below = e.NewSize.Width < 420 + actions.Sum(a => a.IsVisible ? a.DesiredSize.Width + 8 : 0);
            Grid.SetColumn(buttons, below ? 0 : 1);
            Grid.SetRow(buttons, below ? 1 : 0);
            Grid.SetColumnSpan(left, below ? 2 : 1);
            Grid.SetColumnSpan(buttons, below ? 2 : 1);
        };
        return header;
    }

    /// <summary>Contenu défilant, la barre de défilement restant à côté des cartes.</summary>
    public static ScrollViewer Scroll(Control content)
    {
        content.Margin = new Thickness(0, 0, 14, 8);
        return new() { Content = content, Margin = new Thickness(0, 0, -14, 0) };
    }

    /// <summary>Chiffre clé : icône, valeur, légende.</summary>
    public static Border Tile(string icon, string color, TextBlock value, TextBlock label)
    {
        (value.FontSize, value.FontWeight) = (22, FontWeight.SemiBold);
        var mark = Icon(icon, 20, Brush(color));
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        mark.Margin = new Thickness(0, 0, 0, 10);
        return Card(new StackPanel { Spacing = 2, Children = { mark, value, label } });
    }

    public static Border Tile(string icon, string color, string value, string label) => Tile(icon, color, Text(value), Text(label, 12, secondary: true));

    /// <summary>Barre de remplissage, toujours accompagnée de sa valeur écrite.</summary>
    public static Grid Meter(double share, string color = "AxoAccent")
    {
        share = Math.Clamp(share, 0, 1);
        return new()
        {
            Height = 6, VerticalAlignment = VerticalAlignment.Center,
            ColumnDefinitions = [new(share, GridUnitType.Star), new(1 - share, GridUnitType.Star)],
            Children =
            {
                Track(), new Border { Background = Brush(color), CornerRadius = new CornerRadius(3), MinWidth = share > 0 ? 3 : 0 },
            },
        };

        static Border Track()
        {
            var track = new Border { Background = Brush("AxoBorderSubtle"), CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(track, 2);
            return track;
        }
    }

    /// <summary>Écran vide : quoi faire ensuite.</summary>
    public static Border Empty(string icon, string title, string text, params Control[] actions)
    {
        var tile = IconTile(icon, "AxoAccent", 64);
        var note = Text(text, 13, secondary: true);
        (note.MaxWidth, note.TextAlignment) = (520, TextAlignment.Center);
        var head = Text(title, 18, weight: FontWeight.SemiBold);
        head.TextAlignment = TextAlignment.Center;
        var panel = new StackPanel { Spacing = 14, Margin = new Thickness(0, 36), HorizontalAlignment = HorizontalAlignment.Center, Children = { tile, head, note } };
        foreach (var action in actions)
        {
            action.HorizontalAlignment = HorizontalAlignment.Center;
            panel.Children.Add(action);
        }
        var card = Card(panel);
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    private static SolidColorBrush Soft(string color) => new(((ISolidColorBrush)Brush(color)).Color, 0.13);
}

/// <summary>Titre d'un écran : toujours son nom dans la barre latérale, puis une formule si elle aide.</summary>
public readonly record struct ScreenTitle(string Name, string? Motto = null)
{
    public static implicit operator ScreenTitle(string name) => new(name);
}

/// <summary>Colonnes égales, autant que la largeur en permet.</summary>
public sealed class AutoGrid(double minWidth, double gap = 14) : Panel
{
    private int _columns = 1;

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? minWidth * Math.Max(1, Children.Count) : available.Width;
        _columns = Math.Clamp((int)((width + gap) / (minWidth + gap)), 1, Math.Max(1, Children.Count));
        if (_columns > 2 && Children.Count == _columns + 1) _columns--; // jamais une tuile seule sous une rangée pleine
        var cell = (width - gap * (_columns - 1)) / _columns;
        foreach (var child in Children) child.Measure(new(cell, double.PositiveInfinity));
        return new(width, Rows().Sum(r => r.Max(c => c.DesiredSize.Height) + gap) - (Children.Count > 0 ? gap : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (cell, y) = ((final.Width - gap * (_columns - 1)) / _columns, 0d);
        foreach (var row in Rows())
        {
            var height = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Length; i++) row[i].Arrange(new(i * (cell + gap), y, cell, height));
            y += height + gap;
        }
        return final;
    }

    private IEnumerable<Control[]> Rows() => Children.Chunk(_columns);
}

/// <summary>Jauge en anneau. Sans mesure, l'anneau reste vide et le texte le dit.</summary>
public sealed class Ring : Control
{
    private readonly TextBlock _value = AxoTheme.Text("—", 22, weight: FontWeight.SemiBold), _unit = AxoTheme.Text("", 11, secondary: true);
    private readonly StackPanel _center;
    private double _share;

    public Ring()
    {
        (Width, Height) = (104, 104);
        _value.HorizontalAlignment = _unit.HorizontalAlignment = HorizontalAlignment.Center;
        _center = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { _value, _unit } };
        LogicalChildren.Add(_center);
        VisualChildren.Add(_center);
    }

    public void Show(double? share, string value, string unit)
    {
        (_share, _value.Text, _unit.Text) = (Math.Clamp(share ?? 0, 0, 1), value, unit);
        _value.FontSize = value.Length > 5 ? 15 : 22;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2 - 4;
        context.DrawEllipse(null, new Pen(AxoTheme.Brush("AxoBorderSubtle"), 6), center, radius, radius);
        if (_share <= 0.002) return;
        var pen = new Pen(AxoTheme.Brush("AxoAccent"), 6, lineCap: PenLineCap.Round);
        if (_share >= 0.999)
        {
            context.DrawEllipse(null, pen, center, radius, radius);
            return;
        }
        var angle = _share * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(new(center.X, center.Y - radius), false);
            g.ArcTo(new(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle)), new(radius, radius), 0, _share > 0.5, SweepDirection.Clockwise);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, pen, arc);
    }
}
