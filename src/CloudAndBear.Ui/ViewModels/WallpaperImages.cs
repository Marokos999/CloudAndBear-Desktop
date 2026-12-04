using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Slike pozadina: puna slika i sličica za birač i karusel.</summary>
public static class WallpaperImages
{
    private const string BearUri = "avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg";

    /// <summary>Puna slika za pozadinu (razvlači se kao UniformToFill).</summary>
    public static Bitmap Load(WallpaperChoice choice) => choice.Kind switch
    {
        WallpaperKind.File => new Bitmap(choice.Path!),
        _ => new Bitmap(AssetLoader.Open(new Uri(BearUri))),
    };

    /// <summary>Mala slika za birač (širina u pikselima).</summary>
    public static Bitmap Thumbnail(WallpaperChoice choice, int width)
    {
        switch (choice.Kind)
        {
            case WallpaperKind.File:
                using (var file = File.OpenRead(choice.Path!)) return Bitmap.DecodeToWidth(file, width);
            default:
                using (var asset = AssetLoader.Open(new Uri(BearUri))) return Bitmap.DecodeToWidth(asset, width);
        }
    }
}
