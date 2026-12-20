using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PonyStudio.Models;
using PonyStudio.Services;
using PonyStudio.State;
using PonyStudio.Views.Dialogs;

namespace PonyStudio.Views.Manage;

public partial class PhotoBrowserView : UserControl
{
    private Point _dragStartPoint;
    private PhotoItem? _dragCandidate;
    private bool _isMarqueeDragging;
    private Point _marqueeOrigin;
    private bool _suppressSortSync;

    public PhotoBrowserView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AppState st)
            {
                st.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(AppState.SortField)) SyncSortCombo();
                };
                SyncSortCombo();
            }
        };
    }

    private AppState? State => DataContext as AppState;

    public int EstimateGridColumns()
    {
        if (State == null || ActualWidth <= 0) return 4;
        double itemW = State.ThumbnailSize + 12;
        return Math.Max(1, (int)Math.Floor((ActualWidth - 20) / itemW));
    }

    private void SyncSortCombo()
    {
        if (State == null) return;
        _suppressSortSync = true;
        var targetTag = State.SortField.ToString();
        foreach (ComboBoxItem item in SortCombo.Items)
        {
            if (item.Tag as string == targetTag)
            {
                SortCombo.SelectedItem = item;
                break;
            }
        }
        _suppressSortSync = false;
    }

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSortSync || State == null) return;
        if (SortCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<PhotoSortField>(tag, out var field))
        {
            State.SortField = field;
        }
    }

    private void ToggleSortDir_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.SortAscending = !State.SortAscending;
        SortDirBtn.Content = State.SortAscending ? "↑" : "↓";
    }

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

    private void ClearTagFilter_Click(object sender, RoutedEventArgs e) => State?.ClearCaseTagFilter();

    private void BrowserSurface_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (State != null && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            State.ThumbnailSize += e.Delta > 0 ? 18 : -18;
            e.Handled = true;
        }
    }

    // Folder Card Interaction
    private void FolderCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not FolderNode node) return;
        if (e.ClickCount == 2)
        {
            State.Navigate(node.FullPath);
            e.Handled = true;
        }
    }

    private void FolderCard_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not FolderNode node) return;
        var menu = new ContextMenu();

        var openItem = new MenuItem { Header = "Mở thư mục" };
        openItem.Click += (_, _) => State.Navigate(node.FullPath);
        menu.Items.Add(openItem);

        var tagSub = new MenuItem { Header = "Nhãn ca bệnh" };
        foreach (var tag in State.CaseTagStore.AllTags())
        {
            var tItem = new MenuItem
            {
                Header = tag,
                IsCheckable = true,
                IsChecked = State.CaseTagStore.HasTag(tag, node.FullPath)
            };
            var captured = tag;
            tItem.Click += (_, _) => State.ToggleCaseTagForFolder(captured, node.FullPath);
            tagSub.Items.Add(tItem);
        }
        menu.Items.Add(tagSub);

        var pinItem = new MenuItem { Header = State.FavoritesStore.IsPinned(node.FullPath) ? "Bỏ ghim Favorites" : "Ghim vào Favorites" };
        pinItem.Click += (_, _) => State.TogglePinFavorite(node.FullPath);
        menu.Items.Add(pinItem);

        var expItem = new MenuItem { Header = "Mở trong Explorer" };
        expItem.Click += (_, _) => FileSystemService.RevealInExplorer(node.FullPath);
        menu.Items.Add(expItem);

        fe.ContextMenu = menu;
    }

    // Photo Card Interaction (0ms click, Double-click to View, Drag-and-Drop Custom Sort)
    private void FlagBox_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not PhotoItem item) return;
        State.ToggleFlag(item);
        e.Handled = true;
    }

    private void PhotoCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not PhotoItem item) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        if (e.ClickCount == 2)
        {
            State.ClickPhoto(item, false, false);
            State.ActiveMode = AppMode.View;
            e.Handled = true;
            return;
        }

        // If already selected and dragging multiple items, keep multi-selection intact until mouse-up/drag
        if (!ctrl && !shift && !State.SelectedPhotoPaths.Contains(item.FullPath))
        {
            State.ClickPhoto(item, false, false);
        }
        else if (ctrl || shift)
        {
            State.ClickPhoto(item, ctrl, shift);
        }

        _dragStartPoint = e.GetPosition(BrowserSurface);
        _dragCandidate = item;
        e.Handled = true;
    }

    private void PhotoCard_MouseMove(object sender, MouseEventArgs e)
    {
        if (State == null || e.LeftButton != MouseButtonState.Pressed || _dragCandidate == null) return;
        var pos = e.GetPosition(BrowserSurface);
        if (Math.Abs(pos.X - _dragStartPoint.X) < 8 && Math.Abs(pos.Y - _dragStartPoint.Y) < 8) return;

        var draggedPaths = State.SelectedPhotoPaths.Contains(_dragCandidate.FullPath)
            ? State.DisplayedPhotos.Where(p => State.SelectedPhotoPaths.Contains(p.FullPath)).Select(p => p.FullPath).ToList()
            : new List<string> { _dragCandidate.FullPath };

        var data = new DataObject("PonyStudioPhotoPaths", draggedPaths);
        _dragCandidate = null;
        DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Move);
        ClearAllDropIndicators();
    }

    private void PhotoCard_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent("PonyStudioPhotoPaths")) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not PhotoItem target) return;

        e.Effects = DragDropEffects.Move;
        var pos = e.GetPosition(fe);
        bool leading = pos.X < fe.ActualWidth / 2.0;

        ClearAllDropIndicators(except: target);
        target.IsDropTargetLeading = leading;
        target.IsDropTargetTrailing = !leading;
        e.Handled = true;
    }

    private void PhotoCard_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is PhotoItem target)
        {
            target.IsDropTargetLeading = false;
            target.IsDropTargetTrailing = false;
        }
    }

    private void PhotoCard_Drop(object sender, DragEventArgs e)
    {
        if (State == null || !e.Data.GetDataPresent("PonyStudioPhotoPaths")) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not PhotoItem target) return;

        if (e.Data.GetData("PonyStudioPhotoPaths") is List<string> draggedPaths)
        {
            var pos = e.GetPosition(fe);
            var edge = pos.X < fe.ActualWidth / 2.0 ? DropEdge.Leading : DropEdge.Trailing;
            State.MovePhotosByDrag(draggedPaths, target, edge);
        }
        ClearAllDropIndicators();
        e.Handled = true;
    }

    private void ClearAllDropIndicators(PhotoItem? except = null)
    {
        if (State == null) return;
        foreach (var p in State.DisplayedPhotos)
        {
            if (ReferenceEquals(p, except)) continue;
            p.IsDropTargetLeading = false;
            p.IsDropTargetTrailing = false;
        }
    }

    private void PhotoCard_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.DataContext is not PhotoItem item) return;
        if (!State.SelectedPhotoPaths.Contains(item.FullPath))
        {
            State.ClickPhoto(item, false, false);
        }

        var menu = new ContextMenu();

        var viewItem = new MenuItem { Header = "Xem ảnh lớn (Enter)" };
        viewItem.Click += (_, _) => State.ActiveMode = AppMode.View;
        menu.Items.Add(viewItem);

        var devItem = new MenuItem { Header = "Chỉnh sửa (Develop)" };
        devItem.Click += (_, _) => State.ActiveMode = AppMode.Develop;
        menu.Items.Add(devItem);

        var cmpItem = new MenuItem { Header = "So sánh (Compare)" };
        cmpItem.Click += (_, _) => State.OpenSelectedInCompareMode();
        menu.Items.Add(cmpItem);

        menu.Items.Add(new Separator());

        var renameItem = new MenuItem { Header = "Đổi tên ảnh..." };
        renameItem.Click += (_, _) =>
        {
            var newName = InputDialog.Show(Window.GetWindow(this), "Đổi tên ảnh", "Nhập tên file mới:", item.FileName);
            if (!string.IsNullOrWhiteSpace(newName)) State.RenamePhoto(item, newName);
        };
        menu.Items.Add(renameItem);

        var copyItem = new MenuItem { Header = "Chép ảnh (Ctrl+C)" };
        copyItem.Click += (_, _) => State.CopySelectedPhotosToClipboard();
        menu.Items.Add(copyItem);

        if (State.HasCopiedRecipe)
        {
            var pasteRecipeItem = new MenuItem { Header = "Dán chỉnh sửa cho các ảnh đã đánh dấu ✓" };
            pasteRecipeItem.Click += async (_, _) => await State.PasteCopiedRecipeAsync();
            menu.Items.Add(pasteRecipeItem);
        }

        if (item.HasEdits)
        {
            var revertItem = new MenuItem { Header = "Khôi phục ảnh gốc" };
            revertItem.Click += async (_, _) => await State.RevertCurrentDevelopToOriginalAsync();
            menu.Items.Add(revertItem);
        }

        var expItem = new MenuItem { Header = "Mở trong Explorer" };
        expItem.Click += (_, _) => FileSystemService.RevealInExplorer(item.FullPath);
        menu.Items.Add(expItem);

        menu.Items.Add(new Separator());

        var delItem = new MenuItem { Header = "Chuyển vào Thùng rác (Delete)" };
        delItem.Click += (_, _) => State.DeleteSelectedPhotosToRecycleBin();
        menu.Items.Add(delItem);

        fe.ContextMenu = menu;
    }

    // Marquee Selection on empty background
    private void BrowserSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        State.ClearSelection();
        _isMarqueeDragging = true;
        _marqueeOrigin = e.GetPosition(BrowserSurface);
        Canvas.SetLeft(MarqueeRect, _marqueeOrigin.X);
        Canvas.SetTop(MarqueeRect, _marqueeOrigin.Y);
        MarqueeRect.Width = 0;
        MarqueeRect.Height = 0;
        MarqueeRect.Visibility = Visibility.Visible;
        BrowserSurface.CaptureMouse();
    }

    private void BrowserSurface_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isMarqueeDragging || State == null) return;
        var pos = e.GetPosition(BrowserSurface);
        double x = Math.Min(pos.X, _marqueeOrigin.X);
        double y = Math.Min(pos.Y, _marqueeOrigin.Y);
        double w = Math.Abs(pos.X - _marqueeOrigin.X);
        double h = Math.Abs(pos.Y - _marqueeOrigin.Y);

        Canvas.SetLeft(MarqueeRect, x);
        Canvas.SetTop(MarqueeRect, y);
        MarqueeRect.Width = w;
        MarqueeRect.Height = h;

        var selRect = new Rect(x, y, w, h);
        var hits = new List<PhotoItem>();
        for (int i = 0; i < PhotosItemsControl.Items.Count; i++)
        {
            if (PhotosItemsControl.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container &&
                container.DataContext is PhotoItem photo)
            {
                var topLeft = container.TranslatePoint(new Point(0, 0), BrowserSurface);
                var bounds = new Rect(topLeft, new Size(container.ActualWidth, container.ActualHeight));
                if (selRect.IntersectsWith(bounds))
                {
                    hits.Add(photo);
                }
            }
        }
        State.SetSelectionFromMarquee(hits);
    }

    private void BrowserSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isMarqueeDragging)
        {
            _isMarqueeDragging = false;
            MarqueeRect.Visibility = Visibility.Collapsed;
            BrowserSurface.ReleaseMouseCapture();
        }
        _dragCandidate = null;
    }
}
