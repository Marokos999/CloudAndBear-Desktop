using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class PanelView : UserControl
{
    public PanelView()
    {
        InitializeComponent();
        KeyboardStays.Ignore(this);

        // kad dugmad ne staju, točkić ih pomera vodoravno
        Strip.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            Strip.Offset = Strip.Offset.WithX(Strip.Offset.X - (e.Delta.X + e.Delta.Y) * 48);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        // dugme izvršava samo levi klik: srednji otvara još jedan prozor, a desni meni
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (DataContext is not DesktopViewModel desktop || TaskAt(e.Source) is not { } item) return;

            if (e.InitialPressMouseButton == MouseButton.Right) desktop.OpenTaskMenu(item);
            else if (e.InitialPressMouseButton == MouseButton.Middle) desktop.OpenAnother(item);
            else return;

            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Traka na drugom ekranu: Start, aplikacije i sat, bez ikona i brzih podešavanja (kao u Windows-u).</summary>
    public bool IsSecondary
    {
        get => !Tray.IsVisible;
        set => Tray.IsVisible = !value;
    }

    private static TaskbarItemViewModel? TaskAt(object? source) =>
        (source as Avalonia.Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault()?.DataContext as TaskbarItemViewModel;
}
