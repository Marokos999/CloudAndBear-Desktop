using CloudAndBear.Ui.Services;
using Microsoft.Win32.SafeHandles;
using NWayland.Protocols.Wayland;

namespace CloudAndBear.Wayland;

/// <summary>
/// Deljena memorija programa. Čita se kao fajl (a ne preslikava u memoriju): kad program skrati fajl, dobija se
/// kraće čitanje umesto pada desktopa.
/// </summary>
internal sealed class ShmPool(SafeFileHandle file, long size)
{
    private int _buffers;
    private bool _destroyed;

    public SafeFileHandle File { get; } = file;

    public long Size { get; set; } = size;

    public void Retain() => _buffers++;

    public void Release()
    {
        _buffers--;
        CloseWhenUnused();
    }

    public void Destroy()
    {
        _destroyed = true;
        CloseWhenUnused();
    }

    /// <summary>Program je otišao: zatvara se odmah.</summary>
    public void Close() => File.Dispose();

    private void CloseWhenUnused()
    {
        if (_destroyed && _buffers <= 0) File.Dispose();
    }
}

internal sealed class ShmBuffer(ShmPool pool, int offset, int width, int height, int stride, bool opaque)
{
    public ShmPool Pool { get; } = pool;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int Stride { get; } = stride;
    public bool Opaque { get; } = opaque;

    public WlBuffer.Server? Resource { get; set; }

    public void CopyTo(SurfaceImage image)
    {
        var target = image.Pixels.AsSpan();
        var done = 0;
        while (done < target.Length)
        {
            var read = Pool.File.IsClosed ? 0 : RandomAccess.Read(Pool.File, target[done..], (long)offset + done);
            if (read <= 0)
            {
                target[done..].Clear();   // fajl je kraći nego što je program najavio
                return;
            }

            done += read;
        }
    }
}

/// <summary>Površina programa: ono što čeka potvrdu (commit), trenutna slika i potpovršine.</summary>
internal sealed class Surface(Compositor compositor, ClientState client)
{
    private ShmBuffer? _pendingBuffer;
    private bool _attached;
    private readonly List<WlCallback.Server> _pendingCallbacks = [];
    private readonly List<WlCallback.Server> _callbacks = [];

    public ClientState Client { get; } = client;

    public WlSurface.Server Resource { get; set; } = null!;

    public SurfaceImage? Image { get; private set; }

    public Surface? Parent { get; private set; }

    /// <summary>Položaj potpovršine u odnosu na roditelja.</summary>
    public int X { get; set; }

    public int Y { get; set; }

    /// <summary>Potpovršine ispod i iznad ove, redom crtanja.</summary>
    public List<Surface> Below { get; } = [];

    public List<Surface> Above { get; } = [];

    /// <summary>Uloga u ljusci (prozor ili meni), ako je ima.</summary>
    public ShellSurface? Shell { get; set; }

    /// <summary>Prozor kome površina pripada (preko roditelja).</summary>
    public ClientWindow? Window => Parent is not null ? Parent.Window : Shell?.Window;

    public void Attach(ShmBuffer? buffer)
    {
        _pendingBuffer = buffer;
        _attached = true;
    }

    public void AddFrameCallback(WlCallback.Server callback) => _pendingCallbacks.Add(callback);

    public void Commit()
    {
        var window = Parent is null ? Shell?.Window : null;
        if (window is not null && window.NeedsFirstConfigure && !_attached) window.SendConfigure();

        if (_attached)
        {
            _attached = false;
            if (_pendingBuffer is not { } buffer) Image = null;
            else
            {
                if (Image is null || Image.Width != buffer.Width || Image.Height != buffer.Height || Image.Stride != buffer.Stride
                    || Image.Opaque != buffer.Opaque)
                    Image = new SurfaceImage(buffer.Width, buffer.Height, buffer.Stride, buffer.Opaque) { Version = compositor.NextVersion() };
                compositor.CopyFrame(buffer, Image);
                Image.Version = compositor.NextVersion();
                buffer.Resource?.Release();   // slika je prekopirana: program može odmah da koristi bafer
            }

            _pendingBuffer = null;
        }

        _callbacks.AddRange(_pendingCallbacks);
        _pendingCallbacks.Clear();

        // bez prozora (kursor, još neprikazano) niko neće javiti "prikazano": odgovara se odmah
        if (Window is { } owner && !owner.IsClosed) owner.Committed(this);
        else SendFrameDone();
    }

    public void SendFrameDone()
    {
        foreach (var callback in _callbacks)
        {
            callback.Done(Compositor.Time);
            callback.Dispose();
        }

        _callbacks.Clear();
    }

    public void AttachToParent(Surface parent)
    {
        Parent = parent;
        parent.Above.Add(this);
    }

    public void DetachFromParent()
    {
        if (Parent is not { } parent) return;

        parent.Below.Remove(this);
        parent.Above.Remove(this);
        Parent = null;
        parent.Window?.Redraw();
    }

    /// <summary>Redosled među potpovršinama istog roditelja; <paramref name="sibling"/> može biti i sam roditelj.</summary>
    public void Place(Surface sibling, bool above)
    {
        if (Parent is not { } parent || sibling == this) return;

        parent.Below.Remove(this);
        parent.Above.Remove(this);
        if (sibling == parent)
        {
            if (above) parent.Above.Insert(0, this);
            else parent.Below.Add(this);
        }
        else if (parent.Above.IndexOf(sibling) is >= 0 and var a) parent.Above.Insert(above ? a + 1 : a, this);
        else if (parent.Below.IndexOf(sibling) is >= 0 and var b) parent.Below.Insert(above ? b + 1 : b, this);
        else parent.Above.Add(this);
    }

    public void Destroy()
    {
        _callbacks.Clear();
        _pendingCallbacks.Clear();
        Image = null;
        compositor.Seat.Forget(this);
        foreach (var child in Below.Concat(Above).ToList()) child.DetachFromParent();
        DetachFromParent();
        Shell?.Window?.MarkClosed();
        Client.Surfaces.Remove(this);
    }
}
