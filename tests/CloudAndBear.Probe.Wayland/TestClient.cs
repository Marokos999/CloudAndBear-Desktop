using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgDecorationUnstableV1;
using NWayland.Protocols.XdgShell;

/// <summary>Mali program za Wayland (preko prave libwayland-client): pravi prozor sa deljenom memorijom i beleži događaje.</summary>
public sealed class TestClient : IDisposable
{
    public readonly Dictionary<string, (uint Name, uint Version)> Globals = [];
    public readonly List<string> Events = [];
    public (int Width, int Height, string States) Configured = (-1, -1, "");
    public uint SurfaceConfigure;
    public int Configures;
    public string Decoration = "";
    public string Keymap = "";
    public (int Width, int Height) Mode;
    public WlSeat.CapabilityEnum Capabilities;
    public bool CloseRequested;
    public int Released;
    public WlSurface? Entered;

    public WlDisplay Display { get; }
    public WlCompositor Compositor { get; }
    public WlSubcompositor Subcompositor { get; }
    public WlShm Shm { get; }
    public XdgWmBase Shell { get; }
    public WlSeat Seat { get; }
    public ZxdgDecorationManagerV1 Decorations { get; }
    public WlSurface Surface { get; }
    public XdgSurface? XdgSurface { get; private set; }
    public XdgToplevel? Toplevel { get; private set; }

    public TestClient(string socket)
    {
        Display = WlDisplay.Connect(socket, new WlDisplayOptions());
        var registry = Display.GetRegistry(new Registry(this), null!);
        Display.Roundtrip();
        T Check<T>(string name, Func<uint, uint, T> bind) =>
            Globals.TryGetValue(name, out var g) ? bind(g.Name, g.Version) : throw new InvalidOperationException("nema " + name);
        Compositor = Check("wl_compositor", (n, v) => WlCompositor.Bind(registry, n, v, new NoEvents.Compositor(), null!));
        Subcompositor = Check("wl_subcompositor", (n, v) => WlSubcompositor.Bind(registry, n, v, new NoEvents.Subcompositor(), null!));
        Shm = Check("wl_shm", (n, v) => WlShm.Bind(registry, n, v, new ShmEvents(this), null!));
        Shell = Check("xdg_wm_base", (n, v) => XdgWmBase.Bind(registry, n, v, new ShellEvents(), null!));
        Seat = Check("wl_seat", (n, v) => WlSeat.Bind(registry, n, v, new SeatEvents(this), null!));
        Check("wl_output", (n, v) => WlOutput.Bind(registry, n, v, new OutputEvents(this), null!));
        Decorations = Check("zxdg_decoration_manager_v1", (n, v) => ZxdgDecorationManagerV1.Bind(registry, n, v, new NoEvents.DecorationManager(), null!));
        var manager = Check("wl_data_device_manager", (n, v) => WlDataDeviceManager.Bind(registry, n, v, new NoEvents.DataManager(), null!));
        manager.GetDataDevice(Seat, new NoEvents.DataDevice(), null!);
        Surface = Compositor.CreateSurface(new SurfaceEvents(this), null!);
        Display.Roundtrip();
    }

    /// <summary>Tastatura i miš (posle sposobnosti sedišta).</summary>
    public void UseInput()
    {
        Seat.GetKeyboard(new KeyboardEvents(this), null!);
        Seat.GetPointer(new PointerEvents(this), null!);
        Display.Roundtrip();
    }

    public void MakeWindow(string title)
    {
        XdgSurface = Shell.GetXdgSurface(Surface, new XdgSurfaceEvents(this), null!);
        Toplevel = XdgSurface.GetToplevel(new ToplevelEvents(this), null!);
        Toplevel.SetTitle(title);
        Toplevel.SetAppId("cab.probe");
        Decorations.GetToplevelDecoration(Toplevel, new DecorationEvents(this), null!);
        Surface.Commit();   // prva potvrda bez slike: stiže veličina
        Display.Roundtrip();
    }

    /// <summary>Bafer u novoj deljenoj memoriji, popunjen jednom bojom (B, G, R, A).</summary>
    public (WlBuffer Buffer, SafeFileHandle File) Buffer(int width, int height, uint color, WlShm.FormatEnum format = WlShm.FormatEnum.Argb8888,
        int? stride = null, int? poolSize = null)
    {
        var line = stride ?? width * 4;
        var size = poolSize ?? line * height;
        var file = Memory.Create(size);
        var data = new byte[size];
        for (var i = 0; i + 4 <= data.Length; i += 4) BitConverter.TryWriteBytes(data.AsSpan(i), color);
        RandomAccess.Write(file, data, 0);
        var pool = Shm.CreatePool((int)file.DangerousGetHandle(), size, new NoEvents.Pool(), null!);
        var buffer = pool.CreateBuffer(0, width, height, line, format, new BufferEvents(this), null!);
        pool.Destroy();
        return (buffer, file);
    }

    public WlCallback Frame(Action done) => Surface.Frame(new CallbackEvents(done), null!);

    public WlSubsurface Sub(WlSurface child) => Subcompositor.GetSubsurface(child, Surface, new NoEvents.Subsurface(), null!);

    public WlSurface NewSurface() => Compositor.CreateSurface(new SurfaceEvents(this), null!);

    public void Dispose() => Display.Dispose();

    private sealed class Registry(TestClient c) : WlRegistry.Listener
    {
        protected override void Global(WlRegistry sender, uint name, string @interface, uint version) => c.Globals[@interface] = (name, version);
    }

