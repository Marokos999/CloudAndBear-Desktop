using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Izbor pozadine: birač (fioka sa leve strane) i karusel preko celog ekrana. Izbor važi za okruženje u kom si: DevOps pamti
/// opštu pozadinu, a ostala okruženja svaka svoju (bez izbora ostaje njihova planinska).
/// </summary>
public sealed partial class DesktopViewModel
{
    public WallpaperPickerViewModel WallpaperPicker { get; private set; } = null!;

    public ICommand ToggleWallpaperCommand { get; private set; } = null!;

    public ICommand ToggleCarouselCommand { get; private set; } = null!;

    private void CreateWallpaperPicker()
    {
        WallpaperPicker = new WallpaperPickerViewModel(Services.Wallpapers, Services.Settings,
            () => Dock.Selected.Wallpaper is null ? null : Dock.Selected.Key, () => CurrentWallpaper.Id);
        ToggleWallpaperCommand = new RelayCommand(() => Toggle(PanelFlyout.Wallpaper));
        ToggleCarouselCommand = new RelayCommand(() => Toggle(PanelFlyout.Carousel));
    }

    /// <summary>Pozadina okruženja (izabrana za njega ili njegova planinska), a u DevOps-u opšta izabrana.</summary>
    public WallpaperChoice CurrentWallpaper
    {
        get
        {
            if (Dock?.Selected is { Wallpaper: { } own } environment)
                return Services.Settings.Current.EnvironmentWallpapers?.GetValueOrDefault(environment.Key) is { } id
                    ? Services.Wallpapers.Find(id)
                    : own;

            return Services.Wallpapers.Find(Services.Settings.Current.Wallpaper);
        }
    }

    /// <summary>Birač pozadine je otvoren.</summary>
    public bool IsWallpaperOpen
    {
        get => _flyout == PanelFlyout.Wallpaper;
        set => SetOpen(PanelFlyout.Wallpaper, value);
    }

    /// <summary>Karusel pozadina je otvoren.</summary>
    public bool IsCarouselOpen
    {
        get => _flyout == PanelFlyout.Carousel;
        set => SetOpen(PanelFlyout.Carousel, value);
    }
}
