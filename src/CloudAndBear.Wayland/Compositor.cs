using System.Diagnostics;
using System.Net.Sockets;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;
using NWayland.Protocols.IdleInhibitUnstableV1;
using NWayland.Protocols.LinuxDmabufV1;
using NWayland.Protocols.Viewporter;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgActivationV1;
using NWayland.Protocols.XdgShell;
using NWayland.Server;

namespace CloudAndBear.Wayland;

/// <summary>Zahtev programa da ekran ostane upaljen dok traje njegova površina.</summary>
internal sealed class IdleInhibitor(Surface? surface)
{
    public Surface? Surface { get; } = surface;
}

/// <summary>Veza jednog programa i ono što je napravio.</summary>
internal sealed class ClientState(WaylandClient wayland)
{
    public WaylandClient Wayland { get; } = wayland;
    public List<Surface> Surfaces { get; } = [];
    public List<ShmPool> Pools { get; } = [];

    /// <summary>Baferi na grafičkoj kartici koje program još nije uništio.</summary>
    public List<DmabufBuffer> Dmabufs { get; } = [];
    /// <summary>Ekrani koje je program prihvatio: resurs i redni broj ekrana (0 = glavni).</summary>
    public List<(WlOutput.Server Resource, int Screen)> Outputs { get; } = [];

    /// <summary>Objave ekrana programu; drugi postoji samo dok je priključen monitor.</summary>
    public WaylandServerGlobal? PrimaryScreen { get; set; }

    public WaylandServerGlobal? SecondScreen { get; set; }

    public List<WlKeyboard.Server> Keyboards { get; } = [];
    public List<WlPointer.Server> Pointers { get; } = [];
    public List<WlDataDevice.Server> DataDevices { get; } = [];

    /// <summary>Zahtevi da ekran ostane upaljen, dok ih program ne ukine (idle-inhibit).</summary>
    public List<IdleInhibitor> IdleInhibitors { get; } = [];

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
    private const int OutputVersion = 4;

    // ono što programima nudimo (dovoljno za terminal foot i Firefox). "xdg-decoration" namerno nedostaje: tuđi programi
    // tada sami crtaju naslovnu traku i dugmad (Chrome ih inače ne pokazuje)
    private static readonly (string Interface, int Version)[] Globals =
    [
        ("wl_compositor", 5), ("wl_subcompositor", 1), ("wl_shm", 1), ("wl_output", OutputVersion), ("wl_seat", 7),
        ("wl_data_device_manager", 3), ("xdg_wm_base", 3), ("wp_viewporter", 1),
        ("xdg_activation_v1", 1), ("zwp_idle_inhibit_manager_v1", 1),
    ];

    /// <summary>Protokoli koje kompozitor nudi programima (za proveru da među njima nema čitanja ekrana).</summary>
    public static IReadOnlyList<string> GlobalNames => [.. Globals.Select(g => g.Interface), "zwp_linux_dmabuf_v1"];

    private readonly WaylandServer _server;
    private readonly Dictionary<WaylandClient, ClientState> _clients = [];
    private readonly Thread _thread;
    private readonly Action<string> _log;
    private volatile bool _stopping;
    private readonly bool _tracing;
    private uint _serial;
    private long _version;

