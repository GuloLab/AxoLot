using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AxoLot.Core;
using AxoLot.UI;

namespace AxoLot.Pulse;

/// <summary>
/// Courbe d'un seul capteur : moyenne en trait, étendue min-max en voile, seuils en pointillés.
/// Lecture au pointeur ou avec les flèches du clavier.
/// </summary>
public sealed class SensorChart : Control
{
    private const double Left = 78, Right = 16, Top = 10, Bottom = 24;

    private List<SeriesPoint> _points = [];
    private DateTimeOffset _from, _to;
    private SensorUnit _unit;
    private AlertRule? _rule;
    private int? _cursor;

    public SensorChart()
    {
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public void Show(string name, List<SeriesPoint> points, TimeSpan span, SensorUnit unit, AlertRule? rule, DateTimeOffset? end = null)
    {
        (_points, _to, _unit, _rule) = (points, end ?? DateTimeOffset.Now, unit, rule);
        _from = _to - span;
        if (_cursor >= points.Count) _cursor = null;
        AutomationProperties.SetName(this, points.Count == 0
            ? Strings.PulseNoData
            : SensorText.Format(Strings.PulseChartSummary, name, SensorText.Value(unit, points[^1].Average),
                SensorText.Value(unit, points.Min(p => p.Min)), SensorText.Value(unit, points.Max(p => p.Max))));
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_points.Count == 0) return;
        var x = e.GetPosition(this).X;
        _cursor = Enumerable.Range(0, _points.Count).MinBy(i => Math.Abs(X(_points[i].Time) - x));
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_points.Count == 0 || e.Key is not (Key.Left or Key.Right)) return;
        _cursor = Math.Clamp((_cursor ?? _points.Count) + (e.Key == Key.Left ? -1 : 1), 0, _points.Count - 1);
        e.Handled = true;
        InvalidateVisual();
    }

    private double X(DateTimeOffset time) => Left + (time - _from) / (_to - _from) * Math.Max(1, Bounds.Width - Left - Right);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // zone sensible au pointeur
        var secondary = AxoTheme.Brush("AxoTextSecondary");
        if (_points.Count == 0)
        {
            Draw(context, Strings.PulseNoData, secondary, new(Left, Bounds.Height / 2 - 8));
            return;
        }

        var (low, high, step) = Scale();
        var height = Math.Max(1, Bounds.Height - Top - Bottom);
        double Y(double v) => Top + (high - v) / (high - low) * height;
        var right = Bounds.Width - Right;

        var grid = new Pen(AxoTheme.Brush("AxoBorderSubtle"));
        for (var v = low; v <= high + step / 2; v += step)
        {
            var y = Math.Round(Y(v)) + 0.5;
            context.DrawLine(grid, new(Left, y), new(right, y));
            var label = Label(SensorText.Value(_unit, (float)v), secondary);
            context.DrawText(label, new(Left - 8 - label.Width, y - label.Height / 2));
        }
        var format = _to - _from > TimeSpan.FromDays(1) ? "d MMM" : "HH:mm";
        for (var i = 0; i <= 4; i++)
        {
            var time = _from + (_to - _from) * (i / 4d);
            var label = Label(time.LocalDateTime.ToString(format, CultureInfo.GetCultureInfo("fr-FR")), secondary);
            context.DrawText(label, new(Math.Clamp(X(time) - label.Width / 2, Left, right - label.Width), Bounds.Height - Bottom + 6));
        }

        var cyan = AxoTheme.Brush("AxoPulseCyan");
        var line = new Pen(cyan, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        foreach (var run in Runs())
        {
            if (run.Count == 1)
            {
                context.DrawEllipse(cyan, null, new(X(run[0].Time), Y(run[0].Average)), 2, 2);
                continue;
            }
            var band = new StreamGeometry();
            using (var g = band.Open())
            {
                g.BeginFigure(new(X(run[0].Time), Y(run[0].Max)), true);
                foreach (var p in run.Skip(1)) g.LineTo(new(X(p.Time), Y(p.Max)));
                foreach (var p in Enumerable.Reverse(run)) g.LineTo(new(X(p.Time), Y(p.Min)));
                g.EndFigure(true);
            }
            using (context.PushOpacity(0.18)) context.DrawGeometry(cyan, null, band);
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                g.BeginFigure(new(X(run[0].Time), Y(run[0].Average)), false);
                foreach (var p in run.Skip(1)) g.LineTo(new(X(p.Time), Y(p.Average)));
                g.EndFigure(false);
            }
            context.DrawGeometry(null, line, path);
        }

        var limit = new Pen(secondary, 1.5, new DashStyle([4, 2.7], 0));
        foreach (var (value, text) in new[] { (_rule?.Above, Strings.PulseAbove), (_rule?.Below, Strings.PulseBelow) })
        {
            if (value is not { } v || v < low || v > high) continue;
            context.DrawLine(limit, new(Left, Y(v)), new(right, Y(v)));
            var label = Label(SensorText.Format(Strings.PulseAlertLine, SensorText.Format(text, SensorText.Value(_unit, v))), secondary);
            context.DrawText(label, new(right - label.Width, Y(v) + 3 + label.Height > Bounds.Height - Bottom ? Y(v) - 3 - label.Height : Y(v) + 3));
        }

        var dot = _points[_cursor ?? _points.Count - 1];
        var center = new Point(X(dot.Time), Y(dot.Average));
        if (_cursor is not null) context.DrawLine(new Pen(secondary), new(center.X, Top), new(center.X, Top + height));
        context.DrawEllipse(cyan, new Pen(AxoTheme.Brush("AxoBgSurface"), 2), center, 5, 5);
        if (_cursor is not null) Tooltip(context, dot, center, right);
    }

    private void Tooltip(DrawingContext context, SeriesPoint p, Point at, double right)
    {
        var value = Label(SensorText.Value(_unit, p.Average), AxoTheme.Brush("AxoTextPrimary"), 15, FontWeight.SemiBold);
        var time = p.Time.LocalDateTime.ToString(_to - _from > TimeSpan.FromDays(1) ? "d MMM HH:mm" : "HH:mm:ss", CultureInfo.GetCultureInfo("fr-FR"));
        var detail = Label(p.Min == p.Max ? time
            : SensorText.Format(Strings.PulseTooltipRange, time, SensorText.Value(_unit, p.Min), SensorText.Value(_unit, p.Max)), AxoTheme.Brush("AxoTextSecondary"));
        var size = new Size(Math.Max(value.Width, detail.Width) + 20, value.Height + detail.Height + 14);
        var x = at.X + 12 + size.Width > right ? at.X - 12 - size.Width : at.X + 12;
        var origin = new Point(Math.Max(0, x), Math.Clamp(at.Y - size.Height - 8, 0, Math.Max(0, Bounds.Height - size.Height)));
        context.DrawRectangle(AxoTheme.Brush("AxoBgElevated"), new Pen(AxoTheme.Brush("AxoBorderSubtle")), new Rect(origin, size), 6, 6);
        context.DrawText(value, origin + new Point(10, 6));
        context.DrawText(detail, origin + new Point(10, 8 + value.Height));
    }

    /// <summary>Une coupure de mesure reste un trou : relier les points inventerait des valeurs.</summary>
    private List<List<SeriesPoint>> Runs()
    {
        var gap = TimeSpan.FromSeconds(Math.Max(_to - _from > TimeSpan.FromDays(1) ? 180 : 15, (_to - _from).TotalSeconds / 100));
        var runs = new List<List<SeriesPoint>>();
        foreach (var p in _points)
        {
            if (runs.Count == 0 || p.Time - runs[^1][^1].Time > gap) runs.Add([]);
            runs[^1].Add(p);
        }
        return runs;
    }

    private (double Low, double High, double Step) Scale()
    {
        if (_unit is SensorUnit.Load or SensorUnit.Level or SensorUnit.Control) return (0, 100, 25);
        double min = _points.Min(p => p.Min), max = _points.Max(p => p.Max);
        var smallest = _unit switch { SensorUnit.Temperature => 8, SensorUnit.Voltage => 0.04, SensorUnit.Current => 0.4, _ => 4 };
        if (max - min < smallest) (min, max) = ((min + max - smallest) / 2, (min + max + smallest) / 2);
        var rough = (max - min) / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = new[] { 1, 2, 5, 10 }.First(m => m * power >= rough) * power;
        var low = Math.Floor(min / step) * step;
        return (_unit is SensorUnit.Temperature ? low : Math.Max(0, low), Math.Ceiling(max / step) * step, step);
    }

    private static FormattedText Label(string text, IBrush brush, double size = 12, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight, new Typeface(AxoTheme.Font, FontStyle.Normal, weight), size, brush);

    private static void Draw(DrawingContext context, string text, IBrush brush, Point at) => context.DrawText(Label(text, brush), at);
}
