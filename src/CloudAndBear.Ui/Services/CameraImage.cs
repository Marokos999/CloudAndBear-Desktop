using System.Runtime.InteropServices;
using SkiaSharp;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Softverska obrada slike sa kamere u programu Kamera: izoštravanje i uvećanje fotografije. Kamera sa malom slikom
/// (640×480) time ne dobija nove detalje, ali ivice su jasnije i fotografija je veća (do 2K).
/// </summary>
public static class CameraImage
{
    /// <summary>Širine fotografije za izbor; 0 je veličina koju daje kamera, 2560 je 2K.</summary>
    public static IReadOnlyList<int> PhotoWidths { get; } = [0, 1280, 1920, 2560];

    // razlika od četiri suseda ispod koje se piksel ne dira (6 nijansi po susedu)
    private const int NoiseFloor = 24;

    /// <summary>
    /// Izoštrava sliku (B, G, R, A): svakom pikselu se dodaje razlika od proseka četiri suseda. <paramref name="amount"/>
    /// je 0..100; 0 vraća istu sliku. Ravne površine ostaju iste, pa se šum pojačava samo na ivicama i zrnu.
    /// </summary>
    public static CameraFrame Sharpen(CameraFrame frame, int amount)
    {
        amount = Math.Clamp(amount, 0, 100);
        var (width, height) = (frame.Width, frame.Height);
        if (amount == 0 || width < 3 || height < 3 || frame.Pixels.Length < width * height * 4) return frame;

        var source = frame.Pixels;
        var target = new byte[source.Length];
        // jačina u 256-inama: na 100 se dodaje 1,5 razlike od proseka suseda
        var strength = amount * 384 / 100;
        var stride = width * 4;
        for (var y = 0; y < height; y++)
        {
            var row = y * stride;
            if (y == 0 || y == height - 1)
            {
                Buffer.BlockCopy(source, row, target, row, stride);
                continue;
            }

            Buffer.BlockCopy(source, row, target, row, 4);
            Buffer.BlockCopy(source, row + stride - 4, target, row + stride - 4, 4);
            for (var at = row + 4; at < row + stride - 4; at += 4)
            {
                for (var c = 0; c < 3; c++)
                {
                    var i = at + c;
                    var center = source[i];
                    var around = source[i - 4] + source[i + 4] + source[i - stride] + source[i + stride];
                    // male razlike su šum senzora (zrno u slabom svetlu): ne pojačavaju se, a veće se umanjuju za prag
                    var difference = center * 4 - around;
                    difference = difference > NoiseFloor ? difference - NoiseFloor : difference < -NoiseFloor ? difference + NoiseFloor : 0;
                    var value = center + (difference * strength >> 10);
                    target[i] = (byte)(value < 0 ? 0 : value > 255 ? 255 : value);
                }

                target[at + 3] = 255;
            }
        }

        return new CameraFrame(width, height, target);
    }

