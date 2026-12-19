using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.OpenGL;

namespace CloudAndBear.Device;

/// <summary>
/// Slika ekrana kao PipeWire tok (<c>Video/Source</c>), za deljenje ekrana preko portala: program koji deli (pregledač)
/// dobija broj čvora i čita slike iz PipeWire-a. Tok postoji samo dok traje deljenje. Slike su BGRx, u veličini ekrana
/// računara, najviše <see cref="MaxFps"/> u sekundi; bafere pravi PipeWire (memfd), mi ih samo punimo.
/// </summary>
internal sealed class PipeWireCast(Action<string> log) : IDisposable
{
    public const int MaxFps = 30;

    private const string Lib = "libpipewire-0.3.so.0";
    private const uint AnyId = 0xffffffff;
    private const int Output = 1;
    private const int MapBuffers = 1 << 2, Driver = 1 << 3;
    private const uint ParamFormat = 4;

    private delegate void StateChanged(IntPtr data, int old, int state, IntPtr error);
    private delegate void ParamChanged(IntPtr data, uint id, IntPtr param);

    private readonly object _gate = new();
    private readonly Stopwatch _sinceFrame = Stopwatch.StartNew();
    private IntPtr _loop, _context, _core, _stream, _hook, _events, _formatPod, _buffersPod;
    private StateChanged? _stateChanged;   // delegati moraju da žive dok ih PipeWire zove
    private ParamChanged? _paramChanged;
    private PixelSize _size;
    private byte[] _pixels = [];
    private ExternalMonitor.GlReader? _reader;
    private volatile bool _active;
    private volatile bool _streaming;
    private static bool _initialized;

    /// <summary>Tok je otvoren (deljenje traje).</summary>
    public bool IsActive => _active;

    /// <summary>Veličina slike u toku.</summary>
    public PixelSize Size => _size;

    /// <summary>Zove se kad tok stane zbog greške ili ga PipeWire zatvori.</summary>
    public event Action? Stopped;

    /// <summary>Neko je počeo da čita tok: treba mu prva slika.</summary>
    public event Action? Streaming;

