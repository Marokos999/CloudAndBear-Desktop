using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Izbor pozadine: birač (fioka sa leve strane) i karusel preko celog ekrana. Ista je u svim okruženjima.</summary>
public sealed partial class DesktopViewModel
{
    public WallpaperPickerViewModel WallpaperPicker { get; private set; } = null!;

    public ICommand ToggleWallpaperCommand { get; private set; } = null!;

    public ICommand ToggleCarouselCommand { get; private set; } = null!;

    private void CreateWallpaperPicker()
    {
        WallpaperPicker = new WallpaperPickerViewModel(Services.Wallpapers, Services.Settings);
        ToggleWallpaperCommand = new RelayCommand(() => Toggle(PanelFlyout.Wallpaper));
        ToggleCarouselCommand = new RelayCommand(() => Toggle(PanelFlyout.Carousel));
    }

    /// <summary>Izabrana pozadina (medved ako nije ništa izabrano ili slike više nema).</summary>
    public WallpaperChoice CurrentWallpaper => Services.Wallpapers.Find(Services.Settings.Current.Wallpaper);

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
