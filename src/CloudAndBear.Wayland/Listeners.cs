using CloudAndBear.Ui.Services;
using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.IdleInhibitUnstableV1;
using NWayland.Protocols.Viewporter;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgActivationV1;
using NWayland.Protocols.XdgShell;

namespace CloudAndBear.Wayland;

/// <summary>
/// Zahtevi programa, po protokolima. Ono što ne podržavamo (prevlačenje između programa, dodir) prima se i ne radi
/// ništa, da programi ne pucaju.
/// </summary>
internal static class Listeners
{
    private const int MaxSide = 16384;

    private static Surface? SurfaceOf(WlSurface.Server? resource) => (resource?.Listener as SurfaceListener)?.Surface;


    // ---------- površine ----------

    public sealed class CompositorListener(Compositor compositor, ClientState client) : WlCompositor.ServerListener
    {
        protected override void CreateSurface(WlCompositor.Server resource, NewId<WlSurface.Server, WlSurface.ServerListener> id)
        {
            var surface = new Surface(compositor, client);
            surface.Resource = id.GetAndConsume(new SurfaceListener(surface));
            client.Surfaces.Add(surface);
        }

        protected override void CreateRegion(WlCompositor.Server resource, NewId<WlRegion.Server, WlRegion.ServerListener> id) =>
            id.GetAndConsume(new RegionListener());

        protected override void Release(WlCompositor.Server resource)
        {
        }
    }

    public sealed class SurfaceListener(Surface surface) : WlSurface.ServerListener
    {
        public Surface Surface { get; } = surface;

        protected override void Destroy(WlSurface.Server resource) => Surface.Destroy();

        protected override void Attach(WlSurface.Server resource, WlBuffer.Server? buffer, int x, int y) =>
            Surface.Attach((buffer?.Listener as IBufferSource)?.Buffer);

        protected override void Frame(WlSurface.Server resource, NewId<WlCallback.Server, WlCallback.ServerListener> callback) =>
            Surface.AddFrameCallback(callback.GetAndConsume(new CallbackListener()));

        protected override void Commit(WlSurface.Server resource) => Surface.Commit();

        protected override void GetRelease(WlSurface.Server resource, NewId<WlCallback.Server, WlCallback.ServerListener> callback)
        {
            // bafer se oslobađa odmah pri potvrdi, pa je i ovaj odgovor odmah
            var done = callback.GetAndConsume(new CallbackListener());
            done.Done(0);
            done.Dispose();
        }

        protected override void SetInputRegion(WlSurface.Server resource, WlRegion.Server? region) =>
            Surface.SetInputRegion((region?.Listener as RegionListener)?.Region.Copy());

