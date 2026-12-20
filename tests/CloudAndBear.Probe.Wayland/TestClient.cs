using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.IdleInhibitUnstableV1;
using NWayland.Protocols.LinuxDmabufV1;
using NWayland.Protocols.Viewporter;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgActivationV1;
using NWayland.Protocols.XdgShell;

/// <summary>Mali program za Wayland (preko prave libwayland-client): pravi prozor sa deljenom memorijom i beleži događaje.</summary>
public sealed class TestClient : IDisposable
{
    public readonly Dictionary<string, (uint Name, uint Version)> Globals = [];
    public readonly List<string> Events = [];
    public (int Width, int Height, string States) Configured = (-1, -1, "");
    public uint SurfaceConfigure;
    public int Configures;
    public string Keymap = "";
    public (int Width, int Height) Mode;
    public int OutputScale = 1;   // razmera glavnog ekrana (wl_output.scale)
    public readonly List<WlPointer.AxisSourceEnum> AxisSources = [];
    public WlSeat.CapabilityEnum Capabilities;
    public bool CloseRequested;
    public int Released;
    public WlSurface? Entered;
    public WlSurface? KeyboardOn;
    public uint EnterSerial;

    /// <summary>Vrste koje nudi trenutni izbor (null: međuspremnik je prazan).</summary>
    public List<string>? Selection => _selection is null ? null : _offers[_selection];

    private readonly Dictionary<WlDataOffer, List<string>> _offers = [];
    private WlDataOffer? _selection;
    private WlPointer? _pointer;
    private WlDataDevice _device = null!;
    private WlDataDeviceManager _manager = null!;
    private WlRegistry _registry = null!;

    public WlDisplay Display { get; }
    public WlCompositor Compositor { get; }
    public WlSubcompositor Subcompositor { get; }
    public WlShm Shm { get; }
    public XdgWmBase Shell { get; }
    public WlSeat Seat { get; }
    public WpViewporter Viewporter { get; }
    public WlSurface Surface { get; }
    public XdgSurface? XdgSurface { get; private set; }
    public XdgToplevel? Toplevel { get; private set; }

    public TestClient(string socket)
    {
        Display = WlDisplay.Connect(socket, new WlDisplayOptions());
        var registry = _registry = Display.GetRegistry(new Registry(this), null!);
        Display.Roundtrip();
        T Check<T>(string name, Func<uint, uint, T> bind) =>
            Globals.TryGetValue(name, out var g) ? bind(g.Name, g.Version) : throw new InvalidOperationException("nema " + name);
        Compositor = Check("wl_compositor", (n, v) => WlCompositor.Bind(registry, n, v, new NoEvents.Compositor(), null!));
        Subcompositor = Check("wl_subcompositor", (n, v) => WlSubcompositor.Bind(registry, n, v, new NoEvents.Subcompositor(), null!));
        Shm = Check("wl_shm", (n, v) => WlShm.Bind(registry, n, v, new ShmEvents(this), null!));
        Shell = Check("xdg_wm_base", (n, v) => XdgWmBase.Bind(registry, n, v, new ShellEvents(), null!));
        Seat = Check("wl_seat", (n, v) => WlSeat.Bind(registry, n, v, new SeatEvents(this), null!));
        Check("wl_output", (n, v) => BindOutput(n).Resource);
        _manager = Check("wl_data_device_manager", (n, v) => WlDataDeviceManager.Bind(registry, n, v, new NoEvents.DataManager(), null!));
        _device = _manager.GetDataDevice(Seat, new DeviceEvents(this), null!);
        Viewporter = Check("wp_viewporter", (n, v) => WpViewporter.Bind(registry, n, v, new NoEvents.Viewporter(), null!));
        Surface = Compositor.CreateSurface(new SurfaceEvents(this), null!);
        Display.Roundtrip();
    }

    // ---- ekrani ----

    /// <summary>Objavljeni ekrani (imena u registru), redom objavljivanja.</summary>
    public readonly List<uint> OutputNames = [];