    /// <summary>Otvara tok date veličine i vraća broj njegovog čvora u PipeWire-u.</summary>
    public uint Start(PixelSize size)
    {
        lock (_gate)
        {
            if (_active) Stop();
            if (!_initialized)
            {
                pw_init(IntPtr.Zero, IntPtr.Zero);
                _initialized = true;
            }

            _size = size;
            try
            {
                _loop = pw_thread_loop_new("cab-cast", IntPtr.Zero);
                if (_loop == IntPtr.Zero) throw new IOException("PipeWire petlja se ne može napraviti");

                _context = pw_context_new(pw_thread_loop_get_loop(_loop), IntPtr.Zero, 0);
                if (_context == IntPtr.Zero) throw new IOException("PipeWire kontekst se ne može napraviti");
                if (pw_thread_loop_start(_loop) != 0) throw new IOException("PipeWire petlja se ne pokreće");

                pw_thread_loop_lock(_loop);
                try
                {
                    _core = pw_context_connect(_context, IntPtr.Zero, 0);
                    if (_core == IntPtr.Zero) throw new IOException("nema veze sa PipeWire-om (da li radi pipewire.service?)");

                    var properties = pw_properties_new_string("media.class=Video/Source node.name=cloudandbear-screen node.description=\"CloudAndBear ekran\"");
                    _stream = pw_stream_new(_core, "cloudandbear-screen", properties);
                    if (_stream == IntPtr.Zero) throw new IOException("PipeWire tok se ne može napraviti");

                    _stateChanged = OnState;
                    _paramChanged = OnParam;
                    // pw_stream_events: verzija pa jedanaest pokazivača (destroy, state_changed, control_info, io_changed,
                    // param_changed, add_buffer, remove_buffer, process, drained, command, trigger_done)
                    _events = Zeroed(8 + 11 * IntPtr.Size);
                    Marshal.WriteInt32(_events, 0, 2);
                    Marshal.WriteIntPtr(_events, 8 + 1 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_stateChanged));
                    Marshal.WriteIntPtr(_events, 8 + 4 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(_paramChanged));
                    _hook = Zeroed(6 * IntPtr.Size);   // spa_hook, puni ga PipeWire
                    pw_stream_add_listener(_stream, _hook, _events, IntPtr.Zero);

                    _formatPod = Unmanaged(SpaPod.VideoFormat(size.Width, size.Height));
                    _buffersPod = Unmanaged(SpaPod.Buffers(size.Width, size.Height));
                    var result = pw_stream_connect(_stream, Output, AnyId, Driver | MapBuffers, [_formatPod], 1);
                    if (result < 0) throw new IOException($"PipeWire tok se ne povezuje (errno {-result})");
                }
                finally
                {
                    pw_thread_loop_unlock(_loop);
                }

                // broj čvora stiže kad ga PipeWire prijavi
                var wait = Stopwatch.StartNew();
                var node = AnyId;
                while (node == AnyId && wait.Elapsed < TimeSpan.FromSeconds(3))
                {
                    Thread.Sleep(20);
                    pw_thread_loop_lock(_loop);
                    node = pw_stream_get_node_id(_stream);
                    pw_thread_loop_unlock(_loop);
                }

                if (node == AnyId) throw new IOException("PipeWire nije prijavio čvor toka");

                _active = true;
                log($"Deljenje ekrana: tok {size.Width}x{size.Height}, čvor {node}.");
                return node;
            }
            catch
            {
                Close();
                throw;
            }
        }
    }

    /// <summary>
    /// Zove nit koja crta, dok je slika još u grafici: čita dati deo okvira i šalje ga u tok. Bez posla kad se ne deli.
    /// </summary>
    public void Capture(IGlContext context, int framebuffer, PixelRect part, int height)
    {
        if (!_streaming || part.Size != _size || _sinceFrame.ElapsedMilliseconds < 1000 / MaxFps) return;

        try
        {
            var length = part.Width * part.Height * 4;
            if (_pixels.Length != length) _pixels = new byte[length];
            (_reader ??= new ExternalMonitor.GlReader(context.GlInterface)).Read(context.GlInterface, framebuffer, part.X, height - part.Bottom, part.Size, _pixels);
            Push(_pixels, part.Size, bottomUp: true);
        }
        catch (Exception e)
        {
            log("Deljenje ekrana: " + e.Message);
            _streaming = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Stop();
                Stopped?.Invoke();
            });
        }
    }

    /// <summary>Šalje sliku (BGRA, red po red) u tok; netačno kad niko ne čita ili nema slobodnog bafera.</summary>
    public bool Push(byte[] pixels, PixelSize size, bool bottomUp)
    {
        if (!_active || !_streaming || size != _size) return false;

        _sinceFrame.Restart();
        pw_thread_loop_lock(_loop);
        try
        {
            var buffer = pw_stream_dequeue_buffer(_stream);
            if (buffer == IntPtr.Zero) return false;

            // pw_buffer.buffer -> spa_buffer { n_metas, n_datas, metas, datas } -> spa_data { type, flags, fd, mapoffset, maxsize, data, chunk }
            var spaBuffer = Marshal.ReadIntPtr(buffer);
            var datas = Marshal.ReadIntPtr(spaBuffer, 16);
            var maxSize = Marshal.ReadInt32(datas, 20);
            var target = Marshal.ReadIntPtr(datas, 24);
            var chunk = Marshal.ReadIntPtr(datas, 32);
            var stride = size.Width * 4;
            var total = stride * size.Height;
            if (target != IntPtr.Zero && maxSize >= total)
            {
                for (var row = 0; row < size.Height; row++)
                    Marshal.Copy(pixels, (bottomUp ? size.Height - 1 - row : row) * stride, target + row * stride, stride);
                Marshal.WriteInt32(chunk, 0, 0);        // offset
                Marshal.WriteInt32(chunk, 4, total);    // size
                Marshal.WriteInt32(chunk, 8, stride);   // stride
                Marshal.WriteInt32(chunk, 12, 0);       // flags
            }

            pw_stream_queue_buffer(_stream, buffer);
            return true;
        }
        finally
        {
            pw_thread_loop_unlock(_loop);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_loop == IntPtr.Zero) return;

            Close();
            log("Deljenje ekrana: tok je zatvoren.");
        }
    }

    private void Close()
    {
        _active = false;
        _streaming = false;
        if (_loop != IntPtr.Zero) pw_thread_loop_stop(_loop);
        if (_stream != IntPtr.Zero) pw_stream_destroy(_stream);
        if (_core != IntPtr.Zero) pw_core_disconnect(_core);
        if (_context != IntPtr.Zero) pw_context_destroy(_context);
        if (_loop != IntPtr.Zero) pw_thread_loop_destroy(_loop);
        foreach (var memory in new[] { _hook, _events, _formatPod, _buffersPod })
            if (memory != IntPtr.Zero) Marshal.FreeHGlobal(memory);
        _loop = _context = _core = _stream = _hook = _events = _formatPod = _buffersPod = IntPtr.Zero;
    }

    public void Dispose() => Stop();

    // stanja toka: -1 greška, 0 nepovezan, 1 povezivanje, 2 pauziran, 3 teče
    private void OnState(IntPtr data, int old, int state, IntPtr error)
    {
        var was = _streaming;
        _streaming = state == 3;
        if (_streaming && !was) ThreadPool.QueueUserWorkItem(_ => Streaming?.Invoke());
        if (state == -1) log("Deljenje ekrana: greška toka: " + Marshal.PtrToStringUTF8(error));
        if (state is -1 or 0 && _active)
        {
            _active = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Stop();
                Stopped?.Invoke();
            });
        }
    }

    // format je dogovoren: javljamo kakve bafere hoćemo
    private void OnParam(IntPtr data, uint id, IntPtr param)
    {
        if (id != ParamFormat || param == IntPtr.Zero || _stream == IntPtr.Zero) return;

        pw_stream_update_params(_stream, [_buffersPod], 1);
    }

    private static IntPtr Zeroed(int size)
    {
        var memory = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, memory, size);
        return memory;
    }

    private static IntPtr Unmanaged(byte[] bytes)
    {
        var memory = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        return memory;
    }

    [DllImport(Lib)] private static extern void pw_init(IntPtr argc, IntPtr argv);
    [DllImport(Lib)] private static extern IntPtr pw_thread_loop_new(string name, IntPtr props);
    [DllImport(Lib)] private static extern IntPtr pw_thread_loop_get_loop(IntPtr loop);
    [DllImport(Lib)] private static extern int pw_thread_loop_start(IntPtr loop);
    [DllImport(Lib)] private static extern void pw_thread_loop_stop(IntPtr loop);
    [DllImport(Lib)] private static extern void pw_thread_loop_lock(IntPtr loop);
    [DllImport(Lib)] private static extern void pw_thread_loop_unlock(IntPtr loop);
    [DllImport(Lib)] private static extern void pw_thread_loop_destroy(IntPtr loop);
    [DllImport(Lib)] private static extern IntPtr pw_context_new(IntPtr loop, IntPtr props, nuint userDataSize);
    [DllImport(Lib)] private static extern void pw_context_destroy(IntPtr context);
    [DllImport(Lib)] private static extern IntPtr pw_context_connect(IntPtr context, IntPtr props, nuint userDataSize);
    [DllImport(Lib)] private static extern int pw_core_disconnect(IntPtr core);
    [DllImport(Lib)] private static extern IntPtr pw_properties_new_string(string args);
    [DllImport(Lib)] private static extern IntPtr pw_stream_new(IntPtr core, string name, IntPtr props);
    [DllImport(Lib)] private static extern void pw_stream_add_listener(IntPtr stream, IntPtr hook, IntPtr events, IntPtr data);
    [DllImport(Lib)] private static extern int pw_stream_connect(IntPtr stream, int direction, uint target, int flags, IntPtr[] parameters, uint count);
    [DllImport(Lib)] private static extern int pw_stream_update_params(IntPtr stream, IntPtr[] parameters, uint count);
    [DllImport(Lib)] private static extern uint pw_stream_get_node_id(IntPtr stream);
    [DllImport(Lib)] private static extern IntPtr pw_stream_dequeue_buffer(IntPtr stream);
    [DllImport(Lib)] private static extern int pw_stream_queue_buffer(IntPtr stream, IntPtr buffer);
    [DllImport(Lib)] private static extern void pw_stream_destroy(IntPtr stream);
}

