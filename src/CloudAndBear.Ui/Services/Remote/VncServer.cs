using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace CloudAndBear.Ui.Services.Remote;

/// <summary>Unos koji stiže sa udaljenog klijenta; ide istim putem kao miš i tastatura računara.</summary>
public interface IRemoteInput
{
    /// <summary>Pokazivač na mestu zadatom kao deo širine i visine cele slike (0–1).</summary>
    void Move(double x, double y);

    /// <param name="button">0 levo, 1 srednje, 2 desno.</param>
    void Button(int button, bool down);

    /// <param name="steps">Pozitivno: nagore.</param>
    void Scroll(int steps);

    /// <param name="keysym">X11 oznaka tastera, kako je šalje VNC klijent.</param>
    void Key(uint keysym, bool down);
}

/// <summary>Prosleđuje unos onome ko se kasnije prijavi (uređaj pravi ulaz posle servisa).</summary>
public sealed class RemoteInputRelay : IRemoteInput
{
    public IRemoteInput? Target { get; set; }

    public void Move(double x, double y) => Target?.Move(x, y);

    public void Button(int button, bool down) => Target?.Button(button, down);

    public void Scroll(int steps) => Target?.Scroll(steps);

    public void Key(uint keysym, bool down) => Target?.Key(keysym, down);
}

/// <summary>Kako klijent hoće da dobije boje (poruka SetPixelFormat).</summary>
public readonly record struct VncPixelFormat(int BitsPerPixel, bool BigEndian, bool TrueColor, int RedMax, int GreenMax, int BlueMax, int RedShift, int GreenShift, int BlueShift)
{
    /// <summary>Naš oblik: BGRA u memoriji (plava na najnižem bajtu), 32 bita.</summary>
    public static VncPixelFormat Native { get; } = new(32, false, true, 255, 255, 255, 16, 8, 0);

    public bool IsSupported => TrueColor && BitsPerPixel is 8 or 16 or 32 && RedMax > 0 && GreenMax > 0 && BlueMax > 0;

    public byte[] ToBytes() =>
    [
        (byte)BitsPerPixel, 24, (byte)(BigEndian ? 1 : 0), (byte)(TrueColor ? 1 : 0),
        (byte)(RedMax >> 8), (byte)RedMax, (byte)(GreenMax >> 8), (byte)GreenMax, (byte)(BlueMax >> 8), (byte)BlueMax,
        (byte)RedShift, (byte)GreenShift, (byte)BlueShift, 0, 0, 0,
    ];

    public static VncPixelFormat Parse(ReadOnlySpan<byte> b) =>
        new(b[0], b[2] != 0, b[3] != 0, (b[4] << 8) | b[5], (b[6] << 8) | b[7], (b[8] << 8) | b[9], b[10], b[11], b[12]);

    /// <summary>Prepisuje pravougaonik iz BGRA slike u oblik koji klijent traži.</summary>
    public byte[] Convert(byte[] bgra, int stride, int x, int y, int width, int height)
    {
        var bytes = BitsPerPixel / 8;
        var output = new byte[width * height * bytes];
        if (this == Native)
        {
            for (var row = 0; row < height; row++) Buffer.BlockCopy(bgra, (y + row) * stride + x * 4, output, row * width * 4, width * 4);
            return output;
        }

        var at = 0;
        for (var row = 0; row < height; row++)
        {
            var from = (y + row) * stride + x * 4;
            for (var column = 0; column < width; column++, from += 4)
            {
                var pixel = ((uint)(bgra[from + 2] * RedMax / 255) << RedShift) | ((uint)(bgra[from + 1] * GreenMax / 255) << GreenShift)
                            | ((uint)(bgra[from] * BlueMax / 255) << BlueShift);
                for (var i = 0; i < bytes; i++) output[at++] = (byte)(pixel >> (BigEndian ? 8 * (bytes - 1 - i) : 8 * i));
            }
        }

        return output;
    }
}

