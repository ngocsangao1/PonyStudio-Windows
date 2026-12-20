using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PonyStudio.Models;
using PonyStudio.Services;
using PonyStudio.State;
using PonyStudio.Views.Dialogs;

namespace PonyStudio.Views.Manage;

public partial class FolderSidebarView : UserControl
{
    public FolderSidebarView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is AppState oldState)
                oldState.RequestSidebarScrollToSelected -= ScrollToSelectedTreeNode;
            if (e.NewValue is AppState newState)
                newState.RequestSidebarScrollToSelected += ScrollToSelectedTreeNode;
        };
    }

    private AppState? State => DataContext as AppState;

    private void ToggleFavorites_Click(object sender, RoutedEventArgs e) { if (State != null) State.FavoritesExpanded = !State.FavoritesExpanded; }
    private void ToggleCaseTags_Click(object sender, RoutedEventArgs e) { if (State != null) State.CaseTagsExpanded = !State.CaseTagsExpanded; }
    private void ToggleLocal_Click(object sender, RoutedEventArgs e) { if (State != null) State.LocalExpanded = !State.LocalExpanded; }

    private void FavoriteItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        if (sender is FrameworkElement fe && fe.Tag is string path)
        {
            State.Navigate(path);
        }
    }

    private void CaseTagPill_Click(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        if (sender is FrameworkElement fe && fe.Tag is string tag)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            State.ClickCaseTag(tag, ctrl);
        }
    }

    private void ClearCaseTags_Click(object sender, RoutedEventArgs e) => State?.ClearCaseTagFilter();

    private void AddCaseTag_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        var name = InputDialog.Show(Window.GetWindow(this), "Thêm nhãn ca bệnh", "Nhập tên nhãn ca bệnh mới:");
        if (!string.IsNullOrWhiteSpace(name))
        {
            State.AddCaseTag(name);
        }
    }

    private void RenameCaseTag_Click(object sender, RoutedEventArgs e)
    {
        if (State == null || sender is not MenuItem mi || mi.Tag is not string oldName) return;
        var newName = InputDialog.Show(Window.GetWindow(this), "Đổi tên nhãn ca bệnh", "Nhập tên mới cho nhãn:", oldName);
        if (!string.IsNullOrWhiteSpace(newName))
        {
            State.RenameCaseTag(oldName, newName);
        }
    }

    private void DeleteCaseTag_Click(object sender, RoutedEventArgs e)
    {
        if (State == null || sender is not MenuItem mi || mi.Tag is not string name) return;
        var res = MessageBox.Show(
            $"Xóa nhãn \"{name}\"? Thao tác này chỉ gỡ nhãn, không ảnh hưởng tới thư mục hay ảnh thật.",
            "Xác nhận xóa nhãn",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes)
        {
            State.DeleteCaseTag(name);
        }
    }

    private void LocalTree_Expanded(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        if (e.OriginalSource is TreeViewItem tvi && tvi.DataContext is FolderNode node)
        {
            State.EnsureChildrenLoaded(node);
            // Pre-populate grandchildren placeholder so expand triangles appear cleanly
            foreach (var child in node.Children)
            {
                if (!child.HasLoadedChildren && child.Children.Count == 0)
                {
                    // Lazy load on expand
                }
            }
        }
    }

    private void LocalTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (State == null) return;
        if (e.NewValue is FolderNode node)
        {
            State.EnsureChildrenLoaded(node);
            State.Navigate(node.FullPath);
            State.ManageFocusArea = ManageFocusArea.Sidebar;
        }
    }

    private void TreeViewItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        if (sender is TreeViewItem tvi && tvi.DataContext is FolderNode node)
        {
            State.EnsureChildrenLoaded(node);
            if (string.Equals(node.FullPath, State.CurrentFolder, StringComparison.OrdinalIgnoreCase))
            {
                // Click again on currently open folder -> focus sidebar & clear photo selection without reload
                State.ManageFocusArea = ManageFocusArea.Sidebar;
                State.ClearSelection();
            }
        }
    }

    private void TreeViewItem_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null) return;
        if (sender is TreeViewItem tvi && tvi.DataContext is FolderNode node)
        {
            var menu = new ContextMenu();

            var pinItem = new MenuItem
            {
                Header = State.FavoritesStore.IsPinned(node.FullPath) ? "Bỏ ghim Favorites" : "Ghim vào Favorites"
            };
            pinItem.Click += (_, _) => State.TogglePinFavorite(node.FullPath);
            menu.Items.Add(pinItem);

            var tagSub = new MenuItem { Header = "Nhãn ca bệnh" };
            foreach (var tag in State.CaseTagStore.AllTags())
            {
                var tItem = new MenuItem
                {
                    Header = tag,
                    IsCheckable = true,
                    IsChecked = State.CaseTagStore.HasTag(tag, node.FullPath)
                };
                var capturedTag = tag;
                tItem.Click += (_, _) => State.ToggleCaseTagForFolder(capturedTag, node.FullPath);
                tagSub.Items.Add(tItem);
            }
            menu.Items.Add(tagSub);

            var openExp = new MenuItem { Header = "Mở trong Explorer" };
            openExp.Click += (_, _) => FileSystemService.RevealInExplorer(node.FullPath);
            menu.Items.Add(openExp);

            tvi.ContextMenu = menu;
            e.Handled = false;
        }
    }

    private void ScrollToSelectedTreeNode()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (FindSelectedTreeViewItem(LocalTree) is { } selectedItem)
            {
                selectedItem.BringIntoView();
            }
        });
    }

    private static TreeViewItem? FindSelectedTreeViewItem(ItemsControl parent)
    {
        foreach (var item in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem tvi)
            {
                if (tvi.IsSelected) return tvi;
                var child = FindSelectedTreeViewItem(tvi);
                if (child != null) return child;
            }
        }
        return null;
    }
}
