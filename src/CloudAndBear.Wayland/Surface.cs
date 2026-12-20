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

/// <summary>Bafer programa: deljena memorija ili slika na grafičkoj kartici.</summary>
internal abstract class ClientBuffer
{
    public WlBuffer.Server? Resource { get; set; }
}

/// <summary>Bafer na grafičkoj kartici (dmabuf): ne kopira se, pa ga program dobija nazad tek kad ga zameni sledeći.</summary>
internal sealed class DmabufBuffer(GpuBuffer gpu) : ClientBuffer
{
    public GpuBuffer Gpu { get; } = gpu;
}

internal sealed class ShmBuffer(ShmPool pool, int offset, int width, int height, int stride, bool opaque) : ClientBuffer
{
    public ShmPool Pool { get; } = pool;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int Stride { get; } = stride;
    public bool Opaque { get; } = opaque;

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

/// <summary>Oblast (wl_region): pravougaonici koji se redom dodaju ili oduzimaju.</summary>
internal sealed class Region
{
    private readonly List<(bool Add, int X, int Y, int Width, int Height)> _parts = [];

    public void Add(int x, int y, int width, int height) => _parts.Add((true, x, y, width, height));

    public void Subtract(int x, int y, int width, int height) => _parts.Add((false, x, y, width, height));

    public Region Copy()
    {
        var copy = new Region();
        copy._parts.AddRange(_parts);
        return copy;
    }

    public bool Contains(double x, double y)
    {
        var inside = false;
        foreach (var part in _parts)
            if (x >= part.X && y >= part.Y && x < (long)part.X + part.Width && y < (long)part.Y + part.Height)
                inside = part.Add;
        return inside;
    }
}

/// <summary>Izmene površine koje čekaju potvrdu (commit).</summary>
internal sealed class SurfaceState
{
    public bool Attached { get; set; }
    public ClientBuffer? Buffer { get; set; }
    public List<WlCallback.Server> Callbacks { get; } = [];
    public (bool Changed, Region? Value) InputRegion { get; set; }
    public (bool Changed, SourceArea? Value) Source { get; set; }
    public (bool Changed, (int Width, int Height)? Value) Destination { get; set; }
    public (bool Changed, int Value) BufferScale { get; set; }

    /// <summary>Dodaje novije izmene; noviji bafer zamenjuje stari koji nije stigao da se prikaže.</summary>
    public void Merge(SurfaceState newer)
    {
        if (newer.Attached)
        {
            if (Attached && Buffer is { } old && old != newer.Buffer) old.Resource?.Release();
            (Attached, Buffer) = (true, newer.Buffer);
        }

        Callbacks.AddRange(newer.Callbacks);
        if (newer.InputRegion.Changed) InputRegion = newer.InputRegion;
        if (newer.Source.Changed) Source = newer.Source;
        if (newer.Destination.Changed) Destination = newer.Destination;
        if (newer.BufferScale.Changed) BufferScale = newer.BufferScale;
    }
}

/// <summary>Površina programa: slika, oblast unosa, potpovršine i uloga (prozor, meni, kursor).</summary>
internal sealed class Surface(Compositor compositor, ClientState client)
{
    private SurfaceState _pending = new();
    private SurfaceState _committed = new();   // potvrđeno, a sinhronizovana potpovršina čeka roditelja
    private bool _waiting;
    private readonly List<WlCallback.Server> _callbacks = [];
    private Region? _inputRegion;
    private SourceArea? _source;
    private (int Width, int Height)? _destination;
    private DmabufBuffer? _shown;                       // bafer na kartici koji se upravo prikazuje
    private readonly List<DmabufBuffer> _retired = [];   // zamenjeni: program ih dobija nazad kad se nova slika prikaže
    private int _bufferScale = 1;   // slika je ovoliko puta veća od površine (program crta oštro na većoj razmeri)

    public ClientState Client { get; } = client;

    public WlSurface.Server Resource { get; set; } = null!;

    public SurfaceImage? Image { get; private set; }

    public Surface? Parent { get; private set; }

    /// <summary>Položaj potpovršine u odnosu na roditelja.</summary>
    public int X { get; private set; }

    public int Y { get; private set; }

    /// <summary>Novi položaj potpovršine; važi kad roditelj potvrdi.</summary>
    public (int X, int Y)? PendingPosition { get; set; }

    /// <summary>Potpovršina u sinhronom režimu: njene izmene se primenjuju sa roditeljevim.</summary>
    public bool Sync { get; set; }

    public bool Synchronized => Parent is not null && (Sync || Parent.Synchronized);

    /// <summary>Potpovršine ispod i iznad ove, redom crtanja.</summary>
    public List<Surface> Below { get; } = [];

    public List<Surface> Above { get; } = [];

    /// <summary>Uloga u ljusci (prozor ili meni), ako je ima.</summary>
    public ShellSurface? Shell { get; set; }

    /// <summary>Slika kursora miša.</summary>
    public bool IsCursor { get; set; }

    /// <summary>Ekran za koji je programu javljeno da je površina na njemu (null: još nije prikazana).</summary>
    public int? Screen { get; private set; }

    /// <summary>Javlja programu da je površina prešla na dati ekran.</summary>
    public void ShowOn(int screen)
    {
        if (Screen == screen) return;

        foreach (var (output, index) in Client.Outputs)
            if (index == Screen) Resource.Leave(output);

        Screen = screen;
        foreach (var (output, index) in Client.Outputs)
            if (index == screen) Resource.Enter(output);
    }

