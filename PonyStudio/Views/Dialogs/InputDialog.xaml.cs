using System.Windows;
using System.Windows.Input;

namespace PonyStudio.Views.Dialogs;

public partial class InputDialog : Window
{
    public string ResultText => InputBox.Text;

    public InputDialog(string title, string prompt, string initialValue = "")
    {
        InitializeComponent();
        Title = title;
        PromptLabel.Text = prompt;
        InputBox.Text = initialValue;
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            DialogResult = true;
            Close();
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }

    public static string? Show(Window? owner, string title, string prompt, string initialValue = "")
    {
        var dlg = new InputDialog(title, prompt, initialValue);
        if (owner != null) dlg.Owner = owner;
        return dlg.ShowDialog() == true ? dlg.ResultText : null;
    }
}
