using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.Views;

/// <summary>Slike slojeva spoljnog prozora kao bitmape (glavni slojevi ili meniji).</summary>
internal sealed class ClientBitmaps(bool popups) : IDisposable
{
    /// <summary>Deo za crtanje: isečak bitmape i gde ide, od ugla prozora.</summary>
    /// <remarks>Slika na grafičkoj kartici nema bitmapu: crta je <see cref="GpuDrawOperation"/>.</remarks>
    public readonly record struct Piece(WriteableBitmap? Bitmap, Rect Source, Rect Target, GpuBuffer? Gpu = null)
    {
        public void Draw(Avalonia.Media.DrawingContext context, Rect target)
        {
            if (Bitmap is not null) context.DrawImage(Bitmap, Source, target);
            else if (Gpu is not null) context.Custom(new GpuDrawOperation(target, Gpu, Source, target));
        }
    }

    private readonly Dictionary<SurfaceImage, (WriteableBitmap Bitmap, long Version)> _bitmaps = [];

    /// <summary>Prekopira nove slike (pikseli programa važe samo dok traje čitanje).</summary>
    public List<Piece> Update(IClientWindow window)
    {
        var pieces = new List<Piece>();
        var used = new HashSet<SurfaceImage>();
        window.Read(layers =>
        {
            foreach (var layer in layers)
            {
                if (layer.Popup != popups) continue;

                var image = layer.Image;
                var source = layer.Source;
                var area = new Rect(source.X, source.Y, source.Width, source.Height);
                var place = new Rect(layer.X, layer.Y, layer.Width, layer.Height);
                if (image.Gpu is { } gpu)
                {
                    GpuFrames.Use();
                    pieces.Add(new Piece(null, area, place, gpu));
                    continue;
                }

                used.Add(image);
                if (!_bitmaps.TryGetValue(image, out var entry)) entry = (Create(image), -1);
                if (entry.Version != image.Version)
                {
                    Copy(image, entry.Bitmap);
                    entry.Version = image.Version;
                }

                _bitmaps[image] = entry;
                pieces.Add(new Piece(entry.Bitmap, area, place));
            }
        });

        foreach (var stale in _bitmaps.Keys.Where(k => !used.Contains(k)).ToList())
        {
            _bitmaps[stale].Bitmap.Dispose();
            _bitmaps.Remove(stale);
        }

        return pieces;
    }

    public static WriteableBitmap Create(SurfaceImage image) =>
        new(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888,
            image.Opaque ? AlphaFormat.Opaque : AlphaFormat.Premul);

    public static void Copy(SurfaceImage image, WriteableBitmap bitmap)
    {
        using var target = bitmap.Lock();
        var row = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
            Marshal.Copy(image.Pixels, y * image.Stride, target.Address + y * target.RowBytes, row);
    }

    public void Dispose()
    {
        foreach (var (bitmap, _) in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
    }
}
