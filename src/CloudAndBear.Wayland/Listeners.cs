using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.Wayland;
using NWayland.Protocols.XdgDecorationUnstableV1;
using NWayland.Protocols.XdgShell;

namespace CloudAndBear.Wayland;

/// <summary>
/// Zahtevi programa, po protokolima. Ono što još ne podržavamo (meniji, međuspremnik, kursor programa, oblasti)
/// prima se i ne radi ništa, da programi ne pucaju.
/// </summary>
internal static class Listeners
{
    private const int MaxSide = 16384;

    private static Surface? SurfaceOf(WlSurface.Server? resource) => (resource?.Listener as SurfaceListener)?.Surface;

    private static ClientWindow? WindowOf(XdgToplevel.Server? resource) => (resource?.Listener as ToplevelListener)?.Window;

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
            Surface.Attach((buffer?.Listener as BufferListener)?.Buffer);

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

        protected override void Damage(WlSurface.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void DamageBuffer(WlSurface.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void SetOpaqueRegion(WlSurface.Server resource, WlRegion.Server? region)
        {
        }

        protected override void SetInputRegion(WlSurface.Server resource, WlRegion.Server? region)
        {
        }

        protected override void SetBufferTransform(WlSurface.Server resource, WlOutput.TransformEnum transform)
        {
        }

        protected override void SetBufferScale(WlSurface.Server resource, int scale)
        {
        }

        protected override void Offset(WlSurface.Server resource, int x, int y)
        {
        }
    }

    private sealed class CallbackListener : WlCallback.ServerListener;

    private sealed class RegionListener : WlRegion.ServerListener
    {
        protected override void Destroy(WlRegion.Server resource)
        {
        }

        protected override void Add(WlRegion.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void Subtract(WlRegion.Server resource, int x, int y, int width, int height)
        {
        }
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

        protected override void SetPosition(WlSubsurface.Server resource, int x, int y)
        {
            (surface.X, surface.Y) = (x, y);
            surface.Window?.Redraw();
        }

        protected override void PlaceAbove(WlSubsurface.Server resource, WlSurface.Server? sibling)
        {
            if (SurfaceOf(sibling) is { } other) surface.Place(other, above: true);
        }

        protected override void PlaceBelow(WlSubsurface.Server resource, WlSurface.Server? sibling)
        {
            if (SurfaceOf(sibling) is { } other) surface.Place(other, above: false);
        }

        protected override void SetSync(WlSubsurface.Server resource)
        {
        }

        protected override void SetDesync(WlSubsurface.Server resource)
        {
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

    private sealed class BufferListener(ShmBuffer buffer) : WlBuffer.ServerListener
    {
        public ShmBuffer Buffer { get; } = buffer;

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

            var shell = new ShellSurface(target);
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
        protected override void GetToplevel(XdgSurface.Server resource, NewId<XdgToplevel.Server, XdgToplevel.ServerListener> id)
        {
            if (shell.Window is not null) return;

            var window = new ClientWindow(compositor, shell);
            window.Toplevel = id.GetAndConsume(new ToplevelListener(window));
            shell.Window = window;
        }

        // meniji još ne rade: odmah se zatvaraju
        protected override void GetPopup(XdgSurface.Server resource, NewId<XdgPopup.Server, XdgPopup.ServerListener> id,
            XdgSurface.Server? parent, XdgPositioner.Server? positioner) => id.GetAndConsume(new PopupListener()).PopupDone();

        protected override void SetWindowGeometry(XdgSurface.Server resource, int x, int y, int width, int height)
        {
            if (width > 0 && height > 0) shell.Geometry = (x, y, width, height);
        }

        protected override void AckConfigure(XdgSurface.Server resource, uint serial)
        {
        }

        protected override void Destroy(XdgSurface.Server resource)
        {
            shell.Window?.MarkClosed();
            shell.Surface.Shell = null;
        }
    }

    private sealed class ToplevelListener(ClientWindow window) : XdgToplevel.ServerListener
    {
        public ClientWindow Window { get; } = window;

        protected override void Destroy(XdgToplevel.Server resource) => Window.MarkClosed();

        protected override void SetTitle(XdgToplevel.Server resource, string title) => Window.SetTitle(title);

        protected override void SetAppId(XdgToplevel.Server resource, string appId) => Window.SetAppId(appId);

        // veličinu bira desktop; protokol traži odgovor
        protected override void SetMaximized(XdgToplevel.Server resource) => Answer();

        protected override void UnsetMaximized(XdgToplevel.Server resource) => Answer();

        protected override void SetFullscreen(XdgToplevel.Server resource, WlOutput.Server? output) => Answer();

        protected override void UnsetFullscreen(XdgToplevel.Server resource) => Answer();

        private void Answer()
        {
            if (!Window.NeedsFirstConfigure) Window.SendConfigure();
        }

        protected override void SetMinimized(XdgToplevel.Server resource)
        {
        }

        protected override void SetParent(XdgToplevel.Server resource, XdgToplevel.Server? parent)
        {
        }

        protected override void ShowWindowMenu(XdgToplevel.Server resource, WlSeat.Server? seat, uint serial, int x, int y)
        {
        }

        protected override void Move(XdgToplevel.Server resource, WlSeat.Server? seat, uint serial)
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
        protected override void Destroy(XdgPositioner.Server resource)
        {
        }

        protected override void SetSize(XdgPositioner.Server resource, int width, int height)
        {
        }

        protected override void SetAnchorRect(XdgPositioner.Server resource, int x, int y, int width, int height)
        {
        }

        protected override void SetAnchor(XdgPositioner.Server resource, XdgPositioner.AnchorEnum anchor)
        {
        }

        protected override void SetGravity(XdgPositioner.Server resource, XdgPositioner.GravityEnum gravity)
        {
        }

        protected override void SetConstraintAdjustment(XdgPositioner.Server resource, XdgPositioner.ConstraintAdjustmentEnum constraintAdjustment)
        {
        }

        protected override void SetOffset(XdgPositioner.Server resource, int x, int y)
        {
        }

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

    private sealed class PopupListener : XdgPopup.ServerListener
    {
        protected override void Destroy(XdgPopup.Server resource)
        {
        }

        protected override void Grab(XdgPopup.Server resource, WlSeat.Server? seat, uint serial)
        {
        }

        protected override void Reposition(XdgPopup.Server resource, XdgPositioner.Server? positioner, uint token)
        {
        }
    }

    // ---------- ukrasi prozora ----------

    public sealed class DecorationManagerListener : ZxdgDecorationManagerV1.ServerListener
    {
        protected override void Destroy(ZxdgDecorationManagerV1.Server resource)
        {
        }

        protected override void GetToplevelDecoration(ZxdgDecorationManagerV1.Server resource,
            NewId<ZxdgToplevelDecorationV1.Server, ZxdgToplevelDecorationV1.ServerListener> id, XdgToplevel.Server? toplevel)
        {
            var window = WindowOf(toplevel);
            var decoration = id.GetAndConsume(new DecorationListener(window));
            if (window is null) return;

            window.Decoration = decoration;
            if (!window.NeedsFirstConfigure) window.SendConfigure();
        }
    }

    private sealed class DecorationListener(ClientWindow? window) : ZxdgToplevelDecorationV1.ServerListener
    {
        protected override void Destroy(ZxdgToplevelDecorationV1.Server resource)
        {
            if (window is not null) window.Decoration = null;
        }

        protected override void SetMode(ZxdgToplevelDecorationV1.Server resource, ZxdgToplevelDecorationV1.ModeEnum mode) => Answer();

        protected override void UnsetMode(ZxdgToplevelDecorationV1.Server resource) => Answer();

        private void Answer()
        {
            if (window is { NeedsFirstConfigure: false }) window.SendConfigure();
        }
    }

    // ---------- ekran, tastatura i miš ----------

    public static void Describe(WlOutput.Server output, Compositor compositor)
    {
        output.Geometry(0, 0, 0, 0, WlOutput.SubpixelEnum.Unknown, "CloudAndBear", "Desktop", WlOutput.TransformEnum.Normal);
        output.Mode(WlOutput.ModeEnum.Current | WlOutput.ModeEnum.Preferred, compositor.ScreenWidth, compositor.ScreenHeight, 60000);
        if (output.Version >= 4)
        {
            output.Name("CAB-1");
            output.Description("CloudAndBear Desktop");
        }

        if (output.Version < 2) return;

        output.Scale(1);
        output.Done();
    }

    public sealed class OutputListener(ClientState client) : WlOutput.ServerListener
    {
        protected override void Release(WlOutput.Server resource) => client.Outputs.Remove(resource);
    }

    public sealed class SeatListener(Compositor compositor, ClientState client) : WlSeat.ServerListener
    {
        protected override void GetKeyboard(WlSeat.Server resource, NewId<WlKeyboard.Server, WlKeyboard.ServerListener> id)
        {
            var keyboard = id.GetAndConsume(new KeyboardListener(client));
            var (fd, size) = compositor.Seat.Keymap.CreateFile();
            keyboard.Keymap(WlKeyboard.KeymapFormatEnum.XkbV1, fd, size);
            if (keyboard.Version >= 4) keyboard.RepeatInfo(25, 600);
            client.Keyboards.Add(keyboard);
            compositor.Seat.KeyboardAdded(client, keyboard);
        }

        protected override void GetPointer(WlSeat.Server resource, NewId<WlPointer.Server, WlPointer.ServerListener> id) =>
            client.Pointers.Add(id.GetAndConsume(new PointerListener(client)));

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

    private sealed class PointerListener(ClientState client) : WlPointer.ServerListener
    {
        protected override void Release(WlPointer.Server resource) => client.Pointers.Remove(resource);

        // kursor crta desktop; površina kursora programa se ne prikazuje
        protected override void SetCursor(WlPointer.Server resource, uint serial, WlSurface.Server? surface, int hotspotX, int hotspotY)
        {
        }
    }

    private sealed class TouchListener : WlTouch.ServerListener
    {
        protected override void Release(WlTouch.Server resource)
        {
        }
    }

    // ---------- međuspremnik (još ne radi: sledeća faza) ----------

    public sealed class DataDeviceManagerListener : WlDataDeviceManager.ServerListener
    {
        protected override void CreateDataSource(WlDataDeviceManager.Server resource,
            NewId<WlDataSource.Server, WlDataSource.ServerListener> id) => id.GetAndConsume(new DataSourceListener());

        protected override void GetDataDevice(WlDataDeviceManager.Server resource,
            NewId<WlDataDevice.Server, WlDataDevice.ServerListener> id, WlSeat.Server? seat) => id.GetAndConsume(new DataDeviceListener());

        protected override void Release(WlDataDeviceManager.Server resource)
        {
        }
    }

    private sealed class DataSourceListener : WlDataSource.ServerListener
    {
        protected override void Offer(WlDataSource.Server resource, string mimeType)
        {
        }

        protected override void Destroy(WlDataSource.Server resource)
        {
        }

        protected override void SetActions(WlDataSource.Server resource, WlDataDeviceManager.DndActionEnum dndActions)
        {
        }
    }

    private sealed class DataDeviceListener : WlDataDevice.ServerListener
    {
        protected override void StartDrag(WlDataDevice.Server resource, WlDataSource.Server? source, WlSurface.Server? origin,
            WlSurface.Server? icon, uint serial)
        {
        }

        protected override void SetSelection(WlDataDevice.Server resource, WlDataSource.Server? source, uint serial)
        {
        }

        protected override void Release(WlDataDevice.Server resource)
        {
        }
    }
}
