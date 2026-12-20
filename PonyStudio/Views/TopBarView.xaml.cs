using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PonyStudio.Models;
using PonyStudio.State;
using PonyStudio.Views.Dialogs;

namespace PonyStudio.Views;

public partial class TopBarView : UserControl
{
    public TopBarView()
    {
        InitializeComponent();
    }

    private AppState? State => DataContext as AppState;

    private void Back_Click(object sender, RoutedEventArgs e) => State?.GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => State?.GoForward();
    private void Refresh_Click(object sender, RoutedEventArgs e) => State?.RefreshCurrentFolder();
    private void ToggleLeft_Click(object sender, RoutedEventArgs e) { if (State != null) State.ShowLeftSidebar = !State.ShowLeftSidebar; }
    private void ToggleRight_Click(object sender, RoutedEventArgs e) { if (State != null) State.ShowRightSidebar = !State.ShowRightSidebar; }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        var dlg = new OpenFolderDialog
        {
            Title = "Chọn thư mục ảnh bệnh nhân",
            InitialDirectory = State.CurrentFolder
        };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FolderName))
        {
            State.Navigate(dlg.FolderName);
        }
    }

    private void CreateFolder_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        var name = InputDialog.Show(Window.GetWindow(this), "Tạo thư mục bệnh nhân mới", "Nhập tên thư mục (VD: 26-15 Nguyễn Văn A):");
        if (!string.IsNullOrWhiteSpace(name))
        {
            State.CreatePatientFolder(name);
        }
    }

    private async void BatchExport_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        var dlg = new OpenFolderDialog
        {
            Title = "Chọn thư mục đích để xuất ảnh hàng loạt (01_, 02_, ...)",
            InitialDirectory = State.CurrentFolder
        };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FolderName))
        {
            await State.BatchExportPhotosAsync(dlg.FolderName);
        }
    }

    private void SearchBorder_Click(object sender, MouseButtonEventArgs e) => SearchBox.Focus();

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e)
    {
        SearchBorder.BorderBrush = (Brush)FindResource("AccentBrush");
    }

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SearchBorder.BorderBrush = (Brush)FindResource("DividerBrush");
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) State.SearchText = string.Empty;
        SearchBox.Focus();
    }

    private void ModeManage_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Manage; }
    private void ModeView_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.View; }
    private void ModeCompare_Click(object sender, RoutedEventArgs e) => State?.OpenSelectedInCompareMode();
    private void ModeDevelop_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Develop; }
}
