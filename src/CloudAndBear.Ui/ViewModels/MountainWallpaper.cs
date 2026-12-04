using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Pozadine okruženja crtane u kodu: nebo, nekoliko planinskih grebena sa maglom između njih, sneg na vrhovima i šuma u
/// prvom planu. Sve je izvedeno iz semena, pa je slika uvek ista; nema tuđih fotografija ni fajlova u paketu.
/// </summary>
public static class MountainWallpaper
{
    /// <param name="SkyTop">Boja vrha neba.</param>
    /// <param name="Horizon">Boja neba pri horizontu.</param>
    /// <param name="Far">Najdalji greben (utopljen u maglu).</param>
    /// <param name="Near">Najbliža masa (šuma).</param>
    /// <param name="Fog">Boja magle u dolinama.</param>
    /// <param name="Glow">Sjaj na nebu (sunce, mesec ili polarna svetlost).</param>
    /// <param name="Leaf">Boja pojedinih krošanja u prvom planu; 0 znači bez njih.</param>
    private sealed record Scene(int Seed, uint SkyTop, uint Horizon, uint Far, uint Near, uint Fog, uint Glow, double GlowX, double GlowY,
        uint Leaf, int Stars);

    private static readonly Dictionary<string, Scene> Scenes = new()
    {
        ["oblak"] = new(7, 0x123A66, 0xA9D3F0, 0x5E8DB8, 0x061522, 0xC4E0F5, 0xE8F6FF, 0.70, 0.18, 0, 0),
        ["mreza"] = new(19, 0x0B2A30, 0x9CC7C2, 0x4F8488, 0x04100F, 0xB5D8D2, 0xD8F3EC, 0.28, 0.22, 0xA8562A, 0),
        ["stit"] = new(31, 0x0B0820, 0x5B3E86, 0x3C2C66, 0x080512, 0x8A6BC0, 0xC9B2FF, 0.62, 0.16, 0, 420),
    };

    public static bool Has(string id) => Scenes.ContainsKey(id);

