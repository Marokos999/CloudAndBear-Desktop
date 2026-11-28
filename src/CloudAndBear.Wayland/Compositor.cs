using System.Diagnostics;
using System.Net.Sockets;
using CloudAndBear.Ui.Services;
using NWayland.Protocols.Viewporter;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgActivationV1;
using NWayland.Protocols.XdgDecorationUnstableV1;
using NWayland.Protocols.XdgShell;
using NWayland.Server;

namespace CloudAndBear.Wayland;

/// <summary>Veza jednog programa i ono što je napravio.</summary>
internal sealed class ClientState(WaylandClient wayland)
{
    public WaylandClient Wayland { get; } = wayland;
    public List<Surface> Surfaces { get; } = [];
    public List<ShmPool> Pools { get; } = [];
    public List<WlOutput.Server> Outputs { get; } = [];
    public List<WlKeyboard.Server> Keyboards { get; } = [];
    public List<WlPointer.Server> Pointers { get; } = [];
    public List<WlDataDevice.Server> DataDevices { get; } = [];

    /// <summary>Površina koju program koristi kao kursor (null: sakriven).</summary>
    public Surface? CursorSurface { get; set; }

    public (int X, int Y) CursorHotspot { get; set; }
}

/// <summary>
/// Wayland server: jedna nit obrađuje zahteve svih programa. Sve stanje menja samo ona, držeći <see cref="Sync"/>;
/// desktop svoje radnje šalje preko <see cref="Post"/>, a slike čita pod istim zaključavanjem.
/// Greška u obradi zahteva odjavljuje samo taj program.
/// </summary>
internal sealed class Compositor : IDisposable
{
    // ono što programima nudimo (dovoljno za terminal foot i Firefox)
    private static readonly (string Interface, int Version)[] Globals =
    [
        ("wl_compositor", 5), ("wl_subcompositor", 1), ("wl_shm", 1), ("wl_output", 4), ("wl_seat", 7),
        ("wl_data_device_manager", 3), ("xdg_wm_base", 3), ("zxdg_decoration_manager_v1", 1), ("wp_viewporter", 1),
        ("xdg_activation_v1", 1),
    ];

    private readonly WaylandServer _server;
    private readonly Dictionary<WaylandClient, ClientState> _clients = [];
    private readonly Thread _thread;
    private readonly Action<string> _log;
    private volatile bool _stopping;
    private readonly bool _tracing;
    private uint _serial;
    private long _version;

    public Compositor(Action<string>? log = null)
    {
        _log = log ?? (message => Console.Error.WriteLine("Wayland: " + message));
        // za traženje grešaka: CLOUDANDBEAR_WAYLAND_TRACE=1 ispisuje sve poruke (kao WAYLAND_DEBUG)
        var trace = Environment.GetEnvironmentVariable("CLOUDANDBEAR_WAYLAND_TRACE") == "1";
        _server = new WaylandServer(new WaylandServerOptions
        {
            DisposedServerProxyCallIsNoOp = true,
            Tracer = trace ? new CallbackWaylandServerTracer(_log) : null,
        });
        if (trace) _tracing = true;
        Seat = new Seat(this, new Keymap());
        Clipboard = new Clipboard(this);
        _thread = new Thread(Run) { IsBackground = true, Name = "wayland" };
        _thread.Start();
    }

    public object Sync { get; } = new();

    public Seat Seat { get; }

    public Clipboard Clipboard { get; }

    /// <summary>Program je kopirao tekst.</summary>
    public event Action<string>? Copied;

    internal void Copy(string text) => Copied?.Invoke(text);

    public int ScreenWidth { get; private set; } = 1280;

    public int ScreenHeight { get; private set; } = 800;

    /// <summary>Prozor je dobio prvu sliku (javlja se sa niti kompozitora).</summary>
    public event Action<ClientWindow>? Opened;

    public static uint Time => (uint)Environment.TickCount64;