/// <summary>
/// Naš VNC server (protokol RFB 3.3–3.8) za udaljeni desktop: šalje sliku ekrana i prima miš i tastaturu.
/// <para>Bezbednost: obavezna lozinka; podrazumevano sluša samo na ovom računaru (pristup kroz SSH tunel), a na mreži
/// tek kad se to izričito uključi; jedan klijent u isto vreme; posle više pogrešnih lozinki prijem se zaključava na
/// minut; svako povezivanje se javlja korisniku. Saobraćaj VNC-a nije šifrovan, zato je SSH tunel preporučen put.</para>
/// </summary>
public sealed class VncServer(Func<Task<ScreenFrame?>> frame, IRemoteInput? input, Func<string?> password, Action<string> notify) : IDisposable
{
    public const int DefaultPort = 5900;
    public const int Tile = 64;
    public const int MaxFailures = 5;

    private readonly object _sync = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _stop;
    private TcpClient? _client;
    private int _failures;
    private DateTime _lockedUntil;

    /// <summary>Koliko se čeka između dve slike (provere stavljaju manje).</summary>
    public TimeSpan FrameInterval { get; set; } = TimeSpan.FromMilliseconds(120);

    /// <summary>Koliko traje zaključavanje posle previše pogrešnih lozinki.</summary>
    public TimeSpan LockTime { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Pauza pre odgovora na pogrešnu lozinku (usporava pogađanje).</summary>
    public TimeSpan FailureDelay { get; set; } = TimeSpan.FromSeconds(1);

    public bool IsRunning => _listener is not null;

    /// <summary>Port na kome server sluša (0 dok ne radi).</summary>
    public int Port { get; private set; }

    /// <summary>Adresa povezanog klijenta; null kad niko nije povezan.</summary>
    public string? ClientAddress { get; private set; }

    /// <summary>Klijent se povezao ili otišao.</summary>
    public event Action? Changed;

    /// <param name="lan">False: samo sa ovog računara (SSH tunel). True: sa cele mreže.</param>
    public void Start(bool lan, int port = DefaultPort)
    {
        Stop();
        var listener = new TcpListener(lan ? IPAddress.Any : IPAddress.Loopback, port);
        listener.Start(2);
        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _ = Task.Run(() => AcceptAsync(listener, token));
    }

    public void Stop()
    {
        _stop?.Cancel();
        _stop = null;
        try
        {
            _listener?.Stop();
        }
        catch (SocketException)
        {
        }

        _listener = null;
        Port = 0;
        lock (_sync) _client?.Close();
    }

    public void Dispose() => Stop();

    private async Task AcceptAsync(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop);
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => Serve(client, stop), CancellationToken.None);
        }
    }

    private void Serve(TcpClient client, CancellationToken stop)
    {
        var address = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "nepoznato";
        var owner = false;
        try
        {
            client.NoDelay = true;
            client.ReceiveTimeout = 10000;   // rukovanje ne sme da visi
            client.SendTimeout = 20000;
            var stream = client.GetStream();
            if (!Handshake(stream, address)) return;

            lock (_sync)
            {
                if (_client is not null) return;   // jedan klijent u isto vreme

                _client = client;
                owner = true;
            }

            ClientAddress = address;
            notify($"Udaljeni desktop: povezan je {address}.");
            Changed?.Invoke();
            client.ReceiveTimeout = 0;
            Session(stream, stop);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidDataException)
        {
        }
        finally
        {
            client.Close();
            if (owner)
            {
                lock (_sync) _client = null;
                ClientAddress = null;
                notify($"Udaljeni desktop: {address} više nije povezan.");
                Changed?.Invoke();
            }
        }
    }

    // verzija, lozinka (izazov i odgovor), pa veličina i oblik slike; false kad klijent nije primljen
    private bool Handshake(NetworkStream stream, string address)
    {
        stream.Write("RFB 003.008\n"u8);
        var version = Encoding.ASCII.GetString(ReadExact(stream, 12));
        if (!version.StartsWith("RFB 003.", StringComparison.Ordinal) || !int.TryParse(version.AsSpan(8, 3), out var minor)) return false;

        var old = minor < 7;
        var secret = password();
        bool locked;
        lock (_sync) locked = DateTime.UtcNow < _lockedUntil;
        if (locked || string.IsNullOrEmpty(secret))
        {
            Refuse(stream, old, locked ? "Previše pogrešnih lozinki. Pokušaj za minut." : "Lozinka nije podešena.");
            return false;
        }

        if (old) stream.Write([0, 0, 0, 2]);
        else
        {
            stream.Write([1, 2]);   // jedna vrsta provere: VNC lozinka
            if (ReadExact(stream, 1)[0] != 2) return false;
        }

        var challenge = RandomNumberGenerator.GetBytes(16);
        stream.Write(challenge);
        var answer = ReadExact(stream, 16);
        if (!CryptographicOperations.FixedTimeEquals(answer, VncDes.Response(secret, challenge)))
        {
            bool nowLocked;
            lock (_sync)
            {
                nowLocked = ++_failures >= MaxFailures;
                if (nowLocked)
                {
                    _failures = 0;
                    _lockedUntil = DateTime.UtcNow + LockTime;
                }
            }

            Thread.Sleep(FailureDelay);
            notify(nowLocked ? $"Udaljeni desktop: previše pogrešnih lozinki sa {address}; prijem je zaključan na minut."
                : $"Udaljeni desktop: pogrešna lozinka sa {address}.");
            stream.Write([0, 0, 0, 1]);
            if (minor >= 8) WriteText(stream, "Pogrešna lozinka.");
            return false;
        }

        lock (_sync) _failures = 0;
        stream.Write([0, 0, 0, 0]);
        ReadExact(stream, 1);   // ClientInit: da li deli vezu sa drugima (ovde je uvek jedan klijent)
        return true;
    }

    private static void Refuse(NetworkStream stream, bool old, string reason)
    {
        stream.Write(old ? [0, 0, 0, 0] : [0]);
        WriteText(stream, reason);
    }

    private void Session(NetworkStream stream, CancellationToken stop)
    {
        var first = frame().GetAwaiter().GetResult() ?? throw new InvalidDataException("nema slike");
        var (width, height) = (first.Width, first.Height);
        var init = new byte[20];   // širina, visina, oblik boja; ime ide posebno
        BinaryPrimitives.WriteUInt16BigEndian(init, (ushort)width);
        BinaryPrimitives.WriteUInt16BigEndian(init.AsSpan(2), (ushort)height);
        VncPixelFormat.Native.ToBytes().CopyTo(init, 4);
        stream.Write(init);
        WriteText(stream, "CloudAndBear");

        var state = new ClientState();
        using var closed = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var reader = new Thread(() =>
        {
            try
            {
                Read(stream, state, width, height);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidDataException)
            {
            }
            finally
            {
                try
                {
                    closed.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // veza je već ugašena sa druge strane
                }
            }
        }) { IsBackground = true, Name = "vnc-read" };
        reader.Start();

        byte[]? sent = null;
        var current = first;
        while (!closed.IsCancellationRequested)
        {
            bool wanted, full;
            VncPixelFormat format;
            lock (state)
            {
                (wanted, full, format) = (state.Wanted, state.Full, state.Format);
            }

            if (wanted)
            {
                if (current.Width != width || current.Height != height) return;   // promenjena veličina ekrana: klijent se povezuje iznova

                var rects = full || sent is null ? [(0, 0, width, height)] : ChangedParts(sent, current.Pixels, width, height);
                if (rects.Count > 0)
                {
                    lock (state)
                    {
                        state.Wanted = false;
                        state.Full = false;
                    }

                    Send(stream, current.Pixels, width, rects, format);
                    sent = current.Pixels;
                }
            }

            closed.Token.WaitHandle.WaitOne(FrameInterval);
            if (closed.IsCancellationRequested) return;

            current = frame().GetAwaiter().GetResult() ?? current;
        }
    }

    private sealed class ClientState
    {
        public bool Wanted;
        public bool Full;
        public VncPixelFormat Format = VncPixelFormat.Native;
        public int Buttons;
    }

    // poruke klijenta: oblik boja, kodiranja, zahtev za sliku, taster, miš, međuspremnik
    private void Read(NetworkStream stream, ClientState state, int width, int height)
    {
        while (true)
        {
            switch (ReadExact(stream, 1)[0])
            {
                case 0:
                    var format = VncPixelFormat.Parse(ReadExact(stream, 19).AsSpan(3));
                    if (!format.IsSupported) throw new InvalidDataException("oblik boja nije podržan");
                    lock (state)
                    {
                        state.Format = format;
                        state.Full = true;
                    }

                    break;
                case 2:
                    var count = BinaryPrimitives.ReadUInt16BigEndian(ReadExact(stream, 3).AsSpan(1));
                    ReadExact(stream, count * 4);   // šaljemo samo sirovu sliku, koju svaki klijent mora da zna
                    break;
                case 3:
                    var request = ReadExact(stream, 9);
                    lock (state)
                    {
                        state.Wanted = true;
                        if (request[0] == 0) state.Full = true;
                    }

                    break;
                case 4:
                    var key = ReadExact(stream, 7);
                    input?.Key(BinaryPrimitives.ReadUInt32BigEndian(key.AsSpan(3)), key[0] != 0);
                    break;
                case 5:
                    var pointer = ReadExact(stream, 5);
                    var x = BinaryPrimitives.ReadUInt16BigEndian(pointer.AsSpan(1));
                    var y = BinaryPrimitives.ReadUInt16BigEndian(pointer.AsSpan(3));
                    Pointer(state, pointer[0], (x + 0.5) / width, (y + 0.5) / height);
                    break;
                case 6:
                    var length = BinaryPrimitives.ReadUInt32BigEndian(ReadExact(stream, 7).AsSpan(3));
                    if (length > 1 << 20) throw new InvalidDataException("predug tekst");
                    ReadExact(stream, (int)length);   // međuspremnik klijenta se ne preuzima
                    break;
                default:
                    throw new InvalidDataException("nepoznata poruka");
            }
        }
    }

    private void Pointer(ClientState state, int mask, double x, double y)
    {
        if (input is null) return;

        input.Move(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
        var changed = mask ^ state.Buttons;
        state.Buttons = mask;
        for (var button = 0; button < 3; button++)
            if ((changed & (1 << button)) != 0) input.Button(button, (mask & (1 << button)) != 0);
        // točkić stiže kao dugmad 4 (gore) i 5 (dole): računa se pritisak
        if ((changed & 8) != 0 && (mask & 8) != 0) input.Scroll(1);
        if ((changed & 16) != 0 && (mask & 16) != 0) input.Scroll(-1);
    }

    /// <summary>Delovi slike koji su se promenili: pločice od 64 tačke, susedne u redu spojene u jedan pravougaonik.</summary>
    public static List<(int X, int Y, int Width, int Height)> ChangedParts(byte[] before, byte[] after, int width, int height)
    {
        var rects = new List<(int, int, int, int)>();
        if (before.Length != after.Length) return [(0, 0, width, height)];

        var stride = width * 4;
        for (var y = 0; y < height; y += Tile)
        {
            var rows = Math.Min(Tile, height - y);
            var start = -1;
            for (var x = 0; x < width + Tile; x += Tile)   // jedan korak preko ivice zatvara niz koji do nje stiže
            {
                var differs = false;
                if (x < width)
                {
                    var bytes = Math.Min(Tile, width - x) * 4;
                    for (var row = 0; row < rows && !differs; row++)
                    {
                        var at = (y + row) * stride + x * 4;
                        differs = !before.AsSpan(at, bytes).SequenceEqual(after.AsSpan(at, bytes));
                    }
                }

                if (differs && start < 0) start = x;
                if (!differs && start >= 0)
                {
                    rects.Add((start, y, Math.Min(x, width) - start, rows));
                    start = -1;
                }
            }
        }

        return rects;
    }

    private static void Send(NetworkStream stream, byte[] pixels, int width, List<(int X, int Y, int Width, int Height)> rects, VncPixelFormat format)
    {
        var header = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)rects.Count);
        stream.Write(header);
        var rect = new byte[12];   // x, y, širina, visina, kodiranje 0 (sirova slika)
        foreach (var (x, y, w, h) in rects)
        {
            BinaryPrimitives.WriteUInt16BigEndian(rect, (ushort)x);
            BinaryPrimitives.WriteUInt16BigEndian(rect.AsSpan(2), (ushort)y);
            BinaryPrimitives.WriteUInt16BigEndian(rect.AsSpan(4), (ushort)w);
            BinaryPrimitives.WriteUInt16BigEndian(rect.AsSpan(6), (ushort)h);
            stream.Write(rect);
            stream.Write(format.Convert(pixels, width * 4, x, y, w, h));
        }

        stream.Flush();
    }

    private static void WriteText(NetworkStream stream, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)bytes.Length);
        stream.Write(length);
        stream.Write(bytes);
    }

    private static byte[] ReadExact(NetworkStream stream, int count)
    {
        var buffer = new byte[count];
        stream.ReadExactly(buffer);
        return buffer;
    }
}
