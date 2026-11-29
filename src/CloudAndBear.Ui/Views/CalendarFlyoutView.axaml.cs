using Avalonia.Controls;
using Avalonia.VisualTree;

namespace CloudAndBear.Ui.Views;

public partial class CalendarFlyoutView : UserControl
{
    public CalendarFlyoutView() => InitializeComponent();

    /// <summary>
    /// Tastatura u kalendar, na dugme koje ništa ne briše (Enter odmah posle otvaranja ne sme da obriše obaveštenja).
    /// </summary>
    internal void FocusCalendar() =>
        this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("expand"))?.Focus();
}
