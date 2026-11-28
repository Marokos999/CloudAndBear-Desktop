using System.Runtime.InteropServices;
using CloudAndBear.Ui.Services;
using NWayland.Protocols.XdgDecorationUnstableV1;
using NWayland.Protocols.XdgShell;

namespace CloudAndBear.Wayland;

/// <summary>xdg_surface: površina koja ima ulogu u ljusci.</summary>
internal sealed class ShellSurface(Surface surface)
{
    public Surface Surface { get; } = surface;

    public XdgSurface.Server Resource { get; set; } = null!;

    public ClientWindow? Window { get; set; }

    /// <summary>Deo površine koji je sam prozor (bez senki koje program crta oko njega).</summary>
    public (int X, int Y, int Width, int Height)? Geometry { get; set; }
}

/// <summary>Prozor programa (xdg_toplevel), kakvog ga vidi desktop.</summary>
internal sealed class ClientWindow(Compositor compositor, ShellSurface shell) : IClientWindow
{
    private volatile string _title = "";
    private volatile string _appId = "";
    private volatile bool _closed;
    private bool _configured;
    private bool _mapped;
    private bool _focused;
    private (int Width, int Height) _requested;

    public Surface Surface => shell.Surface;

    public XdgToplevel.Server Toplevel { get; set; } = null!;

    public ZxdgToplevelDecorationV1.Server? Decoration { get; set; }

    public string Title => _title;

    public string AppId => _appId;

    public int Width { get; private set; }

    public int Height { get; private set; }

    public bool IsClosed => _closed;

    public bool NeedsFirstConfigure => !_configured;

    public event Action? Changed;

    public event Action? Closed;

    public void SetTitle(string title)
    {
        _title = title;
        if (_mapped) Changed?.Invoke();
    }

    public void SetAppId(string appId) => _appId = appId;

    /// <summary>Javlja programu veličinu i stanje; on odgovara novom slikom.</summary>
    public void SendConfigure()
    {
        if (_closed || Toplevel.IsDisposed) return;

        _configured = true;
        Decoration?.Configure(ZxdgToplevelDecorationV1.ModeEnum.ServerSide);   // okvir crtamo mi
        // "priljubljen" sa svih strana: program popunjava tačno zadatu veličinu (terminal je ne zaokružuje na cela polja)
        // i ne crta senke oko prozora
        Span<uint> states = stackalloc uint[5];
        var count = 0;
        if (_focused) states[count++] = (uint)XdgToplevel.StateEnum.Activated;
        if (Toplevel.Version >= 2)
        {
            states[count++] = (uint)XdgToplevel.StateEnum.TiledLeft;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledRight;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledTop;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledBottom;
        }

        Toplevel.Configure(_requested.Width, _requested.Height, MemoryMarshal.AsBytes(states[..count]));
        shell.Resource.Configure(compositor.NextSerial());
    }

    public void SetFocused(bool focused)
    {
        if (_focused == focused) return;

        _focused = focused;
        if (_configured) SendConfigure();
    }

    /// <summary>Neka površina prozora je potvrdila novi sadržaj.</summary>
    public void Committed(Surface surface)
    {
        if (surface == Surface)
        {
            if (Surface.Image is not { } image)
            {
                if (_mapped) MarkClosed();   // program je sakrio prozor
                else Surface.SendFrameDone();
                return;
            }

            Width = shell.Geometry?.Width ?? image.Width;
            Height = shell.Geometry?.Height ?? image.Height;
            if (!_mapped)
            {
                _mapped = true;
                compositor.Mapped(this);
                return;
            }
        }

        if (_mapped) Changed?.Invoke();
    }

    public void Redraw()
    {
        if (_mapped && !_closed) Changed?.Invoke();
    }

    /// <summary>Prozora više nema (program ga je uništio, sakrio ili je otišao).</summary>
    public void MarkClosed()
    {
        if (_closed) return;

        _closed = true;
        compositor.Seat.Forget(this);
        Closed?.Invoke();
    }

    // ---- slojevi ----

    /// <summary>Površine prozora od donje ka gornjoj, sa položajem od ugla prozora.</summary>
    public List<(Surface Surface, SurfaceLayer Layer)> Layers()
    {
        var layers = new List<(Surface, SurfaceLayer)>();
        if (!_closed) Collect(Surface, -(shell.Geometry?.X ?? 0), -(shell.Geometry?.Y ?? 0), layers, 0);
        return layers;
    }

    private static void Collect(Surface surface, int x, int y, List<(Surface, SurfaceLayer)> layers, int depth)
    {
        if (depth > 16) return;   // petlja među potpovršinama ne sme da obori desktop

        foreach (var child in surface.Below) Collect(child, x + child.X, y + child.Y, layers, depth + 1);
        if (surface.Image is { } image) layers.Add((surface, new SurfaceLayer(image, x, y)));
        foreach (var child in surface.Above) Collect(child, x + child.X, y + child.Y, layers, depth + 1);
    }

    // ---- radnje sa UI niti ----

    public void Read(Action<IReadOnlyList<SurfaceLayer>> reader)
    {
        lock (compositor.Sync) reader(Layers().Select(l => l.Layer).ToList());
    }

    public void Shown() => compositor.Post(() =>
    {
        foreach (var (surface, _) in Layers()) surface.SendFrameDone();
    });

    public void Resize(int width, int height) => compositor.Post(() =>
    {
        if (width <= 0 || height <= 0 || (width, height) == _requested) return;

        _requested = (width, height);
        if (_configured) SendConfigure();
    });

    public void Focus(bool focused) => compositor.Post(() => compositor.Seat.Focus(this, focused));

    public void Close() => compositor.Post(() =>
    {
        if (!_closed && !Toplevel.IsDisposed) Toplevel.Close();
    });

    public void Kill() => compositor.Post(() =>
    {
        if (!_closed) compositor.Disconnect(Surface.Client, Surface.Resource, "prozor je prekinut iz desktopa");
    });

    public void PointerMove(double x, double y) => compositor.Post(() => compositor.Seat.PointerMove(this, x, y));

    public void PointerLeave() => compositor.Post(() => compositor.Seat.PointerLeave(this));

    public void PointerButton(uint button, bool pressed) => compositor.Post(() => compositor.Seat.PointerButton(this, button, pressed));

    public void PointerScroll(double horizontal, double vertical) => compositor.Post(() => compositor.Seat.PointerScroll(this, horizontal, vertical));

    public void Key(uint code, bool pressed) => compositor.Post(() => compositor.Seat.Key(this, code, pressed));
}
