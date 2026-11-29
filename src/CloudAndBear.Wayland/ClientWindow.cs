using System.Runtime.InteropServices;
using CloudAndBear.Ui.Services;
using NWayland.Protocols.XdgDecorationUnstableV1;
using NWayland.Protocols.XdgShell;

namespace CloudAndBear.Wayland;

/// <summary>Prozor programa (xdg_toplevel), kakvog ga vidi desktop.</summary>
internal sealed class ClientWindow(Compositor compositor, ShellSurface shell) : IClientWindow
{
    private volatile string _title = "";
    private volatile string _appId = "";
    private volatile bool _closed;
    private bool _configured;
    private bool _mapped;
    private bool _focused;
    private bool _maximized;
    private bool _fullscreen;
    private volatile bool _wantsFullscreen;
    private (int Width, int Height) _requested;
    private ClientCursor _cursor;

    public ShellSurface Shell => shell;

    public Surface Surface => shell.Surface;

    public XdgToplevel.Server Toplevel { get; set; } = null!;

    public ZxdgToplevelDecorationV1.Server? Decoration { get; set; }

    /// <summary>Obrada zahteva ovog toplevel-a (prelazi na novi prozor kad program sakrije pa opet prikaže).</summary>
    public Listeners.ToplevelListener Listener { get; set; } = null!;

    public string Title => _title;

    public string AppId => _appId;

    public int Width { get; private set; }

    public int Height { get; private set; }

    public bool IsClosed => _closed;

    public bool NeedsFirstConfigure => !_configured;

    public bool WantsFullscreen => _wantsFullscreen;

    /// <summary>Gde je sadržaj prozora na ekranu (javlja desktop).</summary>
    public (int X, int Y) ScreenPosition { get; private set; }

    public ClientCursor Cursor
    {
        get
        {
            lock (compositor.Sync) return _cursor;
        }
    }

    public event Action? Changed;

    public event Action? Closed;

    public event Action? CursorChanged;

    public event Action<WindowRequest>? Requested;

    public void SetTitle(string title)
    {
        _title = title;
        if (_mapped) Changed?.Invoke();
    }

    public void SetAppId(string appId) => _appId = appId;

    public void SetCursor(ClientCursor cursor)
    {
        if (_cursor == cursor) return;

        _cursor = cursor;
        CursorChanged?.Invoke();
    }

    public void Request(WindowRequest request)
    {
        if (_mapped && !_closed) Requested?.Invoke(request);
    }

    /// <summary>
    /// Program traži (ili napušta) ceo ekran; može i pre prve slike, pa se pamti. Vraća da li odgovor tek stiže od
    /// desktopa, zajedno sa novom veličinom.
    /// </summary>
    public bool AskFullscreen(bool wanted)
    {
        _wantsFullscreen = wanted;
        var answered = _mapped && !_closed && _fullscreen != wanted;
        Request(wanted ? WindowRequest.Fullscreen : WindowRequest.ExitFullscreen);
        return answered;
    }

    /// <summary>Javlja programu veličinu i stanje; on odgovara novom slikom.</summary>
    public void SendConfigure()
    {
        if (_closed || Toplevel.IsDisposed) return;

        _configured = true;
        Decoration?.Configure(ZxdgToplevelDecorationV1.ModeEnum.ServerSide);   // okvir crtamo mi
        // "priljubljen" sa svih strana: program popunjava tačno zadatu veličinu (terminal je ne zaokružuje na cela polja)
        // i ne crta senke oko prozora. Dok desktop ne zada veličinu bira je program, pa tada bez toga: GTK programi bi
        // se inače skupili na najmanju veličinu.
        Span<uint> states = stackalloc uint[7];
        var count = 0;
        if (_focused) states[count++] = (uint)XdgToplevel.StateEnum.Activated;
        if (_maximized) states[count++] = (uint)XdgToplevel.StateEnum.Maximized;
        if (_fullscreen) states[count++] = (uint)XdgToplevel.StateEnum.Fullscreen;
        if (Toplevel.Version >= 2 && _requested.Width > 0)
        {
            states[count++] = (uint)XdgToplevel.StateEnum.TiledLeft;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledRight;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledTop;
            states[count++] = (uint)XdgToplevel.StateEnum.TiledBottom;
        }

        Toplevel.Configure(_requested.Width, _requested.Height, MemoryMarshal.AsBytes(states[..count]));
        shell.NextConfigure();
    }

    public void SetFocused(bool focused)
    {
        if (_focused == focused) return;

        _focused = focused;
        if (_configured) SendConfigure();
    }