    private sealed class ShmEvents(TestClient c) : WlShm.Listener
    {
        protected override void Format(WlShm sender, WlShm.FormatEnum format) => c.Events.Add($"format {format}");
    }

    private sealed class ShellEvents : XdgWmBase.Listener
    {
        protected override void Ping(XdgWmBase sender, uint serial) => sender.Pong(serial);
    }

    private sealed class SeatEvents(TestClient c) : WlSeat.Listener
    {
        protected override void Capabilities(WlSeat sender, WlSeat.CapabilityEnum capabilities) => c.Capabilities = capabilities;
    }

    private sealed class OutputEvents(TestClient c) : WlOutput.Listener
    {
        protected override void Mode(WlOutput sender, WlOutput.ModeEnum flags, int width, int height, int refresh) => c.Mode = (width, height);
    }

    private sealed class SurfaceEvents(TestClient c) : WlSurface.Listener
    {
        protected override void Enter(WlSurface sender, WlOutput? output) => c.Events.Add("surface enter output");
    }

    private sealed class BufferEvents(TestClient c) : WlBuffer.Listener
    {
        protected override void Release(WlBuffer sender) => c.Released++;
    }

    private sealed class CallbackEvents(Action done) : WlCallback.Listener
    {
        protected override void Done(WlCallback sender, uint data) => done();
    }

    private sealed class XdgSurfaceEvents(TestClient c) : XdgSurface.Listener
    {
        protected override void Configure(XdgSurface sender, uint serial)
        {
            c.SurfaceConfigure = serial;
            sender.AckConfigure(serial);
        }
    }

    private sealed class ToplevelEvents(TestClient c) : XdgToplevel.Listener
    {
        protected override void Configure(XdgToplevel sender, int width, int height, ReadOnlySpan<byte> states)
        {
            c.Configures++;
            c.Configured = (width, height, string.Join(",", MemoryMarshal.Cast<byte, uint>(states).ToArray()));
        }

        protected override void Close(XdgToplevel sender) => c.CloseRequested = true;
    }

    private sealed class DecorationEvents(TestClient c) : ZxdgToplevelDecorationV1.Listener
    {
        protected override void Configure(ZxdgToplevelDecorationV1 sender, ZxdgToplevelDecorationV1.ModeEnum mode) => c.Decoration = mode.ToString();
    }

    private sealed class KeyboardEvents(TestClient c) : WlKeyboard.Listener
    {
        protected override void Keymap(WlKeyboard sender, WlKeyboard.KeymapFormatEnum format, WaylandFd fd, uint size)
        {
            using var file = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            var bytes = new byte[size];
            RandomAccess.Read(file, bytes, 0);
            c.Keymap = System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        }

        protected override void Enter(WlKeyboard sender, uint serial, WlSurface? surface, ReadOnlySpan<byte> keys) => c.Events.Add("key enter");

        protected override void Leave(WlKeyboard sender, uint serial, WlSurface? surface) => c.Events.Add("key leave");

        protected override void Key(WlKeyboard sender, uint serial, uint time, uint key, WlKeyboard.KeyStateEnum state) => c.Events.Add($"key {key} {state}");

        protected override void Modifiers(WlKeyboard sender, uint serial, uint depressed, uint latched, uint locked, uint group) =>
            c.Events.Add($"mods {depressed} {locked} {group}");
    }

    private sealed class PointerEvents(TestClient c) : WlPointer.Listener
    {
        protected override void Enter(WlPointer sender, uint serial, WlSurface? surface, WlFixed x, WlFixed y)
        {
            c.Entered = surface;
            c.Events.Add($"enter {(double)x} {(double)y}");
        }

        protected override void Leave(WlPointer sender, uint serial, WlSurface? surface) => c.Events.Add("leave");

        protected override void Motion(WlPointer sender, uint time, WlFixed x, WlFixed y) => c.Events.Add($"motion {(double)x} {(double)y}");

        protected override void Button(WlPointer sender, uint serial, uint time, uint button, WlPointer.ButtonStateEnum state) =>
            c.Events.Add($"button {button} {state}");

        protected override void Axis(WlPointer sender, uint time, WlPointer.AxisEnum axis, WlFixed value) => c.Events.Add($"axis {axis} {(double)value}");

        protected override void AxisDiscrete(WlPointer sender, WlPointer.AxisEnum axis, int discrete) => c.Events.Add($"discrete {discrete}");
    }

    private static class NoEvents
    {
        public sealed class Compositor : WlCompositor.Listener;
        public sealed class Subcompositor : WlSubcompositor.Listener;
        public sealed class Subsurface : WlSubsurface.Listener;
        public sealed class Pool : WlShmPool.Listener;
        public sealed class DecorationManager : ZxdgDecorationManagerV1.Listener;
        public sealed class DataManager : WlDataDeviceManager.Listener;
        public sealed class DataDevice : WlDataDevice.Listener;
    }
}

/// <summary>Deljena memorija za probu.</summary>
public static class Memory
{
    [DllImport("libc", SetLastError = true)] private static extern int memfd_create([MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint flags);

    public static SafeFileHandle Create(long size)
    {
        var fd = memfd_create("probe", 1);
        if (fd < 0) throw new IOException("memfd_create");
        var file = new SafeFileHandle(fd, ownsHandle: true);
        RandomAccess.SetLength(file, size);
        return file;
    }
}
