using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class WallpaperCarouselView : UserControl
{
    public WallpaperCarouselView()
    {
        InitializeComponent();
        // strelice i Enter stižu i kad je fokus na kartici
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
    }

    private DesktopViewModel? Desktop => DataContext as DesktopViewModel;

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (Desktop is not { } desktop) return;

        switch (e.Key)
        {
            case Key.Left:
                desktop.WallpaperPicker.Step(-1);
                break;
            case Key.Right:
                desktop.WallpaperPicker.Step(1);
                break;
            case Key.Enter:
                desktop.WallpaperPicker.ApplyHighlighted();
                desktop.CloseFlyouts();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnCardClick(object? sender, RoutedEventArgs e)
    {
        if (Desktop is not { } desktop || sender is not Button { DataContext: WallpaperItemViewModel item }) return;

        if (item.IsHighlighted)
        {
            desktop.WallpaperPicker.ApplyHighlighted();
            desktop.CloseFlyouts();
        }
        else desktop.WallpaperPicker.Highlight(item);
    }
}
