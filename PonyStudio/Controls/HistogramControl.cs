using System.Windows;
using System.Windows.Media;
using PonyStudio.Models;

namespace PonyStudio.Controls;

public sealed class HistogramControl : FrameworkElement
{
    public static readonly DependencyProperty HistogramProperty =
        DependencyProperty.Register(
            nameof(Histogram),
            typeof(HistogramData),
            typeof(HistogramControl),
            new FrameworkPropertyMetadata(HistogramData.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public HistogramData Histogram
    {
        get => (HistogramData)GetValue(HistogramProperty);
        set => SetValue(HistogramProperty, value);
    }

    private static readonly Brush BgBrush = new SolidColorBrush(Color.FromRgb(22, 23, 25));
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly Brush RedBrush = new SolidColorBrush(Color.FromArgb(130, 239, 68, 68));
    private static readonly Brush GreenBrush = new SolidColorBrush(Color.FromArgb(130, 34, 197, 94));
    private static readonly Brush BlueBrush = new SolidColorBrush(Color.FromArgb(130, 59, 130, 246));
    private static readonly Pen LumPen = new(new SolidColorBrush(Color.FromArgb(190, 235, 235, 240)), 1.2);

    static HistogramControl()
    {
        BgBrush.Freeze();
        GridPen.Freeze();
        RedBrush.Freeze();
        GreenBrush.Freeze();
        BlueBrush.Freeze();
        LumPen.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        dc.DrawRoundedRectangle(BgBrush, GridPen, new Rect(0, 0, w, h), 4, 4);

        for (int i = 1; i <= 3; i++)
        {
            double gx = w * i / 4.0;
            dc.DrawLine(GridPen, new Point(gx, 0), new Point(gx, h));
        }

        var data = Histogram ?? HistogramData.Empty;
        DrawChannel(dc, data.Red, RedBrush, null, w, h);
        DrawChannel(dc, data.Green, GreenBrush, null, w, h);
        DrawChannel(dc, data.Blue, BlueBrush, null, w, h);
        DrawChannel(dc, data.Luminance, null, LumPen, w, h);
    }

    private static void DrawChannel(DrawingContext dc, float[] values, Brush? fill, Pen? stroke, double w, double h)
    {
        if (values == null || values.Length < 2) return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            double stepX = w / (values.Length - 1);
            ctx.BeginFigure(new Point(0, h), fill != null, fill != null);
            for (int i = 0; i < values.Length; i++)
            {
                double x = i * stepX;
                double y = h - Math.Clamp(values[i], 0f, 1f) * (h - 4) - 2;
                ctx.LineTo(new Point(x, y), true, false);
            }
            if (fill != null)
            {
                ctx.LineTo(new Point(w, h), false, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(fill, stroke, geo);
    }
}