    /// <summary>Uklonjene objave.</summary>
    public readonly List<uint> Removed = [];

    /// <summary>Ulasci i izlasci površina: "enter CAB-2" za prozor, "other enter CAB-2" za ostale.</summary>
    public readonly List<string> Screens = [];

    private readonly List<TestOutput> _screens = [];

    public TestOutput BindOutput(uint name)
    {
        var output = new TestOutput { Global = name };
        output.Resource = WlOutput.Bind(_registry, name, 4, new OutputEvents(this, output), null!);
        _screens.Add(output);
        Display.Roundtrip();
        return output;
    }

    private void SurfaceOn(WlSurface surface, WlOutput? output, string what)
    {
        var name = _screens.FirstOrDefault(s => ReferenceEquals(s.Resource, output))?.Name ?? "?";
        Screens.Add($"{(ReferenceEquals(surface, Surface) ? "" : "other ")}{what} {name}");
    }

    /// <summary>Tastatura i miš (posle sposobnosti sedišta).</summary>
    public void UseInput()
    {
        Seat.GetKeyboard(new KeyboardEvents(this), null!);
        _pointer = Seat.GetPointer(new PointerEvents(this), null!);
        Display.Roundtrip();
    }

    /// <summary>Kursor programa (null ga sakriva).</summary>
    public void SetCursor(WlSurface? surface, int hotspotX = 0, int hotspotY = 0) => _pointer!.SetCursor(EnterSerial, surface!, hotspotX, hotspotY);

    // ---- meniji ----

    /// <summary>Meni uz roditelja: sidro i smer ka dole desno, uz dozvoljena prilagođavanja.</summary>
    public XdgPositioner Positioner(int width, int height, (int X, int Y, int Width, int Height) anchor,
        XdgPositioner.ConstraintAdjustmentEnum adjustment = 0, XdgPositioner.AnchorEnum edge = XdgPositioner.AnchorEnum.BottomLeft,
        XdgPositioner.GravityEnum gravity = XdgPositioner.GravityEnum.BottomRight)
    {
        var positioner = Shell.CreatePositioner(new NoEvents.Positioner(), null!);
        positioner.SetSize(width, height);
        positioner.SetAnchorRect(anchor.X, anchor.Y, anchor.Width, anchor.Height);
        positioner.SetAnchor(edge);
        positioner.SetGravity(gravity);
        positioner.SetConstraintAdjustment(adjustment);
        return positioner;
    }

    /// <summary>Nov meni uz zadatu površinu; po želji preuzima tastaturu. Sliku dobija tek pozivom <see cref="TestPopup.Show"/>.</summary>
    public TestPopup Popup(XdgSurface parent, XdgPositioner positioner, bool grab = true)
    {
        var popup = new TestPopup(this, NewSurface());
        popup.XdgSurface = Shell.GetXdgSurface(popup.Surface, new PopupSurfaceEvents(popup), null!);
        popup.Popup = popup.XdgSurface.GetPopup(parent, positioner, new PopupEvents(popup), null!);
        if (grab) popup.Popup.Grab(Seat, EnterSerial);
        popup.Surface.Commit();   // prva potvrda bez slike: stiže položaj
        Display.Roundtrip();
        return popup;
    }

    // ---- aktiviranje (xdg-activation) ----

    /// <summary>Traži žeton, pa njime da površina dođe napred (kao pregledač koji dobije nov link). Vraća žeton.</summary>
    public string Activate(WlSurface surface)
    {
        var activation = XdgActivationV1.Bind(_registry, Globals["xdg_activation_v1"].Name, 1, new NoEvents.Activation(), null!);
        var token = "";
        var request = activation.GetActivationToken(new ActivationEvents(done => token = done), null!);
        request.SetSerial(EnterSerial, Seat);
        request.SetSurface(surface);
        request.SetAppId("cab.probe");
        request.Commit();
        Display.Roundtrip();
        request.Destroy();
        activation.Activate(token, surface);
        activation.Destroy();
        Display.Flush();
        return token;
    }

