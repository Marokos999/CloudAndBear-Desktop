using Avalonia;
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

    /// <summary>Od kog pomeraja (u tačkama) pritisak na dugme programa postaje prevlačenje.</summary>
    public const double DragStart = 12;

    private TaskbarItemViewModel? _dragged;
    private Avalonia.Point _dragFrom;
    private bool _dragging;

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

        // prevlačenje dugmeta programa menja redosled zakačenih (kao u Windows-u); kratak pomeraj je i dalje klik
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            _dragged = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? TaskAt(e.Source) : null;
            _dragFrom = e.GetPosition(this);
            _dragging = false;
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_dragged is not null && Math.Abs(e.GetPosition(this).X - _dragFrom.X) >= DragStart) _dragging = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            var item = _dragged;
            _dragged = null;
            if (item is null || !_dragging || DataContext is not DesktopViewModel desktop) return;

            _dragging = false;
            e.Pointer.Capture(null);   // dugme se vraća iz pritisnutog izgleda i ne izvršava klik
            e.Handled = true;
            var at = e.GetPosition(this);
            var target = this.GetVisualDescendants().OfType<Button>()
                .Where(b => b.DataContext is TaskbarItemViewModel && b.IsEffectivelyVisible && b.TranslatePoint(default, this) is { } corner
                            && at.X >= corner.X && at.X < corner.X + b.Bounds.Width)
                .Select(b => (TaskbarItemViewModel)b.DataContext!).FirstOrDefault();
            if (target is not null) desktop.ReorderTask(item, target);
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
