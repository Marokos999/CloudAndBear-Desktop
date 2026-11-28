using Avalonia;
using Avalonia.LinuxFramebuffer.Output;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Surfaces;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;

namespace CloudAndBear.Device;

/// <summary>
/// Omotač oko Avalonijinog DRM izlaza: ekran laptopa crta i dalje <see cref="DrmOutput"/>, a pre nego što se gotova
/// slika prikaže, dobija je i <paramref name="capture"/> (spoljni monitor).
/// </summary>
internal sealed class MirrorOutput(DrmOutput inner, Action<IGlContext, PixelSize> capture) : IGlOutputBackend, IGlPlatformSurface
{
    public PixelSize PixelSize => inner.PixelSize;

    public double Scaling
    {
        get => inner.Scaling;
        set => inner.Scaling = value;
    }

    public IPlatformGraphics PlatformGraphics => inner.PlatformGraphics;

    public bool IsReady => ((IPlatformRenderSurface)inner).IsReady;

    public IGlPlatformSurfaceRenderTarget CreateGlRenderTarget(IGlContext context) =>
        new Target(inner.CreateGlRenderTarget(context), capture);

    private sealed class Target(IGlPlatformSurfaceRenderTarget inner, Action<IGlContext, PixelSize> capture) : IGlPlatformSurfaceRenderTarget
    {
        public PlatformRenderTargetState State => inner.State;

        public IGlPlatformSurfaceRenderingSession BeginDraw(IRenderTarget.RenderTargetSceneInfo sceneInfo) =>
            new Session(inner.BeginDraw(sceneInfo), capture);

        public void Dispose() => inner.Dispose();
    }

    private sealed class Session(IGlPlatformSurfaceRenderingSession inner, Action<IGlContext, PixelSize> capture) : IGlPlatformSurfaceRenderingSession
    {
        public IGlContext Context => inner.Context;
        public PixelSize Size => inner.Size;
        public double Scaling => inner.Scaling;
        public bool IsYFlipped => inner.IsYFlipped;

        public void Dispose()
        {
            try
            {
                capture(inner.Context, inner.Size);
            }
            finally
            {
                inner.Dispose();   // tek sada slika ide na ekran laptopa
            }
        }
    }
}
