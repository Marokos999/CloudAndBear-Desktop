using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using CloudAndBear.Ui.Services;
using SkiaSharp;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Crta sliku programa koja je na grafičkoj kartici (<see cref="GpuBuffer"/>): na niti crtanja se dmabuf uvozi kao
/// tekstura (EGL slika) i crta Skijom, bez kopiranja kroz procesor.
/// </summary>
internal sealed class GpuDrawOperation(Rect bounds, GpuBuffer buffer, Rect source, Rect target) : ICustomDrawOperation
{
    public Rect Bounds => bounds;

    public bool HitTest(Point p) => false;

    public bool Equals(ICustomDrawOperation? other) => false;   // sadržaj se menja i kad je bafer isti

    public void Dispose()
    {
    }

    public void Render(ImmediateDrawingContext context)
    {
        if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;

        using var lease = feature.Lease();
        if (lease.GrContext is not { } gr || GpuTextures.Get(lease, gr, buffer) is not { } image) return;

        using var paint = new SKPaint();
        paint.Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(lease.CurrentOpacity, 0, 1)));
        lease.SkCanvas.DrawImage(image,
            new SKRect((float)source.X, (float)source.Y, (float)source.Right, (float)source.Bottom),
            new SKRect((float)target.X, (float)target.Y, (float)target.Right, (float)target.Bottom),
            new SKSamplingOptions(SKFilterMode.Linear), paint);
    }
}

/// <summary>Teksture uvezenih slika; koristi ih samo nit crtanja (dok je njen GL kontekst tekući).</summary>
internal static class GpuTextures
{
    private const int EglLinuxDmaBuf = 0x3270, EglWidth = 0x3057, EglHeight = 0x3056, EglFourcc = 0x3271, EglNone = 0x3038;
    private const int EglPlaneFd = 0x3272, EglPlaneOffset = 0x3273, EglPlanePitch = 0x3274, EglModifierLo = 0x3443, EglModifierHi = 0x3444;
    private const int Texture2D = 0x0DE1, Rgba8 = 0x8058, MinFilter = 0x2801, MagFilter = 0x2800, Linear = 0x2601;
    private const int WrapS = 0x2802, WrapT = 0x2803, ClampToEdge = 0x812F;

    private sealed class Entry(GRContext owner, nint display, nint image, uint texture, SKImage picture)
    {
        public GRContext Owner { get; } = owner;
        public nint Display { get; } = display;
        public nint Image { get; } = image;
        public uint Texture { get; } = texture;
        public SKImage Picture { get; } = picture;
        public long Used { get; set; }
    }

    private static readonly Dictionary<GpuBuffer, Entry> Entries = [];
    private static long _swept;

    /// <summary>Slika za crtanje; null kad se bafer ne može uvesti (zatvoren je, ili uvoz na ovoj kartici ne radi).</summary>
    public static SKImage? Get(ISkiaSharpApiLease lease, GRContext gr, GpuBuffer buffer)
    {
        var now = Environment.TickCount64;
        if (Entries.TryGetValue(buffer, out var known) && known.Owner == gr)
        {
            known.Used = now;
            if (now - _swept > 1000) Sweep(lease, gr, now);
            return known.Picture;
        }

        if (GpuFrames.Failed || buffer.IsClosed) return null;

        using var platform = lease.TryLeasePlatformGraphicsApi();
        if (platform?.Context is not IGlContext gl)
        {
            GpuFrames.Fail("desktop ne crta preko OpenGL-a");
            return null;
        }

        try
        {
            if (known is not null) Drop(gl, known);
            Sweep(gl, gr, now);
            if (Import(gl, gr, buffer) is not { } entry) return null;

            entry.Used = now;
            Entries[buffer] = entry;
            return entry.Picture;
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or InvalidOperationException)
        {
            GpuFrames.Fail(e.Message);
            return null;
        }
    }

