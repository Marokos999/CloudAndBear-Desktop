using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Izbor pozadine: birač (fioka sa leve strane, desno od doka okruženja) i izabrana pozadina.</summary>
public sealed partial class DesktopViewModel
{
    public WallpaperPickerViewModel WallpaperPicker { get; private set; } = null!;

    public ICommand ToggleWallpaperCommand { get; private set; } = null!;

    private void CreateWallpaperPicker()
    {
        WallpaperPicker = new WallpaperPickerViewModel(Services.Wallpapers, Services.Settings);
        ToggleWallpaperCommand = new RelayCommand(() => Toggle(PanelFlyout.Wallpaper));
    }

    /// <summary>Pozadina okruženja, a bez nje izabrana (medved ako nije ništa izabrano ili slike više nema).</summary>
    public WallpaperChoice CurrentWallpaper => Dock?.Selected.Wallpaper ?? Services.Wallpapers.Find(Services.Settings.Current.Wallpaper);

    /// <summary>Birač pozadine je otvoren.</summary>
    public bool IsWallpaperOpen
    {
        get => _flyout == PanelFlyout.Wallpaper;
        set => SetOpen(PanelFlyout.Wallpaper, value);
    }
}
