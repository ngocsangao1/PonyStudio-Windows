using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PonyStudio.Models;
using PonyStudio.State;

namespace PonyStudio.Views;

public partial class MainWindow : Window
{
    public AppState State { get; }

    public MainWindow()
    {
        InitializeComponent();
        State = new AppState();
        DataContext = State;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (State.ActiveMode == AppMode.Develop)
        {
            State.AutoSaveDevelopIfNeeded();
        }
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool isTyping = Keyboard.FocusedElement is TextBox;
        var mods = Keyboard.Modifiers;

        // Escape -> return to Manage (and clear focus from TextBox)
        if (e.Key == Key.Escape)
        {
            if (State.ActiveMode != AppMode.Manage)
            {
                Keyboard.ClearFocus();
                State.ActiveMode = AppMode.Manage;
                e.Handled = true;
                return;
            }
            if (isTyping)
            {
                Keyboard.ClearFocus();
                e.Handled = true;
                return;
            }
        }

        // F5 -> Refresh folder
        if (e.Key == Key.F5)
        {
            State.RefreshCurrentFolder();
            e.Handled = true;
            return;
        }

        // Ctrl+1..4 -> Mode switching
        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.D1:
                    State.ActiveMode = AppMode.Manage;
                    e.Handled = true;
                    return;
                case Key.D2:
                    State.ActiveMode = AppMode.View;
                    e.Handled = true;
                    return;
                case Key.D3:
                    State.OpenSelectedInCompareMode();
                    e.Handled = true;
                    return;
                case Key.D4:
                    State.ActiveMode = AppMode.Develop;
                    e.Handled = true;
                    return;
            }
        }

        // Do not hijack typing keys while inside Search or Notes textbox
        if (isTyping) return;

        // Ctrl+Shift+C -> Compare mode
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
        {
            State.OpenSelectedInCompareMode();
            e.Handled = true;
            return;
        }

        // Mac-matching shortcuts: Ctrl+R (Rotate Right), Ctrl+L (Rotate Left), Ctrl+H (Flip Horizontal), Ctrl+C/V
        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.R:
                    await State.QuickTransformSelectedAsync(r => r.RotationQuarterTurns = (r.RotationQuarterTurns + 1) % 4, "xoay phải 90°");
                    e.Handled = true;
                    return;
                case Key.L:
                    await State.QuickTransformSelectedAsync(r => r.RotationQuarterTurns = (r.RotationQuarterTurns + 3) % 4, "xoay trái 90°");
                    e.Handled = true;
                    return;
                case Key.H:
                    await State.QuickTransformSelectedAsync(r => r.FlipHorizontal = !r.FlipHorizontal, "lật ngang");
                    e.Handled = true;
                    return;
                case Key.C:
                    if (State.ActiveMode == AppMode.Manage)
                    {
                        State.CopySelectedPhotosToClipboard();
                        e.Handled = true;
                    }
                    return;
                case Key.V:
                    if (State.ActiveMode == AppMode.Manage)
                    {
                        State.PastePhotosFromClipboard();
                        e.Handled = true;
                    }
                    return;
            }
        }

        // Plain keys (no modifiers)
        if (mods == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    if (State.ActiveMode == AppMode.Manage)
                    {
                        State.DeleteSelectedPhotosToRecycleBin();
                        e.Handled = true;
                    }
                    return;

                case Key.Enter:
                    if (State.ActiveMode == AppMode.Manage && State.SelectedPhoto != null)
                    {
                        State.ActiveMode = AppMode.View;
                        e.Handled = true;
                    }
                    else if (State.ActiveMode == AppMode.View)
                    {
                        State.ActiveMode = AppMode.Manage;
                        e.Handled = true;
                    }
                    return;

                case Key.Left:
                    State.SelectPreviousPhoto();
                    e.Handled = true;
                    return;

                case Key.Right:
                    State.SelectNextPhoto();
                    e.Handled = true;
                    return;

                case Key.Up:
                case Key.Down:
                    if (State.ActiveMode == AppMode.Manage)
                    {
                        int delta = e.Key == Key.Down ? 1 : -1;
                        if (State.ManageFocusArea == ManageFocusArea.Browser)
                        {
                            State.StepPhotoVertically(delta, ManageView.EstimateGridColumns());
                            e.Handled = true;
                        }
                        else if (State.ShowLeftSidebar && State.LocalExpanded && !State.HasCaseTagFilter)
                        {
                            if (State.StepSidebarFolder(delta)) e.Handled = true;
                        }
                    }
                    return;
            }
        }
    }
}