    private static Entry? Import(IGlContext gl, GRContext gr, GpuBuffer buffer)
    {
        var display = eglGetCurrentDisplay();
        if (display == 0)
        {
            GpuFrames.Fail("nema EGL ekrana na niti crtanja");
            return null;
        }

        nint image = 0;
        var open = buffer.Use(fd =>
        {
            var attributes = new List<nint>
            {
                EglWidth, buffer.Width, EglHeight, buffer.Height, EglFourcc, (nint)buffer.Format,
                EglPlaneFd, fd, EglPlaneOffset, (nint)buffer.Offset, EglPlanePitch, (nint)buffer.Stride,
            };
            if (buffer.Modifier != GpuBuffer.NoModifier)
                attributes.AddRange([EglModifierLo, (nint)(buffer.Modifier & 0xffffffff), EglModifierHi, (nint)(buffer.Modifier >> 32)]);
            attributes.Add(EglNone);
            image = eglCreateImage(display, 0, EglLinuxDmaBuf, 0, attributes.ToArray());
        });
        if (!open) return null;

        if (image == 0)
        {
            GpuFrames.Fail($"eglCreateImage: greška 0x{eglGetError():X}");
            return null;
        }

        var calls = Gl.Of(gl);
        uint texture = 0;
        calls.GenTextures(1, ref texture);
        calls.BindTexture(Texture2D, texture);
        calls.TexParameteri(Texture2D, MinFilter, Linear);
        calls.TexParameteri(Texture2D, MagFilter, Linear);
        calls.TexParameteri(Texture2D, WrapS, ClampToEdge);
        calls.TexParameteri(Texture2D, WrapT, ClampToEdge);
        calls.ImageTargetTexture(Texture2D, image);
        var error = calls.GetError();
        calls.BindTexture(Texture2D, 0);
        gr.ResetContext();   // Skija ne zna da je vezana tekstura promenjena
        SKImage? picture = null;
        if (error == 0)
        {
            using var backend = new GRBackendTexture(buffer.Width, buffer.Height, false, new GRGlTextureInfo(Texture2D, texture, Rgba8));
            picture = SKImage.FromTexture(gr, backend, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888,
                buffer.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        }

        if (picture is not null) return new Entry(gr, display, image, texture, picture);

        calls.DeleteTextures(1, ref texture);
        eglDestroyImage(display, image);
        GpuFrames.Fail(error != 0 ? $"glEGLImageTargetTexture2DOES: greška 0x{error:X}" : "Skija ne prihvata teksturu");
        return null;
    }

    private static void Sweep(ISkiaSharpApiLease lease, GRContext gr, long now)
    {
        if (!Entries.Any(e => Stale(e, gr, now)))
        {
            _swept = now;
            return;
        }

        using var platform = lease.TryLeasePlatformGraphicsApi();
        if (platform?.Context is IGlContext gl) Sweep(gl, gr, now);
    }

    // bafer koji je program uništio i koji se više ne crta: tekstura se briše
    private static void Sweep(IGlContext gl, GRContext gr, long now)
    {
        _swept = now;
        var removed = false;
        foreach (var (buffer, entry) in Entries.Where(e => Stale(e, gr, now)).ToList())
        {
            Entries.Remove(buffer);
            Drop(gl, entry);
            removed = true;
        }

        if (removed) gr.ResetContext();
    }

    private static bool Stale(KeyValuePair<GpuBuffer, Entry> pair, GRContext gr, long now) =>
        pair.Value.Owner != gr || (pair.Key.IsClosed && now - pair.Value.Used > 2000);

    private static void Drop(IGlContext gl, Entry entry)
    {
        entry.Picture.Dispose();
        var texture = entry.Texture;
        Gl.Of(gl).DeleteTextures(1, ref texture);
        eglDestroyImage(entry.Display, entry.Image);
    }

    private sealed class Gl
    {
        private delegate void TexturesCall(int count, ref uint textures);
        private delegate void BindCall(int target, uint texture);
        private delegate void ParameterCall(int target, int name, int value);
        private delegate void ImageCall(int target, nint image);
        private delegate int ErrorCall();

        private static Gl? _calls;
        private static IGlContext? _context;

        private readonly TexturesCall _genTextures, _deleteTextures;
        private readonly BindCall _bindTexture;
        private readonly ParameterCall _texParameteri;
        private readonly ImageCall _imageTargetTexture;
        private readonly ErrorCall _getError;

        private Gl(GlInterface gl)
        {
            T Find<T>(string name) where T : Delegate => gl.GetProcAddress(name) is var address and not 0
                ? Marshal.GetDelegateForFunctionPointer<T>(address) : throw new EntryPointNotFoundException($"OpenGL nema funkciju {name}");
            _genTextures = Find<TexturesCall>("glGenTextures");
            _deleteTextures = Find<TexturesCall>("glDeleteTextures");
            _bindTexture = Find<BindCall>("glBindTexture");
            _texParameteri = Find<ParameterCall>("glTexParameteri");
            _imageTargetTexture = Find<ImageCall>("glEGLImageTargetTexture2DOES");
            _getError = Find<ErrorCall>("glGetError");
        }

        public static Gl Of(IGlContext context)
        {
            if (_calls is null || _context != context) (_calls, _context) = (new Gl(context.GlInterface), context);
            return _calls;
        }

        public void GenTextures(int count, ref uint textures) => _genTextures(count, ref textures);

        public void DeleteTextures(int count, ref uint textures) => _deleteTextures(count, ref textures);

        public void BindTexture(int target, uint texture) => _bindTexture(target, texture);

        public void TexParameteri(int target, int name, int value) => _texParameteri(target, name, value);

        public void ImageTargetTexture(int target, nint image) => _imageTargetTexture(target, image);

        public int GetError() => _getError();
    }

    [DllImport("libEGL.so.1")] private static extern nint eglGetCurrentDisplay();
    [DllImport("libEGL.so.1")] private static extern nint eglCreateImage(nint display, nint context, int target, nint buffer, nint[] attributes);
    [DllImport("libEGL.so.1")] private static extern int eglDestroyImage(nint display, nint image);
    [DllImport("libEGL.so.1")] private static extern int eglGetError();
}
