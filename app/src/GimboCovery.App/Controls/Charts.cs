using System.Windows;
using System.Windows.Media;

namespace GimboCovery.App.Controls;

/// <summary>Ring über drei Viertel des Kreises; Farben setzt der Stil in App.xaml.</summary>
public sealed class ScoreRing : FrameworkElement
{
    private static DependencyProperty Prop(string name, Type type, object? initial) =>
        DependencyProperty.Register(name, type, typeof(ScoreRing), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FractionProperty = Prop(nameof(Fraction), typeof(double), 0.0);
    public static readonly DependencyProperty FillProperty = Prop(nameof(Fill), typeof(Brush), null);
    public static readonly DependencyProperty TrackProperty = Prop(nameof(Track), typeof(Brush), null);

    /// <summary>0 … 1.</summary>
    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    private const double Start = 135, Sweep = 270, Thickness = 16;

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), r = (size - Thickness) / 2 - 6;
        if (r <= 20) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        Point At(double deg, double radius) => new(c.X + Math.Cos(deg * Math.PI / 180) * radius, c.Y + Math.Sin(deg * Math.PI / 180) * radius);

        dc.DrawGeometry(null, Pen(Track, Thickness), Arc(Sweep));
        var tick = Pen(Track, 1.2);
        for (int i = 0; i <= 10; i++)
        {
            double a = Start + Sweep * i / 10;
            dc.DrawLine(tick, At(a, r - Thickness / 2 - 6), At(a, r - Thickness / 2 - (i % 5 == 0 ? 14 : 10)));
        }
        double f = Math.Clamp(Fraction, 0, 1);
        if (f <= 0.001 || Fill is null) return;
        var glow = Fill.CloneCurrentValue();
        glow.Opacity = 0.1;
        dc.DrawGeometry(null, Pen(glow, Thickness * 2.2), Arc(Sweep * f));
        dc.DrawGeometry(null, Pen(Fill, Thickness), Arc(Sweep * f));
        dc.DrawEllipse(Brushes.White, null, At(Start + Sweep * f, r), Thickness * 0.28, Thickness * 0.28);

        Geometry Arc(double sweep)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(At(Start, r), false, false);
                ctx.ArcTo(At(Start + sweep, r), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, true);
            }
            g.Freeze();
            return g;
        }
    }

    private static Pen Pen(Brush? b, double w) => new(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
}

/// <summary>Waagrechter Balken mit runden Enden.</summary>
public sealed class Meter : FrameworkElement
{
    private static DependencyProperty Prop(string name, Type type, object? initial) =>
        DependencyProperty.Register(name, type, typeof(Meter), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = Prop(nameof(Value), typeof(double), 0.0);
    public static readonly DependencyProperty FillProperty = Prop(nameof(Fill), typeof(Brush), null);
    public static readonly DependencyProperty TrackProperty = Prop(nameof(Track), typeof(Brush), null);

    /// <summary>0 … 1 (Anteil an der Breite).</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = h / 2;
        if (w <= 0 || h <= 0) return;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        double v = Math.Clamp(Value, 0, 1);
        if (v <= 0) return;
        // eine Vollfarbe läuft von halbdurchsichtig nach voll
        var fill = Fill is SolidColorBrush { Color: var c } ? new LinearGradientBrush(Color.FromArgb(0x99, c.R, c.G, c.B), c, 0) : Fill;
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, Math.Max(h, w * v), h), r, r);
    }
}
