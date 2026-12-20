using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class FilesView : UserControl
{
    public FilesView()
    {
        InitializeComponent();
        FileList.AddHandler(PointerReleasedEvent, OnListReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        FileList.KeyDown += OnMenuKey;
        // prevlačenje reda na prozor programa (npr. fajl u pregledač); kratak pomeraj ostaje običan klik
        FileList.AddHandler(PointerPressedEvent, OnDragPressed, RoutingStrategies.Tunnel);
        FileList.AddHandler(PointerMovedEvent, OnDragMoved, RoutingStrategies.Tunnel);
        FileList.AddHandler(PointerReleasedEvent, OnDragReleased, RoutingStrategies.Tunnel);
        FileList.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(cancel: true), RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is FilesViewModel files) files.PropertyChanged += OnChanged;
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not FilesViewModel files) return;

        // polje za ime dobija tastaturu čim se pojavi, a posle njega (i posle novog foldera) opet spisak. Kasnije od
        // spiska koji tek vraća sebi tastaturu (posle menija na desni klik).
        if (e.PropertyName == nameof(FilesViewModel.IsNaming) && files.IsNaming)
            Dispatcher.UIThread.Post(() =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            }, DispatcherPriority.Background);
        else if (e.PropertyName is nameof(FilesViewModel.Selected) && files.Selected is not null && IsKeyboardFocusWithin && !NameBox.IsFocused)
            FileList.FocusSelected();
    }

    // desni klik: red pod mišem postaje izabran (prazan prostor ne bira ništa), pa meni na mestu miša
    private void OnListReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || DataContext is not FilesViewModel files
            || this.FindAncestorOfType<DesktopView>() is not { } desktop) return;

        var row = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as FileRow;
        files.Selected = row;
        desktop.ShowContextMenu(files.ContextMenu(row is not null), e.GetPosition(desktop));
        e.Handled = true;
    }

    // taster "meni" (ili Shift+F10): isti meni, uz izabrani red
    private void OnMenuKey(object? sender, KeyEventArgs e)
    {
        if (!DesktopShortcuts.IsMenuKey(e) || DataContext is not FilesViewModel files
            || this.FindAncestorOfType<DesktopView>() is not { } desktop) return;

        var row = files.Selected is { } selected ? FileList.ContainerFromItem(selected) as Control : null;
        var anchor = row ?? FileList;
        if (anchor.TranslatePoint(new Point(48, row is null ? 24 : row.Bounds.Height), desktop) is not { } at) return;

        desktop.ShowContextMenu(files.ContextMenu(row is not null), at);
        e.Handled = true;
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as FilesViewModel)?.Open.Execute(null);

    /// <summary>Od kog pomeraja pritisak na red postaje prevlačenje.</summary>
    public const double DragStart = 12;

    private FileRow? _dragRow;
    private Point _dragFrom;
    private bool _dragging;

    private void OnDragPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragging = false;
        _dragRow = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            ? (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as FileRow : null;
        _dragFrom = e.GetPosition(this);
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if (_dragRow is not { } row || this.FindAncestorOfType<DesktopView>() is not { } desktop) return;

        if (!_dragging)
        {
            var at = e.GetPosition(this);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Math.Abs(at.X - _dragFrom.X) + Math.Abs(at.Y - _dragFrom.Y) < DragStart) return;

            _dragging = true;
            e.Pointer.Capture(FileList);   // pokazivač izlazi iz prozora Fajlova, a pomeraji i dalje stižu ovde
            desktop.BeginFileDrag([row.Entry.FullPath], row.Name, e.GetPosition(desktop));
            return;
        }

        desktop.MoveFileDrag(e.GetPosition(desktop));
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
        {
            _dragRow = null;
            return;
        }

        this.FindAncestorOfType<DesktopView>()?.MoveFileDrag(e.GetPosition(this.FindAncestorOfType<DesktopView>()!));
        EndDrag(cancel: false);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void EndDrag(bool cancel)
    {
        if (!_dragging) return;

        _dragging = false;
        _dragRow = null;
        this.FindAncestorOfType<DesktopView>()?.EndFileDrag(cancel);
    }
}