/// <summary>
/// SPA "pod" zapisi (binarni opis parametara PipeWire-a) koje tok šalje: format slike i traženi baferi. Svaki pod je
/// veličina i tip (po 4 bajta), pa telo dopunjeno do 8 bajtova.
/// </summary>
public static class SpaPod
{
    private const uint TypeId = 3, TypeInt = 4, TypeRectangle = 10, TypeFraction = 11, TypeObject = 15, TypeChoice = 19;
    private const uint ObjectFormat = 0x40003, ObjectParamBuffers = 0x40004;
    private const uint ParamEnumFormat = 3, ParamBuffers = 5;
    private const uint MediaTypeVideo = 2, MediaSubtypeRaw = 1, VideoFormatBgrx = 8;
    private const uint KeyMediaType = 1, KeyMediaSubtype = 2, KeyVideoFormat = 0x20001, KeyVideoSize = 0x20003, KeyVideoFramerate = 0x20004;
    private const uint KeyBuffers = 1, KeyBlocks = 2, KeySize = 3, KeyStride = 4, KeyDataType = 6;
    private const uint ChoiceRange = 1, ChoiceFlags = 4;
    private const uint DataMemFd = 2;

    /// <summary>Ponuda formata: sirova slika BGRx date veličine, promenljiv broj slika u sekundi.</summary>
    public static byte[] VideoFormat(int width, int height) => Object(ObjectFormat, ParamEnumFormat,
        Property(KeyMediaType, Pod(TypeId, MediaTypeVideo)),
        Property(KeyMediaSubtype, Pod(TypeId, MediaSubtypeRaw)),
        Property(KeyVideoFormat, Pod(TypeId, VideoFormatBgrx)),
        Property(KeyVideoSize, Pod(TypeRectangle, (uint)width, (uint)height)),
        Property(KeyVideoFramerate, Pod(TypeFraction, 0, 1)));