        protected override void Damage(WlSurface.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void DamageBuffer(WlSurface.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void SetOpaqueRegion(WlSurface.Server resource, WlRegion.Server? region)
        {
        }

        protected override void SetBufferTransform(WlSurface.Server resource, WlOutput.TransformEnum transform)
        {
        }

        protected override void SetBufferScale(WlSurface.Server resource, int scale)
        {
            if (scale < 1) resource.PostError(WlSurface.ErrorEnum.InvalidScale, "razmera mora biti bar 1");
            else Surface.SetBufferScale(Math.Min(scale, 8));
        }

        protected override void Offset(WlSurface.Server resource, int x, int y)
        {
        }
    }

    private sealed class CallbackListener : WlCallback.ServerListener;

    private sealed class RegionListener : WlRegion.ServerListener
    {
        public Region Region { get; } = new();

        protected override void Destroy(WlRegion.Server resource)
        {
        }

        protected override void Add(WlRegion.Server resource, int x, int y, int width, int height) => Region.Add(x, y, width, height);

        protected override void Subtract(WlRegion.Server resource, int x, int y, int width, int height) => Region.Subtract(x, y, width, height);
    }

    public sealed class SubcompositorListener : WlSubcompositor.ServerListener
    {
        protected override void Destroy(WlSubcompositor.Server resource)
        {
        }

        protected override void GetSubsurface(WlSubcompositor.Server resource,
            NewId<WlSubsurface.Server, WlSubsurface.ServerListener> id, WlSurface.Server? surface, WlSurface.Server? parent)
        {
            var child = SurfaceOf(surface);
            var above = SurfaceOf(parent);
            var cycle = false;
            for (var p = above; p is not null; p = p.Parent) cycle |= p == child;
            if (child is null || above is null || cycle || child.Shell is not null)
            {
                resource.PostError(WlDisplay.ErrorEnum.InvalidMethod, "neispravna potpovršina ili roditelj");
                return;
            }

            child.DetachFromParent();
            child.AttachToParent(above);
            id.GetAndConsume(new SubsurfaceListener(child));
        }
    }

    private sealed class SubsurfaceListener(Surface surface) : WlSubsurface.ServerListener
    {
        protected override void Destroy(WlSubsurface.Server resource) => surface.DetachFromParent();

        // položaj i redosled važe kad roditelj potvrdi
        protected override void SetPosition(WlSubsurface.Server resource, int x, int y) => surface.PendingPosition = (x, y);

        protected override void PlaceAbove(WlSubsurface.Server resource, WlSurface.Server? sibling)
        {
            if (SurfaceOf(sibling) is { } other) surface.Place(other, above: true);
        }

        protected override void PlaceBelow(WlSubsurface.Server resource, WlSurface.Server? sibling)
        {
            if (SurfaceOf(sibling) is { } other) surface.Place(other, above: false);
        }

        protected override void SetSync(WlSubsurface.Server resource) => surface.Sync = true;

        protected override void SetDesync(WlSubsurface.Server resource) => surface.Desynchronize();
    }

    // ---------- isecanje i skaliranje (viewporter) ----------

    public sealed class ViewporterListener : WpViewporter.ServerListener
    {
        protected override void Destroy(WpViewporter.Server resource)
        {
        }

        protected override void GetViewport(WpViewporter.Server resource, NewId<WpViewport.Server, WpViewport.ServerListener> id,
            WlSurface.Server? surface) => id.GetAndConsume(new ViewportListener(SurfaceOf(surface)));
    }

    private sealed class ViewportListener(Surface? surface) : WpViewport.ServerListener
    {
        protected override void SetSource(WpViewport.Server resource, WlFixed x, WlFixed y, WlFixed width, WlFixed height)
        {
            var area = new SourceArea((double)x, (double)y, (double)width, (double)height);
            if (area is { X: -1, Y: -1, Width: -1, Height: -1 }) surface?.SetSource(null);
            else if (area.X >= 0 && area.Y >= 0 && area.Width > 0 && area.Height > 0) surface?.SetSource(area);
            else resource.PostError(WpViewport.ErrorEnum.BadValue, "neispravan isečak");
        }

        protected override void SetDestination(WpViewport.Server resource, int width, int height)
        {
            if (width == -1 && height == -1) surface?.SetDestination(null);
            else if (width is > 0 and <= MaxSide && height is > 0 and <= MaxSide) surface?.SetDestination((width, height));
            else resource.PostError(WpViewport.ErrorEnum.BadValue, "neispravna veličina");
        }

        protected override void Destroy(WpViewport.Server resource)
        {
            surface?.SetSource(null);
            surface?.SetDestination(null);
        }
    }

    // ---------- deljena memorija ----------

    public sealed class ShmListener(ClientState client) : WlShm.ServerListener
    {
        protected override void CreatePool(WlShm.Server resource, NewId<WlShmPool.Server, WlShmPool.ServerListener> id, WaylandFd fd, int size)
        {
            var file = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            if (size <= 0)
            {
                file.Dispose();
                resource.PostError(WlShm.ErrorEnum.InvalidStride, "neispravna veličina deljene memorije");
                return;
            }

            var pool = new ShmPool(file, size);
            client.Pools.Add(pool);
            id.GetAndConsume(new PoolListener(pool, resource));
        }

        protected override void Release(WlShm.Server resource)
        {
        }
    }

    private sealed class PoolListener(ShmPool pool, WlShm.Server shm) : WlShmPool.ServerListener
    {
        protected override void CreateBuffer(WlShmPool.Server resource, NewId<WlBuffer.Server, WlBuffer.ServerListener> id, int offset,
            int width, int height, int stride, WlShm.FormatEnum format)
        {
            if (format is not (WlShm.FormatEnum.Argb8888 or WlShm.FormatEnum.Xrgb8888))
            {
                shm.PostError(WlShm.ErrorEnum.InvalidFormat, "format bafera nije podržan");
                return;
            }

            if (offset < 0 || width is <= 0 or > MaxSide || height is <= 0 or > MaxSide || stride < width * 4L
                || offset + (long)stride * height > pool.Size)
            {
                shm.PostError(WlShm.ErrorEnum.InvalidStride, "bafer ne staje u deljenu memoriju");
                return;
            }

            var buffer = new ShmBuffer(pool, offset, width, height, stride, format == WlShm.FormatEnum.Xrgb8888);
            pool.Retain();
            buffer.Resource = id.GetAndConsume(new BufferListener(buffer));
        }

        protected override void Resize(WlShmPool.Server resource, int size)
        {
            if (size > pool.Size) pool.Size = size;
        }

        protected override void Destroy(WlShmPool.Server resource) => pool.Destroy();
    }

    private sealed class BufferListener(ShmBuffer buffer) : WlBuffer.ServerListener, IBufferSource
    {
        public ShmBuffer Buffer { get; } = buffer;

        ClientBuffer IBufferSource.Buffer => Buffer;

        protected override void Destroy(WlBuffer.Server resource)
        {
            Buffer.Resource = null;
            Buffer.Pool.Release();
        }
    }

    // ---------- ljuska: prozori i meniji ----------

    public sealed class ShellListener(Compositor compositor) : XdgWmBase.ServerListener
    {
        protected override void CreatePositioner(XdgWmBase.Server resource, NewId<XdgPositioner.Server, XdgPositioner.ServerListener> id) =>
            id.GetAndConsume(new PositionerListener());

        protected override void GetXdgSurface(XdgWmBase.Server resource, NewId<XdgSurface.Server, XdgSurface.ServerListener> id,
            WlSurface.Server? surface)
        {
            if (SurfaceOf(surface) is not { Shell: null, Parent: null } target)
            {
                resource.PostError(XdgWmBase.ErrorEnum.Role, "površina ne postoji ili već ima ulogu");
                return;
            }

            var shell = new ShellSurface(compositor, target);
            target.Shell = shell;
            shell.Resource = id.GetAndConsume(new ShellSurfaceListener(compositor, shell));
        }

        protected override void Pong(XdgWmBase.Server resource, uint serial)
        {
        }

        protected override void Destroy(XdgWmBase.Server resource)
        {
        }
    }

    private sealed class ShellSurfaceListener(Compositor compositor, ShellSurface shell) : XdgSurface.ServerListener
    {
        public ShellSurface Shell { get; } = shell;

        protected override void GetToplevel(XdgSurface.Server resource, NewId<XdgToplevel.Server, XdgToplevel.ServerListener> id)
        {
            if (Shell.Window is not null || Shell.Popup is not null) return;

            var window = new ClientWindow(compositor, Shell);
            window.Listener = new ToplevelListener(compositor, window);
            window.Toplevel = id.GetAndConsume(window.Listener);
            Shell.Window = window;
        }

        protected override void GetPopup(XdgSurface.Server resource, NewId<XdgPopup.Server, XdgPopup.ServerListener> id,
            XdgSurface.Server? parent, XdgPositioner.Server? positioner)
        {
            var above = (parent?.Listener as ShellSurfaceListener)?.Shell;
            var rules = (positioner?.Listener as PositionerListener)?.State;
            var popup = new Popup(compositor, Shell, above, rules is null ? new PositionerState() : rules with { });
            popup.Resource = id.GetAndConsume(new PopupListener(popup));
            Shell.Popup = popup;
            if (above is null || rules is null || above == Shell) popup.Dismiss();   // bez roditelja nema gde da se prikaže
            else above.Popups.Add(popup);
        }

        protected override void SetWindowGeometry(XdgSurface.Server resource, int x, int y, int width, int height) =>
            Shell.SetGeometry(x, y, width, height);

        protected override void AckConfigure(XdgSurface.Server resource, uint serial)
        {
        }

        protected override void Destroy(XdgSurface.Server resource)
        {
            Shell.Remove();
            Shell.Surface.Shell = null;
        }
    }

    internal sealed class ToplevelListener(Compositor compositor, ClientWindow window) : XdgToplevel.ServerListener
    {
        /// <summary>Menja se kad program sakrije prozor pa ga opet prikaže.</summary>
        public ClientWindow Window { get; set; } = window;

        protected override void Destroy(XdgToplevel.Server resource)
        {
            foreach (var popup in Window.Shell.Popups.ToList()) popup.Dismiss();
            Window.MarkClosed();
            Window.Shell.Window = null;
        }

        protected override void SetTitle(XdgToplevel.Server resource, string title) => Window.SetTitle(title);

        protected override void SetAppId(XdgToplevel.Server resource, string appId) => Window.SetAppId(appId);

        // veličinu bira desktop; protokol traži odgovor
        protected override void SetMaximized(XdgToplevel.Server resource) => Ask(WindowRequest.Maximize);

        protected override void UnsetMaximized(XdgToplevel.Server resource) => Ask(WindowRequest.Restore);

        // ceo ekran je onaj na kom je prozor (željeni izlaz se ne gleda)
        protected override void SetFullscreen(XdgToplevel.Server resource, WlOutput.Server? output) => Fullscreen(true);

        protected override void UnsetFullscreen(XdgToplevel.Server resource) => Fullscreen(false);

        // Odgovara se jednom, stanjem i novom veličinom zajedno. Međuodgovor bez traženog stanja Firefox shvata kao
        // odbijanje: prozor ode preko celog ekrana, a video ostane u strani (kao F11).
        private void Fullscreen(bool wanted)
        {
            if (!Window.AskFullscreen(wanted)) Answer();
        }

        private void Ask(WindowRequest request)
        {
            Window.Request(request);
            Answer();
        }

        private void Answer()
        {
            if (!Window.NeedsFirstConfigure) Window.SendConfigure();
        }

        protected override void SetMinimized(XdgToplevel.Server resource) => Window.Request(WindowRequest.Minimize);

        // pomeranje prozora koje program pokreće (prevlačenje njegove trake) važi samo dok je dugme pritisnuto
        protected override void Move(XdgToplevel.Server resource, WlSeat.Server? seat, uint serial)
        {
            if (compositor.Seat.IsDragging(Window)) Window.Request(WindowRequest.Move);
        }

        protected override void SetParent(XdgToplevel.Server resource, XdgToplevel.Server? parent)
        {
        }

        protected override void ShowWindowMenu(XdgToplevel.Server resource, WlSeat.Server? seat, uint serial, int x, int y)
        {
        }

        protected override void Resize(XdgToplevel.Server resource, WlSeat.Server? seat, uint serial, XdgToplevel.ResizeEdgeEnum edges)
        {
        }

        protected override void SetMaxSize(XdgToplevel.Server resource, int width, int height)
        {
        }

        protected override void SetMinSize(XdgToplevel.Server resource, int width, int height)
        {
        }
    }

    private sealed class PositionerListener : XdgPositioner.ServerListener
    {
        public PositionerState State { get; } = new();

        protected override void Destroy(XdgPositioner.Server resource)
        {
        }

        protected override void SetSize(XdgPositioner.Server resource, int width, int height)
        {
            if (width > 0 && height > 0) State.Size = (width, height);
        }

        protected override void SetAnchorRect(XdgPositioner.Server resource, int x, int y, int width, int height) =>
            State.Anchor = (x, y, Math.Max(0, width), Math.Max(0, height));

        protected override void SetAnchor(XdgPositioner.Server resource, XdgPositioner.AnchorEnum anchor) => State.AnchorEdge = anchor;

        protected override void SetGravity(XdgPositioner.Server resource, XdgPositioner.GravityEnum gravity) => State.Gravity = gravity;

        protected override void SetConstraintAdjustment(XdgPositioner.Server resource,
            XdgPositioner.ConstraintAdjustmentEnum constraintAdjustment) => State.Adjustment = constraintAdjustment;

        protected override void SetOffset(XdgPositioner.Server resource, int x, int y) => State.Offset = (x, y);

        protected override void SetReactive(XdgPositioner.Server resource)
        {
        }

        protected override void SetParentSize(XdgPositioner.Server resource, int parentWidth, int parentHeight)
        {
        }

        protected override void SetParentConfigure(XdgPositioner.Server resource, uint serial)
        {
        }
    }

    private sealed class PopupListener(Popup popup) : XdgPopup.ServerListener
    {
        protected override void Destroy(XdgPopup.Server resource) => popup.Remove();

        protected override void Grab(XdgPopup.Server resource, WlSeat.Server? seat, uint serial) => popup.Grabbed = true;

        protected override void Reposition(XdgPopup.Server resource, XdgPositioner.Server? positioner, uint token)
        {
            if ((positioner?.Listener as PositionerListener)?.State is { } rules) popup.Reposition(rules with { }, token);
        }
    }

    // ---------- ekran ostaje upaljen (idle-inhibit) ----------

    public sealed class IdleInhibitListener(ClientState client) : ZwpIdleInhibitManagerV1.ServerListener
    {
        protected override void Destroy(ZwpIdleInhibitManagerV1.Server resource)
        {
        }

        protected override void CreateInhibitor(ZwpIdleInhibitManagerV1.Server resource,
            NewId<ZwpIdleInhibitorV1.Server, ZwpIdleInhibitorV1.ServerListener> id, WlSurface.Server? surface)
        {
            var inhibitor = new IdleInhibitor(SurfaceOf(surface));
            client.IdleInhibitors.Add(inhibitor);
            id.GetAndConsume(new IdleInhibitorListener(client, inhibitor));
        }
    }

    private sealed class IdleInhibitorListener(ClientState client, IdleInhibitor inhibitor) : ZwpIdleInhibitorV1.ServerListener
    {
        protected override void Destroy(ZwpIdleInhibitorV1.Server resource) => client.IdleInhibitors.Remove(inhibitor);
    }

    // ---------- aktiviranje prozora (xdg-activation) ----------

    public sealed class ActivationListener : XdgActivationV1.ServerListener
    {
        protected override void GetActivationToken(XdgActivationV1.Server resource,
            NewId<XdgActivationTokenV1.Server, XdgActivationTokenV1.ServerListener> id) => id.GetAndConsume(new ActivationTokenListener());

        // program traži da njegov prozor dođe napred (pokrenut pregledač dobije nov link); programe pokreće sam korisnik,
        // pa se zahtev prihvata i bez provere žetona
        protected override void Activate(XdgActivationV1.Server resource, string token, WlSurface.Server? surface) =>
            SurfaceOf(surface)?.Shell?.Window?.Request(WindowRequest.Activate);

        protected override void Destroy(XdgActivationV1.Server resource)
        {
        }
    }

    private sealed class ActivationTokenListener : XdgActivationTokenV1.ServerListener
    {
        protected override void Commit(XdgActivationTokenV1.Server resource) => resource.Done(Guid.NewGuid().ToString("N"));

        protected override void SetSerial(XdgActivationTokenV1.Server resource, uint serial, WlSeat.Server? seat)
        {
        }

        protected override void SetAppId(XdgActivationTokenV1.Server resource, string appId)
        {
        }

        protected override void SetSurface(XdgActivationTokenV1.Server resource, WlSurface.Server? surface)
        {
        }

        protected override void Destroy(XdgActivationTokenV1.Server resource)
        {
        }
    }

    // ---------- ekran, tastatura i miš ----------

    public static void Describe(WlOutput.Server output, ScreenArea area, int screen)
    {
        // razmera desktopa 150 % se programima javlja kao 2: crtaju sliku dvostruko veću (oštru), a desktop je smanji;
        // veličina ekrana je u istim merama kao površine, pa "veličina / razmera" daje veličinu u merama desktopa
        var scale = Math.Max(1, (int)Math.Ceiling(area.Scale - 0.001));
        output.Geometry(area.X, area.Y, 0, 0, WlOutput.SubpixelEnum.Unknown, "CloudAndBear", "Desktop", WlOutput.TransformEnum.Normal);
        output.Mode(WlOutput.ModeEnum.Current | WlOutput.ModeEnum.Preferred, area.Width * scale, area.Height * scale, 60000);
        if (output.Version >= 4)
        {
            output.Name($"CAB-{screen + 1}");
            output.Description(screen == 0 ? "CloudAndBear Desktop" : "CloudAndBear spoljni monitor");
        }

        if (output.Version < 2) return;

        output.Scale(scale);
        output.Done();
    }

    public sealed class OutputListener(ClientState client) : WlOutput.ServerListener
    {
        protected override void Release(WlOutput.Server resource) => client.Outputs.RemoveAll(o => o.Resource == resource);
    }

    public sealed class SeatListener(Compositor compositor, ClientState client) : WlSeat.ServerListener
    {
        protected override void GetKeyboard(WlSeat.Server resource, NewId<WlKeyboard.Server, WlKeyboard.ServerListener> id)
        {
            var keyboard = id.GetAndConsume(new KeyboardListener(client));
            var (fd, size) = compositor.Seat.Keymap.CreateFile();
            keyboard.Keymap(WlKeyboard.KeymapFormatEnum.XkbV1, fd, size);
            if (keyboard.Version >= 4) keyboard.RepeatInfo(compositor.RepeatRate, compositor.RepeatDelay);
            client.Keyboards.Add(keyboard);
            compositor.Seat.KeyboardAdded(client, keyboard);
        }

        protected override void GetPointer(WlSeat.Server resource, NewId<WlPointer.Server, WlPointer.ServerListener> id) =>
            client.Pointers.Add(id.GetAndConsume(new PointerListener(compositor, client)));

        protected override void GetTouch(WlSeat.Server resource, NewId<WlTouch.Server, WlTouch.ServerListener> id) =>
            id.GetAndConsume(new TouchListener());

        protected override void Release(WlSeat.Server resource)
        {
        }
    }

    private sealed class KeyboardListener(ClientState client) : WlKeyboard.ServerListener
    {
        protected override void Release(WlKeyboard.Server resource) => client.Keyboards.Remove(resource);
    }

    private sealed class PointerListener(Compositor compositor, ClientState client) : WlPointer.ServerListener
    {
        protected override void Release(WlPointer.Server resource) => client.Pointers.Remove(resource);

        protected override void SetCursor(WlPointer.Server resource, uint serial, WlSurface.Server? surface, int hotspotX, int hotspotY) =>
            compositor.Seat.SetCursor(client, SurfaceOf(surface), hotspotX, hotspotY);
    }

    private sealed class TouchListener : WlTouch.ServerListener
    {
        protected override void Release(WlTouch.Server resource)
        {
        }
    }

    // ---------- međuspremnik ----------

    public sealed class DataDeviceManagerListener(Compositor compositor, ClientState client) : WlDataDeviceManager.ServerListener
    {
        protected override void CreateDataSource(WlDataDeviceManager.Server resource, NewId<WlDataSource.Server, WlDataSource.ServerListener> id)
        {
            var source = new DataSource(client);
            source.Resource = id.GetAndConsume(new DataSourceListener(compositor, source));
        }

        protected override void GetDataDevice(WlDataDeviceManager.Server resource,
            NewId<WlDataDevice.Server, WlDataDevice.ServerListener> id, WlSeat.Server? seat)
        {
            var device = id.GetAndConsume(new DataDeviceListener(compositor, client));
            client.DataDevices.Add(device);
            if (compositor.Seat.KeyboardClient == client) compositor.Clipboard.Offer(device);
        }

        protected override void Release(WlDataDeviceManager.Server resource)
        {
        }
    }

    private sealed class DataSourceListener(Compositor compositor, DataSource source) : WlDataSource.ServerListener
    {
        public DataSource Source { get; } = source;

        protected override void Offer(WlDataSource.Server resource, string mimeType)
        {
            if (Source.Types.Count < 100) Source.Types.Add(mimeType);
        }

        protected override void Destroy(WlDataSource.Server resource) => compositor.Clipboard.Destroyed(Source);

        protected override void SetActions(WlDataSource.Server resource, WlDataDeviceManager.DndActionEnum dndActions) => Source.Actions = dndActions;
    }

    private sealed class DataDeviceListener(Compositor compositor, ClientState client) : WlDataDevice.ServerListener
    {
        // prevlačenje sadržaja (drag and drop): dok traje, miš ne ide programima nego odredištu stižu enter/motion/drop
        protected override void StartDrag(WlDataDevice.Server resource, WlDataSource.Server? source, WlSurface.Server? origin,
            WlSurface.Server? icon, uint serial) => compositor.Seat.StartDrag(client, (source?.Listener as DataSourceListener)?.Source, source);

        protected override void SetSelection(WlDataDevice.Server resource, WlDataSource.Server? source, uint serial) =>
            compositor.Clipboard.SetClientSelection(client, (source?.Listener as DataSourceListener)?.Source);

        protected override void Release(WlDataDevice.Server resource) => client.DataDevices.Remove(resource);
    }

    /// <summary>Ponuda koju odredište dobija dok se preko njega prevlači.</summary>
    public sealed class DragOfferListener(Seat seat, Drag drag) : WlDataOffer.ServerListener
    {
        protected override void Receive(WlDataOffer.Server resource, string mimeType, WaylandFd fd) => seat.DragReceive(drag, mimeType, fd.Consume());

        protected override void Accept(WlDataOffer.Server resource, uint serial, string? mimeType) => seat.DragAccept(drag, mimeType);

        protected override void Destroy(WlDataOffer.Server resource)
        {
        }

        protected override void Finish(WlDataOffer.Server resource) => seat.DragFinish(drag);

        protected override void SetActions(WlDataOffer.Server resource, WlDataDeviceManager.DndActionEnum dndActions,
            WlDataDeviceManager.DndActionEnum preferredAction) => seat.DragActions(drag, resource, dndActions, preferredAction);
    }

    public sealed class DataOfferListener(Clipboard clipboard, int generation) : WlDataOffer.ServerListener
    {
        protected override void Receive(WlDataOffer.Server resource, string mimeType, WaylandFd fd) =>
            clipboard.Receive(generation, mimeType, fd.Consume());

        protected override void Accept(WlDataOffer.Server resource, uint serial, string? mimeType)
        {
        }

        protected override void Destroy(WlDataOffer.Server resource)
        {
        }

        protected override void Finish(WlDataOffer.Server resource)
        {
        }

        protected override void SetActions(WlDataOffer.Server resource, WlDataDeviceManager.DndActionEnum dndActions,
            WlDataDeviceManager.DndActionEnum preferredAction)
        {
        }
    }
}