    // merenje (CLOUDANDBEAR_WAYLAND_TIMING=1): koliko slika u sekundi programi dobijaju prikazano i koliko traje kopiranje
    private readonly bool _timing = Environment.GetEnvironmentVariable("CLOUDANDBEAR_WAYLAND_TIMING") == "1";
    private readonly Stopwatch _period = Stopwatch.StartNew();
    private double _copyTime;
    private int _frames;

    internal void CopyFrame(ShmBuffer buffer, SurfaceImage image)
    {
        if (!_timing)
        {
            buffer.CopyTo(image);
            return;
        }

        var start = Stopwatch.GetTimestamp();
        buffer.CopyTo(image);
        _copyTime += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        _frames++;
        if (_period.Elapsed.TotalSeconds < 2) return;

        _log($"merenje: {_frames / _period.Elapsed.TotalSeconds:0.0} slika/s, {image.Width}x{image.Height}, kopiranje {_copyTime / _frames:0.00} ms");
        (_frames, _copyTime) = (0, 0);
        _period.Restart();
    }

    public uint NextSerial() => ++_serial;

    public long NextVersion() => ++_version;

    public int ClientCount
    {
        get
        {
            lock (Sync) return _clients.Count;
        }
    }

    /// <summary>Novi program na utičnici.</summary>
    public void Add(Socket socket) => Post(() =>
    {
        // server dobija sam deskriptor, a Socket ostaje živ dok ga server ne pusti (AddClient(Socket) odmah prekida vezu)
        var client = _server.AddClient((int)socket.Handle, _ => socket.Dispose());
        _clients[client] = new ClientState(client);
        foreach (var (name, version) in Globals) client.AddGlobal(name, version);
    });

    /// <summary>Izvršava radnju na niti kompozitora (sme sa bilo koje niti).</summary>
    public void Post(Action action)
    {
        if (_stopping) return;

        try
        {
            _server.Post(action);
        }
        catch (ObjectDisposedException)
        {
            // server se upravo gasi
        }
    }

    public void SetScreenSize(int width, int height) => Post(() =>
    {
        if (width <= 0 || height <= 0 || (width, height) == (ScreenWidth, ScreenHeight)) return;

        (ScreenWidth, ScreenHeight) = (width, height);
        foreach (var client in _clients.Values)
        foreach (var output in client.Outputs)
            Listeners.Describe(output, this);
    });

    internal void Mapped(ClientWindow window) => Opened?.Invoke(window);

    /// <summary>
    /// Program je sakrio prozor: za desktop je zatvoren. Isti toplevel kasnije može da se pokaže ponovo, kao nov
    /// prozor.
    /// </summary>
    internal void Unmapped(ClientWindow window)
    {
        foreach (var popup in window.Shell.Popups.ToList()) popup.Dismiss();
        var next = new ClientWindow(this, window.Shell)
        {
            Toplevel = window.Toplevel, Decoration = window.Decoration, Listener = window.Listener,
        };
        next.SetTitle(window.Title);
        next.SetAppId(window.AppId);
        window.Shell.Window = next;
        window.Listener.Window = next;
        window.Surface.SendFrameDone();
        window.MarkClosed();
    }

    /// <summary>Prekida vezu sa programom uz poruku o grešci.</summary>
    internal void Disconnect(ClientState client, WlResource resource, string reason)
    {
        _log($"program se odjavljuje: {reason}");
        resource.PostError(WlDisplay.ErrorEnum.Implementation, reason);
    }

    private void Run()
    {
        var failures = 0;
        while (!_stopping)
        {
            WaylandServerEvent next;
            try
            {
                next = _server.NextEvent();
                failures = 0;
            }
            catch (Exception e)
            {
                if (_stopping) return;

                // greška jedne veze ne sme da zaustavi ostale programe
                _log($"greška servera: {e.Message}");
                if (++failures < 100) continue;
                _log("server je stao posle uzastopnih grešaka");
                return;
            }

            if (_tracing) _log($"događaj {next.GetType().Name}");

            lock (Sync)
            {
                try
                {
                    Handle(next);
                }
                catch (Exception e)
                {
                    _log($"greška u obradi: {e}");
                    if (next.Client is { } bad) Drop(bad);
                }

                Flush();
            }
        }
    }

