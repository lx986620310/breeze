using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Breeze.Controls;

/// <summary>Minimal temperature history sparkline.</summary>
public sealed class Sparkline : Control
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(ObservableCollection<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnValuesChanged));

    private static void OnValuesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (Sparkline)d;
        if (e.OldValue is ObservableCollection<double> old) old.CollectionChanged -= control.OnCollectionChanged;
        if (e.NewValue is ObservableCollection<double> next) next.CollectionChanged += control.OnCollectionChanged;
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        InvalidateVisual();

    public ObservableCollection<double>? Values
    {
        get => (ObservableCollection<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var values = Values;
        if (values is null || values.Count < 2 || ActualWidth < 10 || ActualHeight < 10) return;

        double w = ActualWidth, h = ActualHeight;
        double min = Math.Max(30, values.Min() - 3);
        double max = Math.Min(100, values.Max() + 3);
        if (max - min < 8) { max = min + 8; }

        var pts = values.Select((v, i) => new Point(
            i / (double)(values.Count - 1) * w,
            h - (Math.Clamp(v, min, max) - min) / (max - min) * h)).ToList();

        Color accent = TryFindResource("AccentColor") is Color c ? c : Colors.Blue;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(pts[0], true, true);
            for (int i = 1; i < pts.Count; i++)
                ctx.LineTo(pts[i], true, false);
            ctx.LineTo(new Point(w, h), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        dc.DrawGeometry(new LinearGradientBrush(
            Color.FromArgb(45, accent.R, accent.G, accent.B),
            Color.FromArgb(0, accent.R, accent.G, accent.B),
            new Point(0, 0), new Point(0, 1)), null, geometry);

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(pts[0], false, false);
            for (int i = 1; i < pts.Count; i++)
                ctx.LineTo(pts[i], true, false);
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(accent), 2)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        }, line);

        dc.DrawEllipse(new SolidColorBrush(accent),
            new Pen(new SolidColorBrush(Colors.White), 1.5), pts[^1], 3.5, 3.5);
    }
}
