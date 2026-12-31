using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Breeze.Models;

namespace Breeze.Controls;

/// <summary>
/// Interactive Apple-style thermal curve editor with draggable knots and a smooth
/// Catmull-Rom spline. Temperature axis: 30–100 °C; duty axis: 0–100 %.
/// </summary>
public sealed class CurveEditor : Control
{
    private const double Left = 36;
    private const double Right = 16;
    private const double Top = 16;
    private const double Bottom = 28;
    private const double HitRadius = 14;

    private int _draggedIndex = -1;
    private int _hoveredIndex = -1;

    public static readonly DependencyProperty CurveProperty = DependencyProperty.Register(
        nameof(Curve), typeof(FanCurve), typeof(CurveEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsPumpCurveProperty = DependencyProperty.Register(
        nameof(IsPumpCurve), typeof(bool), typeof(CurveEditor),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinimumPumpPercentProperty = DependencyProperty.Register(
        nameof(MinimumPumpPercent), typeof(double), typeof(CurveEditor),
        new FrameworkPropertyMetadata(60.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CurrentTemperatureProperty = DependencyProperty.Register(
        nameof(CurrentTemperature), typeof(double?), typeof(CurveEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public FanCurve? Curve
    {
        get => (FanCurve?)GetValue(CurveProperty);
        set => SetValue(CurveProperty, value);
    }

    public bool IsPumpCurve
    {
        get => (bool)GetValue(IsPumpCurveProperty);
        set => SetValue(IsPumpCurveProperty, value);
    }

    public double MinimumPumpPercent
    {
        get => (double)GetValue(MinimumPumpPercentProperty);
        set => SetValue(MinimumPumpPercentProperty, value);
    }

    public double? CurrentTemperature
    {
        get => (double?)GetValue(CurrentTemperatureProperty);
        set => SetValue(CurrentTemperatureProperty, value);
    }

    public event EventHandler? CurveChanged;

    public CurveEditor()
    {
        Focusable = false;
        Cursor = Cursors.Arrow;
        MinHeight = 210;
        MinWidth = 320;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w <= Left + Right + 20 || h <= Top + Bottom + 20) return;

        double plotW = w - Left - Right;
        double plotH = h - Top - Bottom;
        double bottomY = Top + plotH;

        Color textSecondary = ThemeColor("TextSecondaryColor", Colors.Gray);
        Color textTertiary = ThemeColor("TextTertiaryColor", Colors.LightGray);
        Color grid = ThemeColor("ChartGridColor", Colors.LightGray);
        Color accent = ThemeColor("AccentColor", Colors.Blue);
        Color card = ThemeColor("CardBgColor", Colors.White);

        var labelType = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
            FontWeights.Normal, FontStretches.Normal);

        // Safety floor band for pumps.
        if (IsPumpCurve)
        {
            double floorY = YFromPercent(MinimumPumpPercent, Top, plotH);
            var floorBrush = new SolidColorBrush(Color.FromArgb(20, accent.R, accent.G, accent.B));
            dc.DrawRectangle(floorBrush, null, new Rect(Left, floorY, plotW, bottomY - floorY));
            DrawText(dc, $"安全下限 {MinimumPumpPercent:0}%", labelType, 10.5,
                new SolidColorBrush(accent), new Point(Left + 8, floorY + 3));
        }

        // Grid & axes.
        var gridPen = new Pen(new SolidColorBrush(grid), 1);
        for (int t = 30; t <= 100; t += 10)
        {
            double x = XFromTemp(t, Left, plotW);
            dc.DrawLine(gridPen, new Point(x, Top), new Point(x, bottomY));
            if (t % 20 == 10 || t == 30 || t == 100)
                DrawText(dc, $"{t}°", labelType, 10.5, new SolidColorBrush(textTertiary),
                    new Point(x - 10, bottomY + 9));
        }

        for (int p = 0; p <= 100; p += 25)
        {
            double y = YFromPercent(p, Top, plotH);
            dc.DrawLine(gridPen, new Point(Left, y), new Point(Left + plotW, y));
            DrawText(dc, $"{p}%", labelType, 10.5, new SolidColorBrush(textTertiary),
                new Point(4, y - 6));
        }

        var pts = Curve?.Points
            .OrderBy(p => p.TemperatureC)
            .Select(p => new Point(XFromTemp(p.TemperatureC, Left, plotW),
                                   YFromPercent(p.Percent, Top, plotH)))
            .ToList() ?? new List<Point>();

        if (pts.Count >= 2)
        {
            PathGeometry geometry = BuildSmoothGeometry(pts);

            // Area fill under the curve.
            var area = new PathGeometry();
            var figure = new PathFigure { StartPoint = new Point(pts[0].X, bottomY), IsClosed = true };
            figure.Segments.Add(new LineSegment(pts[0], false));
            foreach (var segment in geometry.Figures[0].Segments)
                figure.Segments.Add(segment);
            figure.Segments.Add(new LineSegment(new Point(pts[^1].X, bottomY), false));
            area.Figures.Add(figure);

            var fill = new LinearGradientBrush(
                Color.FromArgb(52, accent.R, accent.G, accent.B),
                Color.FromArgb(3, accent.R, accent.G, accent.B),
                new Point(0, 0), new Point(0, 1));
            dc.DrawGeometry(fill, null, area);

            var curvePen = new Pen(new SolidColorBrush(accent), 2.6)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, curvePen, geometry);
        }

        // Current temperature marker.
        if (CurrentTemperature is { } current)
        {
            double markerX = XFromTemp(Math.Clamp(current, 30, 100), Left, plotW);
            var dashPen = new Pen(new SolidColorBrush(textTertiary), 1)
            {
                DashStyle = DashStyles.Dash
            };
            dc.DrawLine(dashPen, new Point(markerX, Top), new Point(markerX, bottomY));
        }

        // Draggable knots.
        for (int i = 0; i < pts.Count; i++)
        {
            bool active = i == _draggedIndex || i == _hoveredIndex;
            double r = active ? 7.5 : 5.5;
            var ring = new Pen(new SolidColorBrush(card), 2.5);
            dc.DrawEllipse(new SolidColorBrush(accent), ring, pts[i], r, r);

            if (active && Curve is not null)
            {
                var p = Curve.Points.OrderBy(x => x.TemperatureC).ElementAt(i);
                string label = $"{p.TemperatureC:0}°C  ·  {p.Percent:0}%";
                double tx = Math.Clamp(pts[i].X - 34, Left, w - 96);
                double ty = Math.Max(2, pts[i].Y - 28);
                var bg = new SolidColorBrush(ThemeColor("CardBgColor", Colors.White));
                var border = new SolidColorBrush(ThemeColor("BorderColor", Colors.LightGray));
                dc.DrawRoundedRectangle(bg, new Pen(border, 1), new Rect(tx, ty, 94, 20), 6, 6);
                DrawText(dc, label, labelType, 10.5, new SolidColorBrush(textSecondary),
                    new Point(tx + 7, ty + 3));
            }
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        int idx = FindNearestPoint(e.GetPosition(this));
        if (idx >= 0)
        {
            _draggedIndex = idx;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);

        if (_draggedIndex >= 0 && Curve is not null)
        {
            double plotW = ActualWidth - Left - Right;
            double plotH = ActualHeight - Top - Bottom;
            double temp = FanCurve.MinTemp + (pos.X - Left) / plotW * (FanCurve.MaxTemp - FanCurve.MinTemp);
            double percent = (1 - (pos.Y - Top) / plotH) * 100;
            if (IsPumpCurve)
                percent = Math.Max(percent, MinimumPumpPercent);

            _draggedIndex = Curve.MovePoint(_draggedIndex, temp, percent);
            InvalidateVisual();
            CurveChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else
        {
            int hover = FindNearestPoint(pos);
            if (hover != _hoveredIndex)
            {
                _hoveredIndex = hover;
                Cursor = hover >= 0 ? Cursors.Hand : Cursors.Arrow;
                InvalidateVisual();
            }
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_draggedIndex >= 0)
        {
            _draggedIndex = -1;
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_draggedIndex < 0 && _hoveredIndex >= 0)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    private int FindNearestPoint(Point pos)
    {
        if (Curve is null) return -1;
        double plotW = ActualWidth - Left - Right;
        double plotH = ActualHeight - Top - Bottom;
        if (plotW <= 0 || plotH <= 0) return -1;

        int best = -1;
        double bestDist = HitRadius;
        int i = 0;
        foreach (var p in Curve.Points.OrderBy(x => x.TemperatureC))
        {
            double x = XFromTemp(p.TemperatureC, Left, plotW);
            double y = YFromPercent(p.Percent, Top, plotH);
            double dx = pos.X - x, dy = pos.Y - y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist <= bestDist)
            {
                bestDist = dist;
                best = i;
            }
            i++;
        }
        return best;
    }

    private static PathGeometry BuildSmoothGeometry(IReadOnlyList<Point> pts)
    {
        var figure = new PathFigure { StartPoint = pts[0] };
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Point p0 = pts[Math.Max(0, i - 1)];
            Point p1 = pts[i];
            Point p2 = pts[i + 1];
            Point p3 = pts[Math.Min(pts.Count - 1, i + 2)];
            Point c1 = new(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6);
            Point c2 = new(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6);
            figure.Segments.Add(new BezierSegment(c1, c2, p2, true));
        }
        return new PathGeometry(new[] { figure });
    }

    private static double XFromTemp(double temp, double left, double plotW) =>
        left + Math.Clamp((temp - FanCurve.MinTemp) / (FanCurve.MaxTemp - FanCurve.MinTemp), 0, 1) * plotW;

    private static double YFromPercent(double percent, double top, double plotH) =>
        top + (1 - Math.Clamp(percent, 0, 100) / 100.0) * plotH;

    private Color ThemeColor(string key, Color fallback) =>
        TryFindResource(key) is Color c ? c : fallback;

    private void DrawText(DrawingContext dc, string text, Typeface typeface,
        double size, Brush brush, Point origin)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, origin);
    }
}