    /// <summary>Prozor kome površina pripada (preko roditelja ili menija).</summary>
    public ClientWindow? Window => Parent is not null ? Parent.Window : Shell?.Owner;

    /// <summary>Veličina na ekranu (viewporter je menja).</summary>
    public int Width => _destination?.Width ?? (_source is { } area ? (int)area.Width : Scaled(Image?.Width ?? 0));

    public int Height => _destination?.Height ?? (_source is { } area ? (int)area.Height : Scaled(Image?.Height ?? 0));

    // veličina slike u površini: slika od 400 tačaka sa razmerom 2 je površina od 200
    private int Scaled(int pixels) => (pixels + _bufferScale - 1) / _bufferScale;

    public SourceArea SourceArea => _source ?? new SourceArea(0, 0, Image?.Width ?? 0, Image?.Height ?? 0);

    /// <summary>Da li miš na toj tački (u površini) pogađa ovu površinu.</summary>
    public bool Accepts(double x, double y) =>
        Image is not null && x >= 0 && y >= 0 && x < Width && y < Height && (_inputRegion?.Contains(x, y) ?? true);

    public void Attach(ClientBuffer? buffer)
    {
        _pending.Attached = true;
        _pending.Buffer = buffer;
    }

    public void AddFrameCallback(WlCallback.Server callback) => _pending.Callbacks.Add(callback);

    public void SetInputRegion(Region? region) => _pending.InputRegion = (true, region);

    public void SetSource(SourceArea? area) => _pending.Source = (true, area);

    public void SetDestination((int, int)? size) => _pending.Destination = (true, size);

    public void SetBufferScale(int scale) => _pending.BufferScale = (true, scale);

    /// <summary>Razmera slike koju je program poslao (1 = slika je iste veličine kao površina).</summary>
    public int BufferScale => _bufferScale;

    public void Commit()
    {
        // prva potvrda prozora ili menija bez slike: javlja mu se veličina
        if (Shell is { NeedsFirstConfigure: true } shell && !_pending.Attached) shell.Configure();

        _committed.Merge(_pending);
        _pending = new SurfaceState();
        _waiting = true;
        if (Synchronized) return;

        Apply();
        Notify();
    }

    /// <summary>Potpovršina je prešla u nesinhroni režim: ono što je čekalo važi odmah.</summary>
    public void Desynchronize()
    {
        Sync = false;
        if (Synchronized || !_waiting) return;

        Apply();
        Notify();
    }

    private void Apply()
    {
        if (!_waiting) return;

        _waiting = false;
        var state = _committed;
        _committed = new SurfaceState();
        Shell?.ApplyGeometry();

        if (state.InputRegion.Changed) _inputRegion = state.InputRegion.Value;
        if (state.Source.Changed) _source = state.Source.Value;
        if (state.Destination.Changed) _destination = state.Destination.Value;
        if (state.BufferScale.Changed) _bufferScale = state.BufferScale.Value;
        if (state.Attached)
        {
            if (state.Buffer is DmabufBuffer gpu)
            {
                if (_shown != gpu) Retire();
                _shown = gpu;
                Image = new SurfaceImage(gpu.Gpu) { Version = compositor.NextVersion() };
            }
            else if (state.Buffer is not ShmBuffer buffer)
            {
                Retire();
                Image = null;
            }
            else
            {
                Retire();
                if (Image?.Gpu is not null) Image = null;
                if (Image is null || Image.Width != buffer.Width || Image.Height != buffer.Height || Image.Stride != buffer.Stride
                    || Image.Opaque != buffer.Opaque)
                    Image = new SurfaceImage(buffer.Width, buffer.Height, buffer.Stride, buffer.Opaque) { Version = compositor.NextVersion() };
                compositor.CopyFrame(buffer, Image);
                Image.Version = compositor.NextVersion();
                buffer.Resource?.Release();   // slika je prekopirana: program može odmah da koristi bafer
            }
        }

        _callbacks.AddRange(state.Callbacks);
        if (Image is not null && Screen is null && Window is { } shown) ShowOn(compositor.ScreenOf(shown));

        foreach (var child in Below.Concat(Above).ToList())
        {
            if (child.PendingPosition is { } position)
            {
                (child.X, child.Y) = position;
                child.PendingPosition = null;
            }

            if (child.Synchronized) child.Apply();
        }
    }

    private void Notify()
    {
        if (IsCursor)
        {
            compositor.Seat.CursorCommitted(this);
            return;
        }

        // bez prozora (još neprikazano) niko neće javiti "prikazano": odgovara se odmah
        if (Window is { IsClosed: false } owner) owner.Committed(this);
        else SendFrameDone();
    }

    private void Retire()
    {
        if (_shown is { } old) _retired.Add(old);
        _shown = null;
    }

    public void SendFrameDone()
    {
        foreach (var old in _retired)
            if (old != _shown) old.Resource?.Release();
        _retired.Clear();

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
        Sync = true;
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
        Retire();
        foreach (var old in _retired) old.Resource?.Release();
        _retired.Clear();
        _pending = new SurfaceState();
        Image = null;
        compositor.Seat.Forget(this);
        foreach (var child in Below.Concat(Above).ToList()) child.DetachFromParent();
        DetachFromParent();
        Shell?.Remove();
        Client.Surfaces.Remove(this);
    }
}
