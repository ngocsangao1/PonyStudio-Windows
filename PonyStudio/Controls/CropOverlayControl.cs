using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PonyStudio.Controls;

/// <summary>
/// Interactive ACDSee-style Crop &amp; Straighten overlay with:
/// - Dimmed outer margins
/// - 8x6 dental/eye alignment grid
/// - 8 yellow resize handles (4 corners + 4 edges)
/// - 3 drag regions: draw new crop outside, move crop inside, resize via handles
/// - Mouse wheel to fine-adjust Straighten angle
/// </summary>
public sealed class CropOverlayControl : FrameworkElement
{
    public double CropLeft { get; set; }
    public double CropTop { get; set; }
    public double CropRight { get; set; }
    public double CropBottom { get; set; }
    public double? AspectRatioLock { get; set; } // Width / Height, null = Free

    public event Action<double, double, double, double>? CropChanged;
    public event Action<double>? StraightenDeltaRequested;

    private enum DragMode { None, DrawNew, Move, HandleTL, HandleT, HandleTR, HandleR, HandleBR, HandleB, HandleBL, HandleL }

    private DragMode _dragMode = DragMode.None;
    private Point _dragStart;
    private double _initL, _initT, _initR, _initB;

    private static readonly Brush DimBrush = new SolidColorBrush(Color.FromArgb(145, 0, 0, 0));
    private static readonly Pen FramePen = new(Brushes.White, 1.5);
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), 0.8);
    private static readonly Brush HandleFill = new SolidColorBrush(Color.FromRgb(250, 204, 21)); // ACDSee yellow
    private static readonly Pen HandleStroke = new(Brushes.Black, 1);

    static CropOverlayControl()
    {
        DimBrush.Freeze();
        FramePen.Freeze();
        GridPen.Freeze();
        HandleFill.Freeze();
        HandleStroke.Freeze();
    }

    public CropOverlayControl()
    {
        IsHitTestVisible = true;
    }

    public void SetCrop(double left, double top, double right, double bottom)
    {
        CropLeft = Math.Clamp(left, 0, 0.92);
        CropTop = Math.Clamp(top, 0, 0.92);
        CropRight = Math.Clamp(right, 0, 0.92 - CropLeft);
        CropBottom = Math.Clamp(bottom, 0, 0.92 - CropTop);
        InvalidateVisual();
    }

    private Rect GetCropRectPixels()
    {
        double w = ActualWidth;
        double h = ActualHeight;
        double x = CropLeft * w;
        double y = CropTop * h;
        double cw = Math.Max(16, (1.0 - CropLeft - CropRight) * w);
        double ch = Math.Max(16, (1.0 - CropTop - CropBottom) * h);
        return new Rect(x, y, cw, ch);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        var crop = GetCropRectPixels();

        // Dim outer 4 strips
        dc.DrawRectangle(DimBrush, null, new Rect(0, 0, w, Math.Max(0, crop.Top)));
        dc.DrawRectangle(DimBrush, null, new Rect(0, crop.Bottom, w, Math.Max(0, h - crop.Bottom)));
        dc.DrawRectangle(DimBrush, null, new Rect(0, crop.Top, Math.Max(0, crop.Left), crop.Height));
        dc.DrawRectangle(DimBrush, null, new Rect(crop.Right, crop.Top, Math.Max(0, w - crop.Right), crop.Height));

        // 8x6 alignment grid inside crop rect
        for (int i = 1; i < 8; i++)
        {
            double gx = crop.Left + crop.Width * i / 8.0;
            dc.DrawLine(GridPen, new Point(gx, crop.Top), new Point(gx, crop.Bottom));
        }
        for (int j = 1; j < 6; j++)
        {
            double gy = crop.Top + crop.Height * j / 6.0;
            dc.DrawLine(GridPen, new Point(crop.Left, gy), new Point(crop.Right, gy));
        }

        // White border
        dc.DrawRectangle(null, FramePen, crop);

        // 8 yellow square handles
        const double hs = 9;
        foreach (var pt in GetHandlePoints(crop))
        {
            dc.DrawRectangle(HandleFill, HandleStroke, new Rect(pt.X - hs / 2, pt.Y - hs / 2, hs, hs));
        }
    }

    private static Point[] GetHandlePoints(Rect r) => new[]
    {
        new Point(r.Left, r.Top),
        new Point(r.Left + r.Width / 2, r.Top),
        new Point(r.Right, r.Top),
        new Point(r.Right, r.Top + r.Height / 2),
        new Point(r.Right, r.Bottom),
        new Point(r.Left + r.Width / 2, r.Bottom),
        new Point(r.Left, r.Bottom),
        new Point(r.Left, r.Top + r.Height / 2)
    };

    private DragMode HitTestDragMode(Point p)
    {
        var crop = GetCropRectPixels();
        var pts = GetHandlePoints(crop);
        DragMode[] modes =
        {
            DragMode.HandleTL, DragMode.HandleT, DragMode.HandleTR, DragMode.HandleR,
            DragMode.HandleBR, DragMode.HandleB, DragMode.HandleBL, DragMode.HandleL
        };

        for (int i = 0; i < pts.Length; i++)
        {
            if (Math.Abs(p.X - pts[i].X) <= 10 && Math.Abs(p.Y - pts[i].Y) <= 10)
            {
                return modes[i];
            }
        }

        bool hasExistingCrop = CropLeft > 0.002 || CropTop > 0.002 || CropRight > 0.002 || CropBottom > 0.002;
        if (hasExistingCrop && crop.Contains(p))
        {
            return DragMode.Move;
        }
        return DragMode.DrawNew;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _dragStart = e.GetPosition(this);
        _dragMode = HitTestDragMode(_dragStart);
        _initL = CropLeft;
        _initT = CropTop;
        _initR = CropRight;
        _initB = CropBottom;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        if (_dragMode == DragMode.None)
        {
            Cursor = HitTestDragMode(pos) switch
            {
                DragMode.HandleTL or DragMode.HandleBR => Cursors.SizeNWSE,
                DragMode.HandleTR or DragMode.HandleBL => Cursors.SizeNESW,
                DragMode.HandleT or DragMode.HandleB => Cursors.SizeNS,
                DragMode.HandleL or DragMode.HandleR => Cursors.SizeWE,
                DragMode.Move => Cursors.SizeAll,
                _ => Cursors.Cross
            };
            return;
        }

        double w = Math.Max(1, ActualWidth);
        double h = Math.Max(1, ActualHeight);
        double dx = (pos.X - _dragStart.X) / w;
        double dy = (pos.Y - _dragStart.Y) / h;
        const double minSpan = 0.05;

        double l = _initL, t = _initT, r = _initR, b = _initB;

        switch (_dragMode)
        {
            case DragMode.DrawNew:
                double x0 = Math.Clamp(_dragStart.X / w, 0, 1);
                double y0 = Math.Clamp(_dragStart.Y / h, 0, 1);
                double x1 = Math.Clamp(pos.X / w, 0, 1);
                double y1 = Math.Clamp(pos.Y / h, 0, 1);
                l = Math.Min(x0, x1);
                r = 1.0 - Math.Max(x0, x1);
                t = Math.Min(y0, y1);
                b = 1.0 - Math.Max(y0, y1);
                if (1.0 - l - r < minSpan) r = Math.Max(0, 1.0 - l - minSpan);
                if (1.0 - t - b < minSpan) b = Math.Max(0, 1.0 - t - minSpan);
                break;

            case DragMode.Move:
                double cw = 1.0 - _initL - _initR;
                double ch = 1.0 - _initT - _initB;
                l = Math.Clamp(_initL + dx, 0, 1.0 - cw);
                r = 1.0 - l - cw;
                t = Math.Clamp(_initT + dy, 0, 1.0 - ch);
                b = 1.0 - t - ch;
                break;

            case DragMode.HandleL:
                l = Math.Clamp(_initL + dx, 0, 1.0 - _initR - minSpan);
                break;
            case DragMode.HandleR:
                r = Math.Clamp(_initR - dx, 0, 1.0 - _initL - minSpan);
                break;
            case DragMode.HandleT:
                t = Math.Clamp(_initT + dy, 0, 1.0 - _initB - minSpan);
                break;
            case DragMode.HandleB:
                b = Math.Clamp(_initB - dy, 0, 1.0 - _initT - minSpan);
                break;
            case DragMode.HandleTL:
                l = Math.Clamp(_initL + dx, 0, 1.0 - _initR - minSpan);
                t = Math.Clamp(_initT + dy, 0, 1.0 - _initB - minSpan);
                break;
            case DragMode.HandleTR:
                r = Math.Clamp(_initR - dx, 0, 1.0 - _initL - minSpan);
                t = Math.Clamp(_initT + dy, 0, 1.0 - _initB - minSpan);
                break;
            case DragMode.HandleBL:
                l = Math.Clamp(_initL + dx, 0, 1.0 - _initR - minSpan);
                b = Math.Clamp(_initB - dy, 0, 1.0 - _initT - minSpan);
                break;
            case DragMode.HandleBR:
                r = Math.Clamp(_initR - dx, 0, 1.0 - _initL - minSpan);
                b = Math.Clamp(_initB - dy, 0, 1.0 - _initT - minSpan);
                break;
        }

        if (AspectRatioLock.HasValue && _dragMode != DragMode.Move)
        {
            double targetPixelRatio = AspectRatioLock.Value;
            double curW = (1.0 - l - r) * w;
            double desiredH = curW / targetPixelRatio;
            double normH = desiredH / h;
            if (t + normH <= 1.0)
            {
                b = Math.Clamp(1.0 - t - normH, 0, 1.0 - t - minSpan);
            }
            else
            {
                double maxH = (1.0 - t) * h;
                double normW = (maxH * targetPixelRatio) / w;
                b = 0;
                r = Math.Clamp(1.0 - l - normW, 0, 1.0 - l - minSpan);
            }
        }

        CropLeft = l;
        CropTop = t;
        CropRight = r;
        CropBottom = b;
        InvalidateVisual();
        CropChanged?.Invoke(CropLeft, CropTop, CropRight, CropBottom);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragMode != DragMode.None)
        {
            _dragMode = DragMode.None;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        StraightenDeltaRequested?.Invoke(e.Delta > 0 ? 0.5 : -0.5);
        e.Handled = true;
    }
}
