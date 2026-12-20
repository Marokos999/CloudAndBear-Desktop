using Avalonia;
using Avalonia.LinuxFramebuffer.Output;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Surfaces;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;

namespace CloudAndBear.Device;

/// <summary>
/// Omotač oko Avalonijinog DRM izlaza: ekran računara crta i dalje <see cref="DrmOutput"/>, a spoljni monitor dobija
/// sliku pre nego što se ona prikaže. Kad se slika preslikava, to je ista slika. Kad je radna površina proširena
/// (<see cref="Arrangement"/>), desktop se crta na veću površinu (<see cref="OffscreenSurface"/>), ekran računara
/// dobija svoj deo, a monitor svoj.
/// </summary>
internal sealed class ScreenOutput(DrmOutput inner) : IGlOutputBackend, IGlPlatformSurface
{
    private readonly OffscreenSurface _surface = new();
    private volatile ScreenArrangement? _arrangement;

    public ExternalMonitor? Monitor { get; set; }

    /// <summary>Tok za deljenje ekrana: dobija sliku ekrana računara dok deljenje traje.</summary>
    public PipeWireCast? Cast { get; set; }

    /// <summary>Snimak ekrana: čita gotovu sliku cele radne površine kad je zatražena.</summary>
    public FrameGrabber? Grabber { get; set; }

    /// <summary>"Samo drugi ekran" je izabran: ekran računara je crn dok monitor zaista prikazuje sliku.</summary>
    public Func<bool>? PanelBlack { get; set; }

    /// <summary>Raspored proširene radne površine; null = crta se samo ekran računara.</summary>
    public ScreenArrangement? Arrangement
    {
        get => _arrangement;
        set => _arrangement = value;
    }

    public PixelSize PixelSize => _arrangement?.Total ?? inner.PixelSize;

    public double Scaling
    {
        get => inner.Scaling;
        set => inner.Scaling = value;
    }

    public IPlatformGraphics PlatformGraphics => inner.PlatformGraphics;

    public bool IsReady => ((IPlatformRenderSurface)inner).IsReady;

    public IGlPlatformSurfaceRenderTarget CreateGlRenderTarget(IGlContext context) =>
        new Target(this, inner.CreateGlRenderTarget(context));

    private sealed class Target(ScreenOutput output, IGlPlatformSurfaceRenderTarget inner) : IGlPlatformSurfaceRenderTarget
    {
        public PlatformRenderTargetState State => inner.State;

        public IGlPlatformSurfaceRenderingSession BeginDraw(IRenderTarget.RenderTargetSceneInfo sceneInfo) =>
            new Session(output, inner.BeginDraw(sceneInfo));

        public void Dispose() => inner.Dispose();
    }

    private sealed class Session : IGlPlatformSurfaceRenderingSession
    {
        private readonly ScreenOutput _output;
        private readonly IGlPlatformSurfaceRenderingSession _inner;
        private readonly ScreenArrangement? _arrangement;   // isti raspored od početka do kraja slike

        public Session(ScreenOutput output, IGlPlatformSurfaceRenderingSession inner)
        {
            _output = output;
            _inner = inner;
            _arrangement = output.Arrangement;
            if (_arrangement is null) return;

            try
            {
                output._surface.Bind(inner.Context, _arrangement.Total);   // Avalonia crta u vezani okvir
            }
            catch (Exception e)
            {
                _arrangement = null;
                output.Arrangement = null;
                output.Monitor?.ExtensionFailed(e.Message);
            }
        }

        public IGlContext Context => _inner.Context;
        public PixelSize Size => _arrangement?.Total ?? _inner.Size;
        public double Scaling => _inner.Scaling;
        public bool IsYFlipped => _inner.IsYFlipped;

        public void Dispose()
        {
            try
            {
                if (_arrangement is { } arrangement)
                {
                    _output._surface.CopyToScreen(arrangement.Panel);
                    _output.Monitor?.Capture(Context, _output._surface.Id, arrangement.Monitor, arrangement.Total.Height);
                    _output.Cast?.Capture(Context, _output._surface.Id, arrangement.Panel, arrangement.Total.Height);
                    _output.Grabber?.Capture(Context, _output._surface.Id, arrangement.Total);
                }
                else
                {
                    _output.Monitor?.Capture(Context, 0, new PixelRect(_inner.Size), _inner.Size.Height);
                    _output.Cast?.Capture(Context, 0, new PixelRect(_inner.Size), _inner.Size.Height);
                    _output.Grabber?.Capture(Context, 0, _inner.Size);
                    // tek pošto su monitor, deljenje i snimak dobili sliku; bez monitora koji prikazuje ekran ostaje upaljen
                    if (_output.PanelBlack?.Invoke() == true && _output.Monitor?.IsPresenting == true) _output._surface.Black(Context);
                }
            }
            finally
            {
                _inner.Dispose();   // tek sada slika ide na ekran računara
            }
        }
    }
}
