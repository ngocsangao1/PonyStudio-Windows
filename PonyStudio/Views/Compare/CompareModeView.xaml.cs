using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PonyStudio.Models;
using PonyStudio.State;

namespace PonyStudio.Views.Compare;

public partial class CompareModeView : UserControl
{
    private bool _isSyncing;

    public CompareModeView()
    {
        InitializeComponent();

        LeftViewer.ZoomRatioChanged += ratio =>
        {
            if (_isSyncing || State?.CompareSyncZoom != true) return;
            _isSyncing = true;
            RightViewer.ApplySyncedZoomFactor(ratio);
            _isSyncing = false;
        };

        RightViewer.ZoomRatioChanged += ratio =>
        {
            if (_isSyncing || State?.CompareSyncZoom != true) return;
            _isSyncing = true;
            LeftViewer.ApplySyncedZoomFactor(ratio);
            _isSyncing = false;
        };

        LeftViewer.PanDeltaChanged += delta =>
        {
            if (_isSyncing || State?.CompareSyncZoom != true) return;
            _isSyncing = true;
            RightViewer.ApplySyncedPanDelta(delta);
            _isSyncing = false;
        };

        RightViewer.PanDeltaChanged += delta =>
        {
            if (_isSyncing || State?.CompareSyncZoom != true) return;
            _isSyncing = true;
            LeftViewer.ApplySyncedPanDelta(delta);
            _isSyncing = false;
        };
    }

    private AppState? State => DataContext as AppState;

    private void BackToManage_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Manage; }

    private void FitBoth_Click(object sender, RoutedEventArgs e)
    {
        LeftViewer.ResetFit();
        RightViewer.ResetFit();
    }

    private void Zoom100Both_Click(object sender, RoutedEventArgs e)
    {
        LeftViewer.SetZoom100();
        RightViewer.SetZoom100();
    }

    private void LeftSlot_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        State.CompareActiveSlot = 0;
        LeftSlotBorder.BorderBrush = (Brush)FindResource("AccentBrush");
        RightSlotBorder.BorderBrush = Brushes.Transparent;
    }

    private void RightSlot_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        State.CompareActiveSlot = 1;
        RightSlotBorder.BorderBrush = (Brush)FindResource("AccentBrush");
        LeftSlotBorder.BorderBrush = Brushes.Transparent;
    }

    private void FilmstripItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not PhotoItem item) return;
        State.AssignCompareSlot(State.CompareActiveSlot, item);
    }
}