    public Compositor(Action<string>? log = null, IReadOnlyList<KeyboardLayout>? layouts = null)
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
        Seat = new Seat(this, new Keymap(layouts));
        Clipboard = new Clipboard(this);
        _thread = new Thread(Run) { IsBackground = true, Name = "wayland" };
        _thread.Start();
    }

    public object Sync { get; } = new();

    /// <summary>
    /// Broj uređaja (dev_t) grafičke kartice na kojoj desktop crta; null = programi ne dobijaju <c>linux-dmabuf</c> i
    /// šalju slike kroz deljenu memoriju. Važi za programe koji se povežu posle.
    /// </summary>
    public ulong? GpuDevice { get; set; }

    public Seat Seat { get; }

    public Clipboard Clipboard { get; }

    /// <summary>Program je kopirao tekst.</summary>
    public event Action<string>? Copied;

    internal void Copy(string text) => Copied?.Invoke(text);

    /// <summary>Program je kopirao sliku (PNG).</summary>
    public event Action<byte[]>? CopiedImage;

    internal void CopyImage(byte[] png) => CopiedImage?.Invoke(png);

    private ScreenArea[] _screens = [new(0, 0, 1280, 800)];

    /// <summary>Ekrani, glavni prvi (najviše dva): radne površine u koordinatama desktopa.</summary>
    public IReadOnlyList<ScreenArea> Screens => _screens;

    /// <summary>Redni broj ekrana na kom je tačka; tačka van svih pripada najbližem (ekrani su jedan pored drugog).</summary>
    public int ScreenAt(int x, int y) => Enumerable.Range(0, _screens.Length).MinBy(i =>
    {
        var screen = _screens[i];
        return (Math.Max(0, Math.Max(screen.X - x, x - (screen.X + screen.Width - 1))),
            Math.Max(0, Math.Max(screen.Y - y, y - (screen.Y + screen.Height - 1))));
    });

    /// <summary>Ekran na kom je prozor (po njegovoj sredini).</summary>
    public int ScreenOf(ClientWindow window) =>
        ScreenAt(window.ScreenPosition.X + window.Width / 2, window.ScreenPosition.Y + window.Height / 2);

    /// <summary>Prozor je premešten: programu se javlja na kom su ekranu njegove površine.</summary>
    internal void Reassign(ClientState client)
    {
        foreach (var surface in client.Surfaces)
            if (surface.Screen is not null && surface.Window is { } window) surface.ShowOn(ScreenOf(window));
    }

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

    /// <summary>Ponavljanje tastera koje programi rade sami: ponavljanja u sekundi i odlaganje u milisekundama.</summary>
    public int RepeatRate { get; private set; } = 25;

    public int RepeatDelay { get; private set; } = 600;

    /// <summary>Novo ponavljanje dobijaju i programi koji već rade (na niti kompozitora).</summary>
    internal void SetRepeat(int rate, int delay)
    {
        if ((rate, delay) == (RepeatRate, RepeatDelay)) return;

        (RepeatRate, RepeatDelay) = (rate, delay);
        foreach (var client in _clients.Values)
            foreach (var keyboard in client.Keyboards.Where(k => k.Version >= 4 && !k.IsDisposed))
                keyboard.RepeatInfo(rate, delay);
    }

    /// <summary>Drugi uključeni rasporedi (izabrana je grupa <paramref name="group"/>): programi dobijaju novi raspored (na niti kompozitora).</summary>
    internal void SetLayouts(IReadOnlyList<KeyboardLayout> layouts, uint group)
    {
        if (!Seat.Keymap.Rebuild(layouts, group))
        {
            _log("raspored tastature se ne može sastaviti, programi ostaju sa starim");
            return;
        }

        foreach (var client in _clients.Values)
            foreach (var keyboard in client.Keyboards.Where(k => !k.IsDisposed))
            {
                var (fd, size) = Seat.Keymap.CreateFile();
                keyboard.Keymap(WlKeyboard.KeymapFormatEnum.XkbV1, fd, size);
                Seat.SendModifiers(keyboard);
            }
    }

    public long NextVersion() => ++_version;

    public int ClientCount
    {
        get
        {
            lock (Sync) return _clients.Count;
        }
    }

    /// <summary>Neki program (čiji prozor nije zatvoren) traži da ekran ostane upaljen (idle-inhibit).</summary>
    public bool InhibitsIdle
    {
        get
        {
            lock (Sync)
                return _clients.Values.Any(c => c.IdleInhibitors.Any(i => i.Surface?.Shell?.Window is not { IsClosed: true }));
        }
    }

    /// <summary>Novi program na utičnici.</summary>
    public void Add(Socket socket) => Post(() =>
    {
        // server dobija sam deskriptor, a Socket ostaje živ dok ga server ne pusti (AddClient(Socket) odmah prekida vezu)
        var client = _server.AddClient((int)socket.Handle, _ => socket.Dispose());
        var state = _clients[client] = new ClientState(client);
        foreach (var (name, version) in Globals)
        {
            var global = client.AddGlobal(name, version);
            if (name == "wl_output") state.PrimaryScreen = global;
        }

        if (GpuDevice is not null && !GpuFrames.Failed) client.AddGlobal("zwp_linux_dmabuf_v1", 4);

        if (_screens.Length > 1) state.SecondScreen = client.AddGlobal("wl_output", OutputVersion);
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

    public void SetScreens(IReadOnlyList<ScreenArea> screens)
    {
        var next = screens.Where(s => s.Width > 0 && s.Height > 0).Take(2).ToArray();
        Post(() =>
        {
            if (next.Length == 0 || next.SequenceEqual(_screens)) return;

            _screens = next;
            foreach (var client in _clients.Values)
            {
                if (next.Length > 1) client.SecondScreen ??= client.Wayland.AddGlobal("wl_output", OutputVersion);
                foreach (var (output, screen) in client.Outputs)
                    if (screen < next.Length) Listeners.Describe(output, next[screen], screen);

                Reassign(client);   // sa nestalog ekrana površine prelaze na preostali
                if (next.Length == 1 && client.SecondScreen is { } gone)
                {
                    client.SecondScreen = null;
                    gone.Remove();
                }
            }
        });
    }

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
            Toplevel = window.Toplevel, Listener = window.Listener,
        };
        next.SetTitle(window.Title);
        next.SetAppId(window.AppId);
        next.AskFullscreen(window.WantsFullscreen);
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
                // objava drugog ekrana može biti već uklonjena kad zahtev stigne: takav se ne opisuje
                var screen = bind.Global.Id == client.PrimaryScreen?.Id ? 0 : 1;
                var output = bind.Accept<WlOutput.Server>(new Listeners.OutputListener(client));
                client.Outputs.Add((output, screen));
                if (screen >= _screens.Length) break;

                Listeners.Describe(output, _screens[screen], screen);
                foreach (var surface in client.Surfaces)
                    if (surface.Screen == screen) surface.Resource.Enter(output);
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
            case "zwp_idle_inhibit_manager_v1":
                bind.Accept<ZwpIdleInhibitManagerV1.Server>(new Listeners.IdleInhibitListener(client));
                break;
            case "zwp_linux_dmabuf_v1":
                var dmabuf = bind.Accept<ZwpLinuxDmabufV1.Server>(new DmabufListeners.ManagerListener(this, client));
                if (dmabuf.Version < 4)   // starije verzije formate dobijaju odmah, a ne kroz "feedback"
                    foreach (var (format, modifier) in DmabufFormats.Pairs)
                    {
                        if (dmabuf.Version >= 3) dmabuf.Modifier(format, (uint)(modifier >> 32), (uint)modifier);
                        else if (modifier == GpuBuffer.NoModifier) dmabuf.Format(format);
                    }

                break;
            case "xdg_wm_base":
                bind.Accept<XdgWmBase.Server>(new Listeners.ShellListener(this));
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
        foreach (var buffer in client.Dmabufs) buffer.Gpu.Close();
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
