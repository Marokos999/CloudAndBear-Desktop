using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Dok uz levu ivicu (okruženja i programi); stanje je u <see cref="ViewModels.DockViewModel"/>.</summary>
public partial class DockView : UserControl
{
    public DockView()
    {
        InitializeComponent();
        DockGlass.Shape = DockFrame;

        // desni klik na program u doku: meni (otvori, otkači iz okruženja)
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Right || DataContext is not DesktopViewModel desktop) return;
            if ((e.Source as Avalonia.Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault()?.DataContext is not DockAppViewModel app) return;

            desktop.OpenDockAppMenu(app, e.GetPosition(this.FindAncestorOfType<DesktopView>() ?? (Avalonia.Visual)this));
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }
}