    // šalje sve što čeka; program koji je nestao (prekinuta veza) se uklanja
    private void Flush()
    {
        foreach (var client in _clients.Keys.ToList())
        {
            try
            {
                if (client.IsDisposed) Gone(client);
                else client.TryFlush();
            }
            catch (Exception e)
            {
                _log($"veza sa programom je prekinuta: {e.Message}");
                Drop(client);
            }
        }
    }

    private void Drop(WaylandClient client)
    {
        Gone(client);
        client.Dispose();
    }

    private void Handle(WaylandServerEvent next)
    {
        switch (next)
        {
            case WaylandCustomEvent { State: Action action }:
                action();
                break;
            case WaylandServerRegistryBindEvent bind when _clients.TryGetValue(bind.Client!, out var client):
                Bind(bind, client);
                break;
            case WaylandServerRequestEvent request:
                try
                {
                    request.Dispatch();
                }
                catch (Exception e) when (_clients.TryGetValue(request.Client!, out var sender))
                {
                    _log($"greška u zahtevu {request.Resource.Interface.Name}: {e}");
                    Disconnect(sender, request.Resource, "neispravan zahtev");
                }

                break;
            case WaylandServerSyncEvent sync:
                sync.Complete(NextSerial());
                break;
            case WaylandClientDisconnectEvent gone:
                Gone(gone.Client!);
                break;
        }
    }

    private void Bind(WaylandServerRegistryBindEvent bind, ClientState client)
    {
        switch (bind.RequestedInterface)
        {
            case "wl_compositor":
                bind.Accept<WlCompositor.Server>(new Listeners.CompositorListener(this, client));
                break;
            case "wl_subcompositor":
                bind.Accept<WlSubcompositor.Server>(new Listeners.SubcompositorListener());
                break;
            case "wl_shm":
                var shm = bind.Accept<WlShm.Server>(new Listeners.ShmListener(client));
                shm.Format(WlShm.FormatEnum.Argb8888);
                shm.Format(WlShm.FormatEnum.Xrgb8888);
                break;
            case "wl_output":
                var output = bind.Accept<WlOutput.Server>(new Listeners.OutputListener(client));
                client.Outputs.Add(output);
                Listeners.Describe(output, this);
                break;
            case "wl_seat":
                var seat = bind.Accept<WlSeat.Server>(new Listeners.SeatListener(this, client));
                seat.Capabilities(WlSeat.CapabilityEnum.Pointer | WlSeat.CapabilityEnum.Keyboard);
                if (seat.Version >= 2) seat.Name("seat0");
                break;
            case "wl_data_device_manager":
                bind.Accept<WlDataDeviceManager.Server>(new Listeners.DataDeviceManagerListener(this, client));
                break;
            case "wp_viewporter":
                bind.Accept<WpViewporter.Server>(new Listeners.ViewporterListener());
                break;
            case "xdg_activation_v1":
                bind.Accept<XdgActivationV1.Server>(new Listeners.ActivationListener());
                break;
            case "xdg_wm_base":
                bind.Accept<XdgWmBase.Server>(new Listeners.ShellListener(this));
                break;
            case "zxdg_decoration_manager_v1":
                bind.Accept<ZxdgDecorationManagerV1.Server>(new Listeners.DecorationManagerListener());
                break;
        }
    }

    private void Gone(WaylandClient wayland)
    {
        if (!_clients.Remove(wayland, out var client)) return;

        Clipboard.Gone(client);
        foreach (var surface in client.Surfaces.ToList())
        {
            Seat.Forget(surface);
            surface.Shell?.Window?.MarkClosed();
        }

        foreach (var pool in client.Pools) pool.Close();
    }

    public void Dispose()
    {
        if (_stopping) return;

        _stopping = true;
        try
        {
            _server.Post(new Action(() => { }));
        }
        catch (ObjectDisposedException)
        {
        }

        _thread.Join(TimeSpan.FromSeconds(2));
        _server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        lock (Sync)
        {
            foreach (var client in _clients.Keys.ToList()) Gone(client);
        }

        Seat.Keymap.Dispose();
    }
}
