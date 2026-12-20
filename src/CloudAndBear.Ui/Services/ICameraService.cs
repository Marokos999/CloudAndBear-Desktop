namespace CloudAndBear.Ui.Services;

/// <summary>Kamera za izbor: uređaj (<c>/dev/video0</c>) i ime koje daje drajver.</summary>
public sealed record CameraInfo(string Device, string Name);

/// <summary>Veličina slike koju kamera daje.</summary>
public readonly record struct CameraSize(int Width, int Height)
{
    public override string ToString() => $"{Width} × {Height}";
}

/// <summary>
/// Podešavanje slike na samoj kameri (svetlina, kontrast, automatska ekspozicija...). <see cref="IsToggle"/>: prekidač,
/// vrednosti 0 i 1.
/// </summary>
public sealed record CameraControl(uint Id, string Name, int Minimum, int Maximum, int Step, int Default, int Value, bool IsToggle);

/// <summary>Slika sa kamere: pikseli B, G, R, A odozgo nadole, red dug <c>Width * 4</c>.</summary>
public sealed record CameraFrame(int Width, int Height, byte[] Pixels);

/// <summary>
/// Otvorena kamera: dok traje, slike stižu na <see cref="Frame"/> (sa niti kamere). Kameru u jednom trenutku čita jedan
/// program, pa se zatvara čim prozor ode, da je dobiju pregledač i drugi programi.
/// </summary>
public interface ICameraSession : IDisposable
{
    CameraSize Size { get; }

    event Action<CameraFrame>? Frame;

    /// <summary>Čitanje je stalo (kamera izvučena); tekst je razlog.</summary>
    event Action<string>? Stopped;

    IReadOnlyList<CameraControl> Controls();

    /// <summary>Postavlja podešavanje; false kad ga kamera odbije.</summary>
    bool Set(uint id, int value);
}

/// <summary>Kamere računara (V4L2 na uređaju, <see cref="FakeCameraService"/> u pregledu na PC-u).</summary>
public interface ICameraService
{
    IReadOnlyList<CameraInfo> List();

    /// <summary>Veličine koje kamera nudi, od najveće.</summary>
    IReadOnlyList<CameraSize> Sizes(string device);

    /// <summary>Otvara kameru; null uz razlog kad ne može (zauzeta, bez dozvole).</summary>
    ICameraSession? Open(string device, CameraSize? size, out string problem);
}

/// <summary>Izmišljena kamera za pregled na PC-u i provere: slika u bojama koja se menja.</summary>
public sealed class FakeCameraService : ICameraService
{
    public List<CameraInfo> Cameras { get; } = [new("/dev/video0", "Probna kamera")];

    /// <summary>Test može da glumi kameru koju već koristi drugi program.</summary>
    public string? Busy { get; set; }

    public List<FakeSession> Sessions { get; } = [];

    public IReadOnlyList<CameraInfo> List() => Cameras.ToList();

    public IReadOnlyList<CameraSize> Sizes(string device) => [new(640, 480), new(320, 240)];

    public ICameraSession? Open(string device, CameraSize? size, out string problem)
    {
        problem = Busy ?? "";
        if (Busy is not null || Cameras.All(c => c.Device != device)) return null;

        var session = new FakeSession(device, size ?? new CameraSize(640, 480));
        Sessions.Add(session);
        return session;
    }

    public sealed class FakeSession(string device, CameraSize size) : ICameraSession
    {
        private readonly Dictionary<uint, int> _values = new() { [1] = 0, [2] = 32, [3] = 1 };
        private int _frames;

        public string Device { get; } = device;

        public CameraSize Size { get; } = size;

        public bool IsDisposed { get; private set; }

        /// <summary>Pikseli poslednje poslate slike.</summary>
        public byte[]? LastSent { get; private set; }

        public event Action<CameraFrame>? Frame;

        public event Action<string>? Stopped;

        public IReadOnlyList<CameraControl> Controls() =>
        [
            new(1, "Svetlina", -64, 64, 1, 0, _values[1], false),
            new(2, "Kontrast", 0, 64, 1, 32, _values[2], false),
            new(3, "Automatska ekspozicija", 0, 1, 1, 1, _values[3], true),
        ];

        public bool Set(uint id, int value)
        {
            if (!_values.ContainsKey(id)) return false;

            _values[id] = value;
            return true;
        }

        /// <summary>Šalje jednu sliku: prelaz boja, a prvi piksel nosi redni broj slike.</summary>
        public void Send()
        {
            var pixels = new byte[Size.Width * Size.Height * 4];
            for (var y = 0; y < Size.Height; y++)
            for (var x = 0; x < Size.Width; x++)
            {
                var at = (y * Size.Width + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) =
                    ((byte)(x * 255 / Size.Width), (byte)(y * 255 / Size.Height), (byte)(_frames * 40), 255);
            }

            _frames++;
            LastSent = pixels;
            Frame?.Invoke(new CameraFrame(Size.Width, Size.Height, pixels));
        }

        public void Unplug() => Stopped?.Invoke("kamera je isključena");

        public void Dispose() => IsDisposed = true;
    }
}