    private sealed class ActivationEvents(Action<string> done) : XdgActivationTokenV1.Listener
    {
        protected override void Done(XdgActivationTokenV1 sender, string token) => done(token);
    }

    // ---- ekran ostaje upaljen (idle-inhibit) ----

    /// <summary>Traži da ekran ostane upaljen dok je površina na njemu (kao pregledač koji pušta video).</summary>
    public ZwpIdleInhibitorV1 InhibitIdle(WlSurface surface)
    {
        var manager = ZwpIdleInhibitManagerV1.Bind(_registry, Globals["zwp_idle_inhibit_manager_v1"].Name, 1, new NoEvents.IdleManager(), null!);
        var inhibitor = manager.CreateInhibitor(surface, new NoEvents.Inhibitor(), null!);
        manager.Destroy();
        Display.Roundtrip();
        return inhibitor;
    }

    // ---- međuspremnik ----

    public ClipboardSource Copy(string text, params string[] types)
    {
        var source = new ClipboardSource(text);
        source.Resource = _manager.CreateDataSource(new SourceEvents(source), null!);
        foreach (var type in types.Length > 0 ? types : ["text/plain;charset=utf-8"]) source.Resource.Offer(type);
        _device.SetSelection(source.Resource, EnterSerial);
        Display.Flush();
        return source;
    }

    // ---- prevlačenje sadržaja (drag and drop) ----

    /// <summary>Ponuda koju je ovaj program dobio dok se preko njega prevlači, sa vrstama.</summary>
    public WlDataOffer? DragOffer;
    public List<string>? DragTypes => DragOffer is null ? null : _offers[DragOffer];
    public uint DragSerial;
    public WlDataDeviceManager.DndActionEnum OfferedActions, ChosenAction;

    /// <summary>Počinje prevlačenje iz ovog prozora (dugme mora biti pritisnuto nad njim).</summary>
    public ClipboardSource StartDrag(string text, params string[] types)
    {
        var source = new ClipboardSource(text);
        source.Resource = _manager.CreateDataSource(new SourceEvents(source), null!);
        foreach (var type in types) source.Resource.Offer(type);
        source.Resource.SetActions(WlDataDeviceManager.DndActionEnum.Copy | WlDataDeviceManager.DndActionEnum.Move);
        _device.StartDrag(source.Resource, Surface, null, EnterSerial);
        Display.Flush();
        return source;
    }

    /// <summary>Odredište prihvata vrstu i kaže koju radnju hoće.</summary>
    public void AcceptDrag(string? type, WlDataDeviceManager.DndActionEnum action = WlDataDeviceManager.DndActionEnum.Copy)
    {
        DragOffer!.Accept(DragSerial, type);
        DragOffer.SetActions(action, action);
        Display.Flush();
    }

    public Task<string> ReceiveDrag(string type)
    {
        var (read, write) = Memory.Pipe();
        DragOffer!.Receive(type, write);
        Display.Flush();
        Memory.Close(write);
        return Task.Run(() => Memory.ReadToEnd(read));
    }

    public void FinishDrag()
    {
        DragOffer!.Finish();
        DragOffer.Destroy();
        DragOffer = null;
        Display.Flush();
    }

    /// <summary>Kopira sirove bajtove (npr. sliku) pod zadatom vrstom.</summary>
    public ClipboardSource CopyBytes(byte[] bytes, string type)
    {
        var source = new ClipboardSource("") { Bytes = bytes };
        source.Resource = _manager.CreateDataSource(new SourceEvents(source), null!);
        source.Resource.Offer(type);
        _device.SetSelection(source.Resource, EnterSerial);
        Display.Flush();
        return source;
    }

