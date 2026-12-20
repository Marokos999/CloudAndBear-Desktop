using System.Runtime.InteropServices;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Slika programa koja živi na grafičkoj kartici (dmabuf, protokol <c>linux-dmabuf</c>): desktop je ne kopira kroz
/// procesor, nego je crta kao teksturu. Jedna ravan (ARGB/XRGB i slični formati). Fajl se zatvara kad program uništi
/// bafer; tekstura koja je već napravljena ostaje dok se crta.
/// </summary>
public sealed class GpuBuffer(int width, int height, uint format, ulong modifier, int fd, uint offset, uint stride, bool opaque)
{
    /// <summary>Program nije naveo raspored memorije (DRM_FORMAT_MOD_INVALID): važi onaj koji drajver sam pamti.</summary>
    public const ulong NoModifier = 0x00ffffffffffffff;

    private int _fd = fd;

    public int Width { get; } = width;
    public int Height { get; } = height;

    /// <summary>DRM oznaka formata (fourcc), na primer <c>AR24</c>.</summary>
    public uint Format { get; } = format;

    public ulong Modifier { get; } = modifier;
    public uint Offset { get; } = offset;
    public uint Stride { get; } = stride;
    public bool Opaque { get; } = opaque;

    public bool IsClosed => Volatile.Read(ref _fd) < 0;

    /// <summary>Daje fajl dok je otvoren (pod zaključavanjem, da ga zatvaranje ne pretekne); false kad je zatvoren.</summary>
    public bool Use(Action<int> action)
    {
        lock (this)
        {
            if (_fd < 0) return false;

            action(_fd);
            return true;
        }
    }

    public void Close()
    {
        lock (this)
        {
            if (_fd < 0) return;

            if (OperatingSystem.IsLinux()) close(_fd);
            _fd = -1;
        }
    }

    [DllImport("libc")] private static extern int close(int fd);
}

/// <summary>Stanje GPU prikaza: prva greška pri uvozu slike gasi ga za programe koji se pokrenu posle.</summary>
public static class GpuFrames
{
    private static int _failed;

    public static bool Failed => Volatile.Read(ref _failed) != 0;

    /// <summary>Uvoz slike nije uspeo (javlja se jednom, sa niti crtanja).</summary>
    public static event Action<string>? Problem;

    public static void Fail(string reason)
    {
        if (Interlocked.Exchange(ref _failed, 1) == 0) Problem?.Invoke(reason);
    }

    /// <summary>Bar jedan prozor je poslao sliku sa grafičke kartice (snimak ekrana tada čita gotovu sliku ekrana).</summary>
    public static bool Used { get; private set; }

    public static void Use() => Used = true;

    /// <summary>Za provere.</summary>
    public static void Reset() => Volatile.Write(ref _failed, 0);
}

/// <summary>
/// Gotova slika ekrana sa uređaja (pikseli B, G, R, A, odozgo nadole). Treba za snimak ekrana kad su prozori programa
/// na grafičkoj kartici: takve slike postoje samo na niti crtanja, pa ih crtanje u bitmapu ne vidi.
/// </summary>
public interface IScreenGrabber
{
    Task<ScreenFrame?> GrabAsync();
}

public sealed record ScreenFrame(byte[] Pixels, int Width, int Height);
