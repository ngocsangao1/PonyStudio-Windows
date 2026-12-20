using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PonyStudio.Models;
using PonyStudio.State;

namespace PonyStudio.Views.Manage;

public partial class InspectorSidebarView : UserControl
{
    public InspectorSidebarView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AppState st)
            {
                st.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(AppState.CurrentFolder))
                        RebuildFolderTagPills();
                };
                st.CaseTagItems.CollectionChanged += (_, _) => RebuildFolderTagPills();
                RebuildFolderTagPills();
            }
        };
    }

    private AppState? State => DataContext as AppState;

    private void TabOrganize_Click(object sender, RoutedEventArgs e)
    {
        OrganizePanel.Visibility = Visibility.Visible;
        PropertiesPanel.Visibility = Visibility.Collapsed;
    }

    private void TabProperties_Click(object sender, RoutedEventArgs e)
    {
        OrganizePanel.Visibility = Visibility.Collapsed;
        PropertiesPanel.Visibility = Visibility.Visible;
    }

    private void ToggleFlag_Click(object sender, RoutedEventArgs e) => State?.ToggleSelectedFlag();

    private void Rating_Click(object sender, RoutedEventArgs e)
    {
        if (State != null && sender is FrameworkElement fe && int.TryParse(fe.Tag as string, out int rating))
        {
            State.SetSelectedRating(rating);
        }
    }

    private void ColorLabel_Click(object sender, RoutedEventArgs e)
    {
        if (State != null && sender is FrameworkElement fe && int.TryParse(fe.Tag as string, out int val))
        {
            State.SetSelectedColorLabel((ColorLabel)val);
        }
    }

    private void QuickAddFolderTag_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        var text = QuickTagInput.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        var added = State.CaseTagStore.AddTag(text);
        if (added != null && !State.CaseTagStore.HasTag(added, State.CurrentFolder))
        {
            State.ToggleCaseTagForFolder(added, State.CurrentFolder);
        }
        QuickTagInput.Text = string.Empty;
        State.RefreshCaseTagItems();
        RebuildFolderTagPills();
    }

    private void RebuildFolderTagPills()
    {
        FolderTagsWrap.Children.Clear();
        if (State == null || string.IsNullOrEmpty(State.CurrentFolder)) return;

        foreach (var tag in State.CaseTagStore.AllTags())
        {
            bool active = State.CaseTagStore.HasTag(tag, State.CurrentFolder);
            var btn = new Button
            {
                Content = tag,
                Margin = new Thickness(2),
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 11,
                Style = (Style)FindResource(active ? "AccentButtonStyle" : "DarkButtonStyle")
            };
            var captured = tag;
            btn.Click += (_, _) =>
            {
                State.ToggleCaseTagForFolder(captured, State.CurrentFolder);
                RebuildFolderTagPills();
            };
            FolderTagsWrap.Children.Add(btn);
        }
    }
}
