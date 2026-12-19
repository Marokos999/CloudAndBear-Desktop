using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Šta traka pokazuje: sve (traka drugog ekrana), samo programe (dok dole) ili samo stanje sistema (pilula gore).</summary>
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
    /// Traka preko cele širine (drugi ekran), ili pilula koja stoji na sredini: <see cref="PanelMode.Dock"/> je dok sa programima
    /// (dole), a <see cref="PanelMode.Status"/> sat, mreža, zvuk i baterija (gore).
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
            Parts.Hug = value != PanelMode.Full;
            // deo koji pilula ne pokazuje se ukida iz stabla, da ga provere i fokus ne nalaze dvaput (sat, Start, dugmad programa)
            if (value == PanelMode.Dock) Parts.Children.Remove(RightPart);
            // traka dole je preko cele širine, a Start i programi stoje na njenoj sredini
            if (value == PanelMode.Dock) Parts.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            if (value == PanelMode.Status) Parts.Children.Remove(Strip);
            EnvChip.IsVisible = value == PanelMode.Status;
            ClockSeparator.IsVisible = value == PanelMode.Status;

            // u statusnoj pilulici sat ide u sredinu (posle okruženja), a ne na desni kraj kao na traci
            if (value == PanelMode.Status)
            {
                RightPart.Children.Remove(Clock);
                RightPart.Children.Insert(RightPart.Children.IndexOf(EnvChip) + 1, Clock);
            }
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
