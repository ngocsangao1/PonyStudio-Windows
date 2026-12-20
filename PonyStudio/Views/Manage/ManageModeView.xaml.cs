using System.Windows.Controls;

namespace PonyStudio.Views.Manage;

public partial class ManageModeView : UserControl
{
    public ManageModeView()
    {
        InitializeComponent();
    }

    public int EstimateGridColumns() => BrowserView.EstimateGridColumns();
}
