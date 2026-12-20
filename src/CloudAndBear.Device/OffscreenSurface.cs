using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.OpenGL;

namespace CloudAndBear.Device;

/// <summary>
/// Površina u grafici veća od ekrana računara (proširena radna površina): Avalonia crta na nju, jer koristi okvir koji
/// je vezan kad počne da crta, a ekran računara posle dobija svoj deo. Sve se zove iz niti koja crta. Traži OpenGL ES 3
/// (<c>glBlitFramebuffer</c>).
/// </summary>
internal sealed class OffscreenSurface
{
    private const int Framebuffer = 0x8D40, ReadFramebuffer = 0x8CA8, DrawFramebuffer = 0x8CA9, Renderbuffer = 0x8D41;
    private const int Rgba8 = 0x8058, Depth24Stencil8 = 0x88F0, ColorAttachment = 0x8CE0, DepthStencilAttachment = 0x821A;
    private const int Complete = 0x8CD5, ColorBuffer = 0x4000, Nearest = 0x2600, ScissorTest = 0x0C11;

    private delegate void Generate(int count, out int id);
    private delegate void Delete(int count, ref int id);
    private delegate void BindObject(int target, int id);
    private delegate void Storage(int target, int format, int width, int height);
    private delegate void Attach(int target, int attachment, int renderbufferTarget, int renderbuffer);
    private delegate int CheckStatus(int target);
    private delegate void Blit(int fromX0, int fromY0, int fromX1, int fromY1, int toX0, int toY0, int toX1, int toY1, int mask, int filter);
    private delegate void Capability(int capability);

    private Generate _genFramebuffers = null!, _genRenderbuffers = null!;
    private Delete _deleteFramebuffers = null!, _deleteRenderbuffers = null!;
    private BindObject _bindFramebuffer = null!, _bindRenderbuffer = null!;
    private Storage _storage = null!;
    private Attach _attach = null!;
    private CheckStatus _checkStatus = null!;
    private Blit _blit = null!;
    private Capability _disable = null!;
    private bool _loaded;
    private int _framebuffer, _color, _depth;
    private PixelSize _size;

    /// <summary>Broj okvira površine, za čitanje slike iz nje.</summary>
    public int Id => _framebuffer;

    /// <summary>Vezuje površinu date veličine za crtanje (pravi je kad ne postoji ili je druge veličine).</summary>
    public void Bind(IGlContext context, PixelSize size)
    {
        Load(context.GlInterface);
        if (context.SampleCount > 1) throw new InvalidOperationException("grafika crta sa više uzoraka po tački");

        if (_framebuffer == 0 || size != _size)
        {
            Free();
            _genFramebuffers(1, out _framebuffer);
            _bindFramebuffer(Framebuffer, _framebuffer);
            _color = CreateRenderbuffer(Rgba8, size);
            _depth = CreateRenderbuffer(Depth24Stencil8, size);
            _attach(Framebuffer, ColorAttachment, Renderbuffer, _color);
            _attach(Framebuffer, DepthStencilAttachment, Renderbuffer, _depth);
            var status = _checkStatus(Framebuffer);
            if (status != Complete)
            {
                Free();
                _bindFramebuffer(Framebuffer, 0);
                throw new InvalidOperationException($"grafika ne pravi površinu {size.Width}x{size.Height} (0x{status:x})");
            }

            _size = size;
        }

        _bindFramebuffer(Framebuffer, _framebuffer);
        context.GlInterface.Viewport(0, 0, size.Width, size.Height);
    }

    /// <summary>Prepisuje deo površine (mere od gornjeg levog ugla) na ekran računara i ostavlja njega vezanog.</summary>
    public void CopyToScreen(PixelRect part)
    {
        _disable(ScissorTest);   // ostatak isecanja posle crtanja bi isekao i kopiju
        _bindFramebuffer(ReadFramebuffer, _framebuffer);
        _bindFramebuffer(DrawFramebuffer, 0);
        var bottom = _size.Height - part.Bottom;   // grafika broji redove odozdo
        _blit(part.X, bottom, part.Right, bottom + part.Height, 0, 0, part.Width, part.Height, ColorBuffer, Nearest);
        _bindFramebuffer(Framebuffer, 0);
    }

    /// <summary>
    /// Boji ekran računara u crno ("Samo drugi ekran"): slika je već pročitana za monitor, pa on ostaje kakav jeste. Ne dira
    /// izlaze grafičke kartice, samo ono što se crta.
    /// </summary>
    public void Black(IGlContext context)
    {
        Load(context.GlInterface);
        _disable(ScissorTest);
        _bindFramebuffer(Framebuffer, 0);
        context.GlInterface.ClearColor(0, 0, 0, 1);
        context.GlInterface.Clear(ColorBuffer);
    }

    private int CreateRenderbuffer(int format, PixelSize size)
    {
        _genRenderbuffers(1, out var id);
        _bindRenderbuffer(Renderbuffer, id);
        _storage(Renderbuffer, format, size.Width, size.Height);
        return id;
    }

    private void Free()
    {
        if (_framebuffer != 0) _deleteFramebuffers(1, ref _framebuffer);
        if (_color != 0) _deleteRenderbuffers(1, ref _color);
        if (_depth != 0) _deleteRenderbuffers(1, ref _depth);
        (_framebuffer, _color, _depth) = (0, 0, 0);
    }

    private void Load(GlInterface gl)
    {
        if (_loaded) return;

        T Function<T>(string name)
        {
            var address = gl.GetProcAddress(name);
            if (address == IntPtr.Zero) throw new InvalidOperationException($"grafika nema {name}");
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        _genFramebuffers = Function<Generate>("glGenFramebuffers");
        _genRenderbuffers = Function<Generate>("glGenRenderbuffers");
        _deleteFramebuffers = Function<Delete>("glDeleteFramebuffers");
        _deleteRenderbuffers = Function<Delete>("glDeleteRenderbuffers");
        _bindFramebuffer = Function<BindObject>("glBindFramebuffer");
        _bindRenderbuffer = Function<BindObject>("glBindRenderbuffer");
        _storage = Function<Storage>("glRenderbufferStorage");
        _attach = Function<Attach>("glFramebufferRenderbuffer");
        _checkStatus = Function<CheckStatus>("glCheckFramebufferStatus");
        _blit = Function<Blit>("glBlitFramebuffer");
        _disable = Function<Capability>("glDisable");
        _loaded = true;
    }
}
