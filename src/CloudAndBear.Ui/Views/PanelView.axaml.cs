using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Šta traka pokazuje: traka drugog ekrana, traka glavnog ekrana dole (programi, stanje sistema i sat) ili pilula sa okruženjima gore.</summary>
public enum PanelMode
{
    Full,
    Dock,
    Status,
}

public partial class PanelView : UserControl
{
    private PanelMode _mode;

    public PanelView()
    {
        InitializeComponent();
        GlassBack.Shape = Frame;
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

    /// <summary>
    /// <see cref="PanelMode.Full"/> je traka drugog ekrana, <see cref="PanelMode.Dock"/> traka glavnog ekrana dole (Start i programi na
    /// sredini, stanje sistema i sat desno), a <see cref="PanelMode.Status"/> pilula sa okruženjima gore na sredini.
    /// </summary>
    public PanelMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            GlassBack.IsVisible = value != PanelMode.Full;   // pilule imaju staklo, traka drugog ekrana punu boju
            Frame.Classes.Set("pill", value != PanelMode.Full);
            Frame.Classes.Set("appdock", value == PanelMode.Dock);   // ne "dock": tako se zove ploča okruženja (DockStyles)
            Frame.Classes.Set("statuspill", value == PanelMode.Status);
            // traka dole (kao u Windows-u i Plasmi) je preko cele širine: Start i programi na sredini, stanje i sat desno;
            // samo pilula gore se skuplja oko sadržaja
            Parts.Hug = value == PanelMode.Status;
            // deo koji pilula ne pokazuje se ukida iz stabla, da ga provere i fokus ne nalaze dvaput (sat, Start, dugmad programa)
            if (value == PanelMode.Status)
            {
                Parts.Children.Remove(Strip);
                // gore ostaju samo okruženja: ikone stanja, napajanje i sat su u traci dole
                RightPart.Children.Remove(ClockSeparator);
                RightPart.Children.Remove(Tray);
                RightPart.Children.Remove(Clock);
                RightPart.Margin = new Avalonia.Thickness(0, 0, 6, 0);
            }
            if (value == PanelMode.Dock) RightPart.Children.Remove(EnvChip);
            EnvChip.IsVisible = value == PanelMode.Status;
        }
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
