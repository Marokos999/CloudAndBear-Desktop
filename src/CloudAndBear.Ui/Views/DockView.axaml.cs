using Avalonia.Controls;

namespace CloudAndBear.Ui.Views;

/// <summary>Dok uz levu ivicu (okruženja i programi); stanje je u <see cref="ViewModels.DockViewModel"/>.</summary>
public partial class DockView : UserControl
{
    public DockView()
    {
        InitializeComponent();
        DockGlass.Shape = DockFrame;
    }
}