    public static WriteableBitmap Generate(string id, int width, int height)
    {
        var scene = Scenes[id];
        var pixels = new int[width * height];

        // nebo sa sjajem
        var aspect = width / (double)height;
        for (var y = 0; y < height; y++)
        {
            var v = y / (double)height;
            var sky = Mix(scene.SkyTop, scene.Horizon, Smooth(v / 0.62));
            for (var x = 0; x < width; x++)
            {
                var dx = (x / (double)width - scene.GlowX) * aspect;
                var dy = v - scene.GlowY;
                var glow = Math.Max(0, 1 - Math.Sqrt(dx * dx + dy * dy) / 0.75);
                var color = Mix(sky, scene.Glow, glow * glow * 0.65);
                var cloud = Fbm(x / (double)height * 2.2, v * 7.0, scene.Seed + 90, 4);
                color = Mix(color, scene.Fog, Math.Max(0, cloud - 0.52) * 1.6 * (1 - v));
                pixels[y * width + x] = Pack(color);
            }
        }

        // zvezde (samo gde ih scena ima)
        var random = new Random(scene.Seed);
        for (var i = 0; i < scene.Stars; i++)
        {
            var x = random.Next(width);
            var y = random.Next((int)(height * 0.5));
            pixels[y * width + x] = Pack(Mix(Unpack(pixels[y * width + x]), 0xFFFFFF, 0.35 + random.NextDouble() * 0.6));
        }

        // grebeni od daljeg ka bližem
        const int layers = 5;
        for (var layer = 0; layer < layers; layer++)
        {
            var depth = layer / (double)(layers - 1);
            var baseline = 0.50 + depth * 0.34;
            var amplitude = 0.30 - depth * 0.17;
            var frequency = 1.5 + depth * 1.6;
            var body = Mix(scene.Far, scene.Near, Math.Pow(depth, 0.75));
            for (var x = 0; x < width; x++)
            {
                var u = x / (double)height;
                var ridge = Fbm(u * frequency, layer * 3.7, scene.Seed + layer, 6);
                var top = (int)((baseline - (ridge - 0.45) * amplitude * 2.0) * height);
                // prvi plan: nazubljena ivica od krošanja
                if (layer == layers - 1)
                {
                    var tooth = Math.Abs((x % 13) - 6) / 6.0;
                    top -= (int)((1 - tooth) * (6 + 22 * Noise(x / 13.0, 0.5, scene.Seed + 55)) * height / 900.0);
                }

                for (var y = Math.Max(0, top); y < height; y++)
                {
                    var below = (y - top) / (double)height;
                    var rock = Fbm(x / (double)height * 9.0 + below * 14, y / (double)height * 16.0, scene.Seed + 40 + layer, 4) - 0.5;
                    var color = Shade(body, 1 + rock * (0.55 - depth * 0.25));

                    // sneg na visokim vrhovima udaljenih grebena: što je vrh viši, to se sneg spušta niže, bez oštrih ivica
                    if (layer < 2)
                    {
                        var peak = Smooth((baseline - top / (double)height - 0.02) / 0.10);
                        var streak = Fbm(x / 22.0 + below * 40, y / 30.0, scene.Seed + 8, 3);
                        var snow = Smooth((peak * 0.11 * streak - below) / 0.02);
                        color = Mix(color, 0xE6F0FA, snow * (0.7 - layer * 0.25));
                    }

                    // magla se skuplja u dnu svakog grebena
                    var mist = Smooth((below - 0.02) / 0.20) * (1 - depth) * 0.85;
                    mist *= 0.65 + 0.7 * Noise(x / 190.0, y / 55.0, scene.Seed + 70 + layer);
                    color = Mix(color, scene.Fog, Math.Min(1, mist));

                    // pojedine krošnje u boji
                    if (scene.Leaf != 0 && layer >= layers - 2)
                    {
                        // meke mrlje boje po celim delovima šume, a u njima sitna zrnasta struktura krošanja
                        var patch = Smooth((Fbm(x / 120.0, y / 70.0, scene.Seed + 23 + layer, 3) - 0.45) / 0.25);
                        var crown = Smooth((Fbm(x / 13.0, y / 17.0, scene.Seed + 29, 4) - 0.38) / 0.28);
                        color = Mix(color, scene.Leaf, patch * crown * (layer == layers - 1 ? 0.48 : 0.34));
                    }

                    pixels[y * width + x] = Pack(color);
                }
            }
        }

        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var frame = bitmap.Lock();
        for (var y = 0; y < height; y++) Marshal.Copy(pixels, y * width, frame.Address + y * frame.RowBytes, width);
        return bitmap;
    }

    // šum vrednosti sa nekoliko oktava, 0..1
    private static double Fbm(double x, double y, int seed, int octaves)
    {
        double sum = 0, weight = 0.5, total = 0;
        for (var i = 0; i < octaves; i++)
        {
            sum += Noise(x, y, seed + i * 101) * weight;
            total += weight;
            x *= 2.03;
            y *= 2.03;
            weight *= 0.52;
        }

        return sum / total;
    }

    private static double Noise(double x, double y, int seed)
    {
        var (x0, y0) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (tx, ty) = (Smooth(x - x0), Smooth(y - y0));
        var top = Lerp(Hash(x0, y0, seed), Hash(x0 + 1, y0, seed), tx);
        var bottom = Lerp(Hash(x0, y0 + 1, seed), Hash(x0 + 1, y0 + 1, seed), tx);
        return Lerp(top, bottom, ty);
    }

    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1103515245u;
            return (h ^ (h >> 16)) / (double)uint.MaxValue;
        }
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static uint Mix(uint from, uint to, double weight)
    {
        weight = Math.Clamp(weight, 0, 1);
        uint Channel(int shift) => (uint)Math.Round(Lerp((from >> shift) & 0xFF, (to >> shift) & 0xFF, weight)) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    private static uint Shade(uint color, double factor)
    {
        uint Channel(int shift) => (uint)Math.Clamp(((color >> shift) & 0xFF) * factor, 0, 255) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    private static int Pack(uint rgb) => unchecked((int)(0xFF000000u | rgb));

    private static uint Unpack(int pixel) => unchecked((uint)pixel) & 0xFFFFFF;
}