    /// <summary>Neka površina prozora (ili njegovog menija) je potvrdila novi sadržaj.</summary>
    public void Committed(Surface surface)
    {
        if (surface == Surface)
        {
            if (Surface.Image is null)
            {
                if (_mapped) compositor.Unmapped(this);   // program je sakrio prozor
                else Surface.SendFrameDone();
                return;
            }

            Width = shell.Geometry?.Width ?? Surface.Width;
            Height = shell.Geometry?.Height ?? Surface.Height;
            if (!_mapped)
            {
                _mapped = true;
                compositor.Mapped(this);
                return;
            }
        }
        else surface.Shell?.Popup?.Committed();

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

    // ---- površine i slojevi ----

    /// <summary>Površina koja prima tastaturu: poslednji otvoren meni koji ju je preuzeo, inače sam prozor.</summary>
    public Surface KeyboardTarget => Grabbing(shell) ?? Surface;

    private static Surface? Grabbing(ShellSurface owner)
    {
        for (var i = owner.Popups.Count - 1; i >= 0; i--)
        {
            var popup = owner.Popups[i];
            if (Grabbing(popup.Shell) is { } inner) return inner;
            if (popup is { Mapped: true, Grabbed: true }) return popup.Shell.Surface;
        }

        return null;
    }

    /// <summary>Površine prozora i menija od donje ka gornjoj, sa položajem od ugla prozora.</summary>
    public List<(Surface Surface, SurfaceLayer Layer)> Layers()
    {
        var layers = new List<(Surface, SurfaceLayer)>();
        if (_closed) return layers;

        Collect(Surface, -(shell.Geometry?.X ?? 0), -(shell.Geometry?.Y ?? 0), false, layers, 0);
        CollectPopups(shell, 0, 0, layers, 0);
        return layers;
    }

    private static void CollectPopups(ShellSurface owner, int x, int y, List<(Surface, SurfaceLayer)> layers, int depth)
    {
        if (depth > 16) return;

        foreach (var popup in owner.Popups)
        {
            if (!popup.Mapped) continue;

            var left = x + popup.X;
            var top = y + popup.Y;
            var geometry = popup.Shell.Geometry;
            Collect(popup.Shell.Surface, left - (geometry?.X ?? 0), top - (geometry?.Y ?? 0), true, layers, 0);
            CollectPopups(popup.Shell, left, top, layers, depth + 1);
        }
    }

    private static void Collect(Surface surface, int x, int y, bool popup, List<(Surface, SurfaceLayer)> layers, int depth)
    {
        if (depth > 16) return;   // petlja među potpovršinama ne sme da obori desktop

        foreach (var child in surface.Below) Collect(child, x + child.X, y + child.Y, popup, layers, depth + 1);
        if (surface.Image is { } image)
            layers.Add((surface, new SurfaceLayer(image, x, y, popup)
            {
                Width = surface.Width, Height = surface.Height, Source = surface.SourceArea,
            }));
        foreach (var child in surface.Above) Collect(child, x + child.X, y + child.Y, popup, layers, depth + 1);
    }

    // sve površine, i one još bez slike: i one čekaju odgovor na zahtev za sledeću sliku
    private IEnumerable<Surface> Everything()
    {
        var pending = new Stack<Surface>();
        var shells = new Stack<ShellSurface>();
        shells.Push(shell);
        while (shells.Count > 0)
        {
            var owner = shells.Pop();
            pending.Push(owner.Surface);
            foreach (var popup in owner.Popups) shells.Push(popup.Shell);
        }

        var seen = 0;
        while (pending.Count > 0 && seen++ < 1000)
        {
            var surface = pending.Pop();
            yield return surface;
            foreach (var child in surface.Below.Concat(surface.Above)) pending.Push(child);
        }
    }

    // ---- radnje sa UI niti ----

    public void Read(Action<IReadOnlyList<SurfaceLayer>> reader)
    {
        lock (compositor.Sync) reader(Layers().Select(l => l.Layer).ToList());
    }

    public void Shown() => compositor.Post(() =>
    {
        if (_closed) return;

        foreach (var surface in Everything().ToList()) surface.SendFrameDone();
        Surface.Client.CursorSurface?.SendFrameDone();
    });

    public void Resize(int width, int height) => compositor.Post(() =>
    {
        if (width <= 0 || height <= 0 || (width, height) == _requested) return;

        _requested = (width, height);
        if (_configured) SendConfigure();
    });

    public void Place(int x, int y) => compositor.Post(() =>
    {
        ScreenPosition = (x, y);
        compositor.Reassign(Surface.Client);
    });

    public void SetMaximized(bool maximized) => compositor.Post(() =>
    {
        if (_maximized == maximized) return;

        _maximized = maximized;
        if (_configured) SendConfigure();
    });

    public void SetFullscreen(bool fullscreen, int width, int height) => compositor.Post(() =>
    {
        if (!fullscreen) _wantsFullscreen = false;   // i kad ga desktop vrati (Alt+Dole)
        _fullscreen = fullscreen;
        if (width > 0 && height > 0) _requested = (width, height);
        if (_configured) SendConfigure();
    });

    public void Focus(bool focused) => compositor.Post(() => compositor.Seat.Focus(this, focused));

    public void DismissPopups() => compositor.Post(() =>
    {
        foreach (var popup in shell.Popups.ToList()) popup.Dismiss();
    });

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