    /// <summary>
    /// Smanjuje šum senzora (zrno u slabom svetlu) usrednjavanjem kroz vreme: piksel koji se od prethodne slike razlikuje
    /// malo je šum, pa se meša sa prethodnim (tri četvrtine stare vrednosti); veća razlika je pokret i uzima se nova vrednost,
    /// da ništa ne ostavlja trag. <paramref name="previous"/> je prethodni izlaz ove funkcije (ili null za prvu sliku).
    /// </summary>
    public static CameraFrame Denoise(CameraFrame? previous, CameraFrame frame)
    {
        if (previous is null || previous.Width != frame.Width || previous.Height != frame.Height || previous.Pixels.Length != frame.Pixels.Length) return frame;

        var (old, current) = (previous.Pixels, frame.Pixels);
        var (width, height) = (frame.Width, frame.Height);
        var target = new byte[current.Length];

        // promena svakog piksela (zbir tri boje, sa znakom), pa zbir po kvadratu 3×3: šum se u okolini poništi, a pokret
        // menja sve piksele u istom smeru. Tako usamljen piksel sa jakim šumom ne prolazi kao pokret (ne ostaju tačkice).
        var change = new int[width * height];
        for (int i = 0, at = 0; i < change.Length; i++, at += 4)
            change[i] = current[at] - old[at] + current[at + 1] - old[at + 1] + current[at + 2] - old[at + 2];
        var rows = new int[width * height];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
                rows[row + x] = change[row + x] + (x > 0 ? change[row + x - 1] : 0) + (x < width - 1 ? change[row + x + 1] : 0);
        }

        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                var around = rows[row + x] + (y > 0 ? rows[row + x - width] : 0) + (y < height - 1 ? rows[row + x + width] : 0);
                // prosečna promena jedne boje u okolini, u 16-inama nijanse (27 = 9 piksela × 3 boje)
                var motion = Math.Abs(around) * 16 / 27;
                // udeo nove slike u 256-inama: četvrtina dok je mirno, cela slika kad je pokret, između postepeno
                var share = motion <= MotionStart ? 64 : motion >= MotionFull ? 256 : 64 + (motion - MotionStart) * 192 / (MotionFull - MotionStart);
                var at = (row + x) * 4;
                for (var c = 0; c < 3; c++)
                    target[at + c] = (byte)(old[at + c] + ((current[at + c] - old[at + c]) * share + 128 >> 8));
                target[at + 3] = 255;
            }
        }

        return new CameraFrame(width, height, target);
    }

    // prosečna promena u okolini (u 16-inama nijanse) do koje je slika mirna i od koje je sigurno pokret
    private const int MotionStart = 3 * 16, MotionFull = 10 * 16;

    /// <summary>Veličina fotografije za traženu širinu: isti odnos strana, nikad manja od slike sa kamere.</summary>
    public static CameraSize PhotoSize(int width, int height, int wantedWidth) =>
        wantedWidth <= width || width <= 0 ? new CameraSize(width, height) : new CameraSize(wantedWidth, (int)Math.Round(height * (double)wantedWidth / width));

    /// <summary>Širine na koje se živa slika može uvećati, od najveće: samo veće od onoga što kamera sama daje.</summary>
    public static IReadOnlyList<int> LiveWidths(int cameraWidth) => cameraWidth <= 0 ? [] : [.. new[] { 1920, 1280 }.Where(w => w > cameraWidth)];

    /// <summary>Uvećava živu sliku na traženu širinu (glatko, isti odnos strana); manja ili ista širina vraća istu sliku.</summary>
    public static CameraFrame Enlarge(CameraFrame frame, int wantedWidth)
    {
        var size = PhotoSize(frame.Width, frame.Height, wantedWidth);
        if (size.Width == frame.Width) return frame;

        using var original = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(frame.Pixels, 0, original.GetPixels(), Math.Min(frame.Pixels.Length, original.ByteCount));
        using var large = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        original.ScalePixels(large, new SKSamplingOptions(SKCubicResampler.CatmullRom));
        var pixels = new byte[size.Width * size.Height * 4];
        for (var y = 0; y < size.Height; y++) Marshal.Copy(large.GetPixels() + y * large.RowBytes, pixels, y * size.Width * 4, size.Width * 4);
        return new CameraFrame(size.Width, size.Height, pixels);
    }

    /// <summary>PNG slike sa kamere: izoštrena, pa uvećana na traženu širinu (glatko, bikubno).</summary>
    public static byte[] Png(CameraFrame frame, int wantedWidth, int sharpen)
    {
        var size = PhotoSize(frame.Width, frame.Height, wantedWidth);
        frame = Sharpen(frame, sharpen);
        using var original = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(frame.Pixels, 0, original.GetPixels(), Math.Min(frame.Pixels.Length, original.ByteCount));
        if (size.Width == frame.Width)
        {
            using var same = original.Encode(SKEncodedImageFormat.Png, 100);
            return same.ToArray();
        }

        using var large = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        original.ScalePixels(large, new SKSamplingOptions(SKCubicResampler.CatmullRom));
        using var data = large.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
