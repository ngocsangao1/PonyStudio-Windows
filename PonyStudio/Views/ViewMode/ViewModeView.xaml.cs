using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PonyStudio.Models;
using PonyStudio.State;

namespace PonyStudio.Views.ViewMode;

public partial class ViewModeView : UserControl
{
    public ViewModeView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AppState st)
            {
                st.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(AppState.SelectedPhoto))
                        Viewer.ResetFit();
                };
            }
        };
    }

    private AppState? State => DataContext as AppState;

    private void BackToManage_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Manage; }
    private void Prev_Click(object sender, RoutedEventArgs e) => State?.SelectPreviousPhoto();
    private void Next_Click(object sender, RoutedEventArgs e) => State?.SelectNextPhoto();
    private void Fit_Click(object sender, RoutedEventArgs e) => Viewer.ResetFit();
    private void Zoom100_Click(object sender, RoutedEventArgs e) => Viewer.SetZoom100();
    private void OpenDevelop_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Develop; }

    private async void RotateLeft_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) await State.QuickTransformSelectedAsync(r => r.RotationQuarterTurns = (r.RotationQuarterTurns + 3) % 4, "xoay trái 90°");
    }

    private async void RotateRight_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) await State.QuickTransformSelectedAsync(r => r.RotationQuarterTurns = (r.RotationQuarterTurns + 1) % 4, "xoay phải 90°");
    }

    private async void FlipH_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) await State.QuickTransformSelectedAsync(r => r.FlipHorizontal = !r.FlipHorizontal, "lật ngang");
    }

    private void FilmstripItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (State != null && sender is FrameworkElement fe && fe.DataContext is PhotoItem item)
        {
            State.ClickPhoto(item, false, false);
        }
    }
}
