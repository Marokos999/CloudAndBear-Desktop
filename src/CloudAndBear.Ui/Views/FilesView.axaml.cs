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
}
