using Avalonia;

namespace CloudAndBear.Device;

/// <summary>
/// <c>CloudAndBear.Device --cast-probe [--seconds N]</c>: otvara tok za deljenje ekrana sa probnom slikom (pruge koje se
/// pomeraju) i ispisuje broj čvora. Služi da se na uređaju proveri PipeWire strana bez portala i bez desktopa:
/// <c>pw-dump</c> vidi čvor, a program koji ga čita dobija slike.
/// </summary>
internal static class CastProbe
{
    public static int Run(int seconds)
    {
        var size = new PixelSize(640, 360);
        using var cast = new PipeWireCast(Console.WriteLine);
        try
        {
            var node = cast.Start(size);
            Console.WriteLine($"cvor={node}");
            var pixels = new byte[size.Width * size.Height * 4];
            var sent = 0;
            for (var frame = 0; frame < seconds * PipeWireCast.MaxFps && cast.IsActive; frame++)
            {
                for (var y = 0; y < size.Height; y++)
                    for (var x = 0; x < size.Width; x++)
                    {
                        var at = (y * size.Width + x) * 4;
                        pixels[at] = (byte)(x + frame * 4);
                        pixels[at + 1] = (byte)(y * 2);
                        pixels[at + 2] = (byte)(frame * 2);
                        pixels[at + 3] = 255;
                    }

                if (cast.Push(pixels, size, bottomUp: false)) sent++;
                Thread.Sleep(1000 / PipeWireCast.MaxFps);
            }

            Console.WriteLine($"poslato={sent}");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("greska: " + e.Message);
            return 1;
        }
    }
}
