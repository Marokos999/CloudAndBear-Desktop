using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Slike pozadina: puna slika, sličica za birač i pozadine koje pravimo u kodu (preliv boja našeg izgleda).</summary>
public static class WallpaperImages
{
    private const string BearUri = "avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg";

    /// <summary>Puna slika za pozadinu (generisana u 960×540, razvlači se kao UniformToFill).</summary>
    public static Bitmap Load(WallpaperChoice choice) => choice.Kind switch
    {
        WallpaperKind.Generated => Generate(choice.Id, 960, 540),
        WallpaperKind.File => new Bitmap(choice.Path!),
        _ => new Bitmap(AssetLoader.Open(new Uri(BearUri))),
    };

    /// <summary>Mala slika za birač (širina u pikselima, razmera 16:9 za generisane).</summary>
    public static Bitmap Thumbnail(WallpaperChoice choice, int width)
    {
        switch (choice.Kind)
        {
            case WallpaperKind.Generated:
                return Generate(choice.Id, width, width * 9 / 16);
            case WallpaperKind.File:
                using (var file = File.OpenRead(choice.Path!)) return Bitmap.DecodeToWidth(file, width);
            default:
                using (var asset = AssetLoader.Open(new Uri(BearUri))) return Bitmap.DecodeToWidth(asset, width);
        }
    }

    // preliv: gornja i donja boja, a preko njih svetla mrlja (sjaj) u datoj tački; sve iz boja našeg izgleda
    private sealed record Gradient(uint Top, uint Bottom, uint Glow, double GlowX, double GlowY, double GlowRadius, double GlowStrength);

    private static readonly Dictionary<string, Gradient> Gradients = new()
    {
        ["noc"] = new(0x0A1420, 0x16304A, 0x2D4C70, 0.25, 0.20, 0.60, 0.80),
        ["zora"] = new(0x0A1420, 0x3A2418, 0xFF7A1A, 0.80, 1.05, 0.70, 0.55),
        ["magla"] = new(0x0E1B2A, 0x1F4B5C, 0x5FB3B0, 0.50, 0.00, 0.90, 0.25),
        ["ugalj"] = new(0x080B0F, 0x1A1F26, 0x3F6A99, 0.90, 0.10, 0.50, 0.25),
        // pozadine okruženja (u boji njihovog akcenta); nisu u biraču
        ["oblak"] = new(0x0A1420, 0x0F3556, 0x38BDF8, 0.65, 0.10, 0.90, 0.45),
        ["mreza"] = new(0x07141A, 0x0E3B3C, 0x2DD4BF, 0.20, 1.00, 0.85, 0.45),
        ["stit"] = new(0x0D0B1A, 0x261C45, 0xA78BFA, 0.50, 0.00, 0.80, 0.40),
    };

    /// <summary>Pravi pozadinu iz preliva (nepoznat id daje "noc").</summary>
    public static WriteableBitmap Generate(string id, int width, int height)
    {
        var gradient = Gradients.GetValueOrDefault(id) ?? Gradients["noc"];
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        var pixels = new int[width * height];
        var aspect = width / (double)height;
        for (var y = 0; y < height; y++)
        {
            var t = y / (double)Math.Max(1, height - 1);
            for (var x = 0; x < width; x++)
            {
                var dx = (x / (double)width - gradient.GlowX) * aspect;
                var dy = y / (double)height - gradient.GlowY;
                var glow = Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy) / gradient.GlowRadius);
                var weight = glow * glow * gradient.GlowStrength;
                var r = Mix(Channel(gradient.Top, 16), Channel(gradient.Bottom, 16), t);
                var g = Mix(Channel(gradient.Top, 8), Channel(gradient.Bottom, 8), t);
                var b = Mix(Channel(gradient.Top, 0), Channel(gradient.Bottom, 0), t);
                r = Mix(r, Channel(gradient.Glow, 16), weight);
                g = Mix(g, Channel(gradient.Glow, 8), weight);
                b = Mix(b, Channel(gradient.Glow, 0), weight);
                pixels[y * width + x] = unchecked((int)(0xFF000000u | (uint)r << 16 | (uint)g << 8 | (uint)b));
            }
        }

        using var frame = bitmap.Lock();
        for (var y = 0; y < height; y++) Marshal.Copy(pixels, y * width, frame.Address + y * frame.RowBytes, width);
        return bitmap;
    }

    private static double Channel(uint color, int shift) => (color >> shift) & 0xFF;

    private static int Mix(double from, double to, double weight) => (int)Math.Round(from + (to - from) * weight);
}
