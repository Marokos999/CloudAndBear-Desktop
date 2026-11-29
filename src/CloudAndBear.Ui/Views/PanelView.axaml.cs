using Avalonia.Controls;

namespace CloudAndBear.Ui.Views;

public partial class PanelView : UserControl
{
    public PanelView()
    {
        InitializeComponent();
        KeyboardStays.Ignore(this);
    }
}