    /// <summary>Baferi: jedan blok memorije po slici, veličine cele slike, kao deljena memorija (memfd).</summary>
    public static byte[] Buffers(int width, int height) => Object(ObjectParamBuffers, ParamBuffers,
        Property(KeyBuffers, Choice(ChoiceRange, TypeInt, 4, 4, 2, 8)),
        Property(KeyBlocks, Pod(TypeInt, 1)),
        Property(KeySize, Pod(TypeInt, (uint)(width * height * 4))),
        Property(KeyStride, Pod(TypeInt, (uint)(width * 4))),
        Property(KeyDataType, Choice(ChoiceFlags, TypeInt, 4, 1u << (int)DataMemFd)));

    private static byte[] Pod(uint type, params uint[] values)
    {
        var body = values.Length * 4;
        var bytes = new byte[8 + Padded(body)];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), (uint)body);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), type);
        for (var i = 0; i < values.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(8 + i * 4), values[i]);
        return bytes;
    }

    // izbor: vrsta izbora, zastavice, veličina i tip vrednosti, pa vrednosti (prva je podrazumevana)
    private static byte[] Choice(uint kind, uint childType, uint childSize, params uint[] values)
    {
        var body = 16 + values.Length * (int)childSize;
        var bytes = new byte[8 + Padded(body)];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), (uint)body);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), TypeChoice);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), kind);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), 0u);
        BitConverter.TryWriteBytes(bytes.AsSpan(16), childSize);
        BitConverter.TryWriteBytes(bytes.AsSpan(20), childType);
        for (var i = 0; i < values.Length; i++) BitConverter.TryWriteBytes(bytes.AsSpan(24 + i * (int)childSize), values[i]);
        return bytes;
    }

    private static byte[] Property(uint key, byte[] value)
    {
        var bytes = new byte[8 + value.Length];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), key);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), 0u);
        value.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Object(uint type, uint id, params byte[][] properties)
    {
        var body = 8 + properties.Sum(p => p.Length);
        var bytes = new byte[8 + body];
        BitConverter.TryWriteBytes(bytes.AsSpan(0), (uint)body);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), TypeObject);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), type);
        BitConverter.TryWriteBytes(bytes.AsSpan(12), id);
        var at = 16;
        foreach (var property in properties)
        {
            property.CopyTo(bytes, at);
            at += property.Length;
        }

        return bytes;
    }

    private static int Padded(int size) => (size + 7) & ~7;
}

/// <summary>Veza između portala i toka: deli se ekran računara u njegovoj veličini u tačkama.</summary>
internal sealed class DeviceScreenCaster(PipeWireCast cast) : CloudAndBear.Ui.Services.IScreenCaster
{
    /// <summary>Veličina ekrana računara; postavlja se kad se ekran otvori.</summary>
    public Func<PixelSize>? Size { get; set; }

    public event Action? Stopped
    {
        add => cast.Stopped += value;
        remove => cast.Stopped -= value;
    }

    public (uint Node, int Width, int Height) Start()
    {
        var size = Size?.Invoke() ?? throw new IOException("ekran još nije otvoren");
        return (cast.Start(size), size.Width, size.Height);
    }

    public void Stop() => cast.Stop();
}