    /// <summary>Traži trenutni izbor kao tekst; čita u pozadini dok drugi programi pišu.</summary>
    public Task<string> Paste(string type = "text/plain;charset=utf-8")
    {
        var (read, write) = Memory.Pipe();
        _selection!.Receive(type, write);
        Display.Flush();
        Memory.Close(write);
        return Task.Run(() => Memory.ReadToEnd(read));
    }

    public void MakeWindow(string title)
    {
        XdgSurface = Shell.GetXdgSurface(Surface, new XdgSurfaceEvents(this), null!);
        Toplevel = XdgSurface.GetToplevel(new ToplevelEvents(this), null!);
        Toplevel.SetTitle(title);
        Toplevel.SetAppId("cab.probe");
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

    // ---- grafička kartica (linux-dmabuf) ----

    public byte[]? DmabufTable;
    public ulong? DmabufDevice;
    public byte[]? DmabufFormats;
    public bool DmabufDone;
    public int DmabufFailed;
    private ZwpLinuxDmabufV1? _dmabuf;

    /// <summary>Vezuje linux-dmabuf i traži opis formata (stiže u polja iznad).</summary>
    public void UseDmabuf()
    {
        var global = Globals["zwp_linux_dmabuf_v1"];
        _dmabuf = ZwpLinuxDmabufV1.Bind(_registry, global.Name, global.Version, new NoEvents.Dmabuf(), null!);
        _dmabuf.GetDefaultFeedback(new FeedbackEvents(this), null!);
    }

    /// <summary>Bafer "na kartici": za probu je to običan fajl u memoriji (server ga ne otvara, samo prosleđuje crtanju).</summary>
    public (WlBuffer? Buffer, SafeFileHandle File) DmabufBuffer(int width, int height, uint format, ulong modifier, bool immediate = true)
    {
        var file = Memory.Create(width * height * 4);
        var parameters = _dmabuf!.CreateParams(new ParamsEvents(this), null!);
        parameters.Add((int)file.DangerousGetHandle(), 0, 0, (uint)(width * 4), (uint)(modifier >> 32), (uint)modifier);
        WlBuffer? buffer = null;
        if (immediate) buffer = parameters.CreateImmed(width, height, format, 0, new BufferEvents(this), null!);
        else parameters.Create(width, height, format, 0);
        if (immediate) parameters.Destroy();   // inače odgovor ("napravljen" ili "nije uspelo") stiže na ovaj objekat
        return (buffer, file);
    }

    private sealed class FeedbackEvents(TestClient c) : ZwpLinuxDmabufFeedbackV1.Listener
    {
        protected override void FormatTable(ZwpLinuxDmabufFeedbackV1 sender, WaylandFd fd, uint size)
        {
            using var file = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            var table = new byte[size];
            RandomAccess.Read(file, table, 0);
            c.DmabufTable = table;
        }

        protected override void MainDevice(ZwpLinuxDmabufFeedbackV1 sender, ReadOnlySpan<byte> device) => c.DmabufDevice = BitConverter.ToUInt64(device);

        protected override void TrancheFormats(ZwpLinuxDmabufFeedbackV1 sender, ReadOnlySpan<byte> indices) => c.DmabufFormats = indices.ToArray();

        protected override void Done(ZwpLinuxDmabufFeedbackV1 sender) => c.DmabufDone = true;
    }

    private sealed class ParamsEvents(TestClient c) : ZwpLinuxBufferParamsV1.Listener
    {
        protected override void Failed(ZwpLinuxBufferParamsV1 sender) => c.DmabufFailed++;
    }

    public WlCallback Frame(Action done) => Frame(Surface, done);

    public WlCallback Frame(WlSurface surface, Action done) => surface.Frame(new CallbackEvents(done), null!);

    public WlSubsurface Sub(WlSurface child) => Subcompositor.GetSubsurface(child, Surface, new NoEvents.Subsurface(), null!);

    public WlSurface NewSurface() => Compositor.CreateSurface(new SurfaceEvents(this), null!);

    public void Dispose() => Display.Dispose();

    private sealed class Registry(TestClient c) : WlRegistry.Listener
    {
        protected override void Global(WlRegistry sender, uint name, string @interface, uint version)
        {
            if (@interface == "wl_output") c.OutputNames.Add(name);
            c.Globals[@interface] = (name, version);
        }

        protected override void GlobalRemove(WlRegistry sender, uint name)
        {
            c.Removed.Add(name);
            c.OutputNames.Remove(name);
        }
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

    private sealed class OutputEvents(TestClient c, TestOutput o) : WlOutput.Listener
    {
        protected override void Geometry(WlOutput sender, int x, int y, int physicalWidth, int physicalHeight, WlOutput.SubpixelEnum subpixel,
            string make, string model, WlOutput.TransformEnum transform) => o.Position = (x, y);

        protected override void Mode(WlOutput sender, WlOutput.ModeEnum flags, int width, int height, int refresh)
        {
            o.Mode = (width, height);
            if (c._screens[0] == o) c.Mode = (width, height);   // Mode: glavni ekran
        }

        protected override void Scale(WlOutput sender, int factor)
        {
            if (c._screens[0] == o) c.OutputScale = factor;
        }

        protected override void Name(WlOutput sender, string name) => o.Name = name;
    }

    private sealed class SurfaceEvents(TestClient c) : WlSurface.Listener
    {
        protected override void Enter(WlSurface sender, WlOutput? output)
        {
            c.Events.Add("surface enter output");
            c.SurfaceOn(sender, output, "enter");
        }

        protected override void Leave(WlSurface sender, WlOutput? output) => c.SurfaceOn(sender, output, "leave");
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

    private sealed class KeyboardEvents(TestClient c) : WlKeyboard.Listener
    {
        protected override void Keymap(WlKeyboard sender, WlKeyboard.KeymapFormatEnum format, WaylandFd fd, uint size)
        {
            using var file = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            var bytes = new byte[size];
            RandomAccess.Read(file, bytes, 0);
            c.Keymap = System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0');
        }

        protected override void Enter(WlKeyboard sender, uint serial, WlSurface? surface, ReadOnlySpan<byte> keys)
        {
            c.KeyboardOn = surface;
            c.Events.Add("key enter");
        }

        protected override void Leave(WlKeyboard sender, uint serial, WlSurface? surface) => c.Events.Add("key leave");

        protected override void RepeatInfo(WlKeyboard sender, int rate, int delay) => c.Events.Add($"repeat {rate} {delay}");

        protected override void Key(WlKeyboard sender, uint serial, uint time, uint key, WlKeyboard.KeyStateEnum state) => c.Events.Add($"key {key} {state}");

        protected override void Modifiers(WlKeyboard sender, uint serial, uint depressed, uint latched, uint locked, uint group) =>
            c.Events.Add($"mods {depressed} {locked} {group}");
    }

    private sealed class PointerEvents(TestClient c) : WlPointer.Listener
    {
        protected override void Enter(WlPointer sender, uint serial, WlSurface? surface, WlFixed x, WlFixed y)
        {
            c.Entered = surface;
            c.EnterSerial = serial;
            c.Events.Add($"enter {(double)x} {(double)y}");
        }

        protected override void Leave(WlPointer sender, uint serial, WlSurface? surface) => c.Events.Add("leave");

        protected override void Motion(WlPointer sender, uint time, WlFixed x, WlFixed y) => c.Events.Add($"motion {(double)x} {(double)y}");

        protected override void Button(WlPointer sender, uint serial, uint time, uint button, WlPointer.ButtonStateEnum state) =>
            c.Events.Add($"button {button} {state}");

        protected override void Axis(WlPointer sender, uint time, WlPointer.AxisEnum axis, WlFixed value) => c.Events.Add($"axis {axis} {(double)value}");

        protected override void AxisDiscrete(WlPointer sender, WlPointer.AxisEnum axis, int discrete) => c.Events.Add($"discrete {discrete}");

        protected override void AxisSource(WlPointer sender, WlPointer.AxisSourceEnum source) => c.AxisSources.Add(source);
    }

    private sealed class PopupSurfaceEvents(TestPopup p) : XdgSurface.Listener
    {
        protected override void Configure(XdgSurface sender, uint serial)
        {
            p.Configures++;
            sender.AckConfigure(serial);
        }
    }

    private sealed class PopupEvents(TestPopup p) : XdgPopup.Listener
    {
        protected override void Configure(XdgPopup sender, int x, int y, int width, int height) => p.Configured = (x, y, width, height);

        protected override void PopupDone(XdgPopup sender) => p.Done = true;

        protected override void Repositioned(XdgPopup sender, uint token) => p.Repositioned = token;
    }

    private sealed class DeviceEvents(TestClient c) : WlDataDevice.Listener
    {
        protected override void DataOffer(WlDataDevice sender, NewId<WlDataOffer, WlDataOffer.Listener> id)
        {
            var types = new List<string>();
            c._offers[id.GetAndConsume(new OfferEvents(types, c))] = types;
        }

        protected override void Selection(WlDataDevice sender, WlDataOffer? offer)
        {
            c.Events.Add(offer is null ? "selection none" : "selection");
            c._selection = offer;
        }

        protected override void Enter(WlDataDevice sender, uint serial, WlSurface surface, WlFixed x, WlFixed y, WlDataOffer? id)
        {
            c.DragOffer = id;
            c.DragSerial = serial;
            c.Events.Add($"drag enter {(double)x} {(double)y}");
        }

        protected override void Motion(WlDataDevice sender, uint time, WlFixed x, WlFixed y) => c.Events.Add($"drag motion {(double)x} {(double)y}");

        protected override void Leave(WlDataDevice sender)
        {
            c.DragOffer = null;
            c.Events.Add("drag leave");
        }

        protected override void Drop(WlDataDevice sender) => c.Events.Add("drag drop");
    }

    private sealed class OfferEvents(List<string> types, TestClient c) : WlDataOffer.Listener
    {
        protected override void Offer(WlDataOffer sender, string mimeType) => types.Add(mimeType);

        protected override void SourceActions(WlDataOffer sender, WlDataDeviceManager.DndActionEnum sourceActions) => c.OfferedActions = sourceActions;

        protected override void Action(WlDataOffer sender, WlDataDeviceManager.DndActionEnum dndAction) => c.ChosenAction = dndAction;
    }

    private sealed class SourceEvents(ClipboardSource source) : WlDataSource.Listener
    {
        protected override void Send(WlDataSource sender, string mimeType, WaylandFd fd)
        {
            source.Sent.Add(mimeType);
            var target = fd.Consume();
            var bytes = source.Bytes ?? System.Text.Encoding.UTF8.GetBytes(source.Text);
            new Thread(() => Memory.WriteAndClose(target, bytes)) { IsBackground = true }.Start();
        }

        protected override void Cancelled(WlDataSource sender) => source.Cancelled = true;

        protected override void Target(WlDataSource sender, string? mimeType) => source.Targets.Add(mimeType ?? "(ništa)");

        protected override void Action(WlDataSource sender, WlDataDeviceManager.DndActionEnum dndAction) => source.Action = dndAction;

        protected override void DndDropPerformed(WlDataSource sender) => source.Dropped = true;

        protected override void DndFinished(WlDataSource sender) => source.Finished = true;
    }

    private static class NoEvents
    {
        public sealed class Compositor : WlCompositor.Listener;
        public sealed class Dmabuf : ZwpLinuxDmabufV1.Listener;
        public sealed class Subcompositor : WlSubcompositor.Listener;
        public sealed class Subsurface : WlSubsurface.Listener;
        public sealed class Pool : WlShmPool.Listener;
        public sealed class DataManager : WlDataDeviceManager.Listener;
        public sealed class Viewporter : WpViewporter.Listener;
        public sealed class Viewport : WpViewport.Listener;
        public sealed class Positioner : XdgPositioner.Listener;
        public sealed class Region : WlRegion.Listener;
        public sealed class Activation : XdgActivationV1.Listener;
        public sealed class IdleManager : ZwpIdleInhibitManagerV1.Listener;
        public sealed class Inhibitor : ZwpIdleInhibitorV1.Listener;
    }

    public WpViewport Viewport(WlSurface surface) => Viewporter.GetViewport(surface, new NoEvents.Viewport(), null!);

    public WlRegion Region() => Compositor.CreateRegion(new NoEvents.Region(), null!);
}

/// <summary>Ekran kako ga program vidi.</summary>
public sealed class TestOutput
{
    public uint Global;
    public WlOutput Resource = null!;
    public string Name = "";
    public (int Width, int Height) Mode;
    public (int X, int Y) Position;
}

/// <summary>Meni programa i ono što mu je server javio.</summary>
public sealed class TestPopup(TestClient client, WlSurface surface)
{
    public (int X, int Y, int Width, int Height) Configured;
    public int Configures;
    public bool Done;
    public uint Repositioned;

    public WlSurface Surface { get; } = surface;
    public XdgSurface XdgSurface { get; set; } = null!;
    public XdgPopup Popup { get; set; } = null!;

    /// <summary>Slika menija u veličini koju je dobio.</summary>
    public void Show(uint color)
    {
        var (buffer, _) = client.Buffer(Configured.Width, Configured.Height, color);
        Surface.Attach(buffer, 0, 0);
        Surface.Commit();
        client.Display.Roundtrip();
    }

    public void Destroy()
    {
        Popup.Destroy();
        XdgSurface.Destroy();
        Surface.Destroy();
        client.Display.Roundtrip();
    }
}

/// <summary>Ono što je program kopirao.</summary>
public sealed class ClipboardSource(string text)
{
    public string Text { get; } = text;
    public WlDataSource Resource { get; set; } = null!;
    public List<string> Sent { get; } = [];
    public bool Cancelled;
    public byte[]? Bytes { get; init; }
    public List<string> Targets { get; } = [];
    public WlDataDeviceManager.DndActionEnum Action;
    public bool Dropped, Finished;
}

/// <summary>Deljena memorija i cevi za probu.</summary>
public static class Memory
{
    [DllImport("libc", SetLastError = true)] private static extern int memfd_create([MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint flags);
    [DllImport("libc", SetLastError = true)] private static extern int pipe2([Out] int[] fds, int flags);
    [DllImport("libc", SetLastError = true)] private static extern nint write(int fd, ref byte buffer, nint count);
    [DllImport("libc")] private static extern int close(int fd);

    public static (int Read, int Write) Pipe()
    {
        var fds = new int[2];
        if (pipe2(fds, 0x80000) != 0) throw new IOException("pipe2");
        return (fds[0], fds[1]);
    }

    public static void Close(int fd) => close(fd);

    public static void WriteAndClose(int fd, byte[] bytes)
    {
        for (var done = 0; done < bytes.Length;)
        {
            var n = (int)write(fd, ref bytes[done], bytes.Length - done);
            if (n <= 0) break;
            done += n;
        }

        close(fd);
    }

    public static string ReadToEnd(int fd)
    {
        using var stream = new FileStream(new SafeFileHandle(fd, ownsHandle: true), FileAccess.Read, 1);
        var data = new MemoryStream();
        stream.CopyTo(data);
        return System.Text.Encoding.UTF8.GetString(data.ToArray());
    }

    public static SafeFileHandle Create(long size)
    {
        var fd = memfd_create("probe", 1);
        if (fd < 0) throw new IOException("memfd_create");
        var file = new SafeFileHandle(fd, ownsHandle: true);
        RandomAccess.SetLength(file, size);
        return file;
    }
}
