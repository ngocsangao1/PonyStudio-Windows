using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PonyStudio.Controls;

public partial class ZoomableImageControl : UserControl
{
    public static readonly DependencyProperty ImageSourceProperty =
        DependencyProperty.Register(nameof(ImageSource), typeof(ImageSource), typeof(ZoomableImageControl),
            new PropertyMetadata(null, OnImageSourceChanged));

    public ImageSource? ImageSource
    {
        get => (ImageSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public double ZoomFactor => ImgScale.ScaleX;

    public event Action<double>? ZoomRatioChanged;
    public event Action<Vector>? PanDeltaChanged;

    private bool _isPanning;
    private Point _lastPanPoint;

    public ZoomableImageControl()
    {
        InitializeComponent();
    }

    private static void OnImageSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ZoomableImageControl ctrl)
        {
            ctrl.DisplayImage.Source = e.NewValue as ImageSource;
        }
    }

    public void ResetFit()
    {
        ImgScale.ScaleX = 1.0;
        ImgScale.ScaleY = 1.0;
        ImgTranslate.X = 0;
        ImgTranslate.Y = 0;
    }

    public void SetZoom100()
    {
        if (ImageSource == null || ActualWidth <= 0) return;
        double fitScale = Math.Min(ActualWidth / ImageSource.Width, ActualHeight / ImageSource.Height);
        double target = fitScale > 0.01 ? Math.Clamp(1.0 / fitScale, 1.0, 12.0) : 2.0;
        ImgScale.ScaleX = target;
        ImgScale.ScaleY = target;
        ImgTranslate.X = 0;
        ImgTranslate.Y = 0;
    }

    public void ApplySyncedZoomFactor(double factorRatio)
    {
        double next = Math.Clamp(ImgScale.ScaleX * factorRatio, 0.5, 16.0);
        ImgScale.ScaleX = next;
        ImgScale.ScaleY = next;
        if (next <= 1.01)
        {
            ImgTranslate.X = 0;
            ImgTranslate.Y = 0;
        }
    }

    public void ApplySyncedPanDelta(Vector delta)
    {
        if (ImgScale.ScaleX <= 1.01) return;
        ImgTranslate.X += delta.X;
        ImgTranslate.Y += delta.Y;
    }

    private void Viewport_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
        double oldZoom = ImgScale.ScaleX;
        double newZoom = Math.Clamp(oldZoom * factor, 0.5, 16.0);
        double appliedRatio = newZoom / Math.Max(0.01, oldZoom);

        ImgScale.ScaleX = newZoom;
        ImgScale.ScaleY = newZoom;
        if (newZoom <= 1.01)
        {
            ImgTranslate.X = 0;
            ImgTranslate.Y = 0;
        }

        ZoomRatioChanged?.Invoke(appliedRatio);
        e.Handled = true;
    }

    private void Viewport_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            if (ImgScale.ScaleX > 1.05) ResetFit();
            else
            {
                ImgScale.ScaleX = 2.0;
                ImgScale.ScaleY = 2.0;
            }
            e.Handled = true;
            return;
        }

        if (ImgScale.ScaleX > 1.01)
        {
            _isPanning = true;
            _lastPanPoint = e.GetPosition(Viewport);
            Viewport.CaptureMouse();
            Cursor = Cursors.SizeAll;
        }
    }

    private void Viewport_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning) return;
        var pos = e.GetPosition(Viewport);
        var delta = pos - _lastPanPoint;
        _lastPanPoint = pos;

        ImgTranslate.X += delta.X;
        ImgTranslate.Y += delta.Y;
        PanDeltaChanged?.Invoke(delta);
    }

    private void Viewport_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            Viewport.ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
        }
    }
}
