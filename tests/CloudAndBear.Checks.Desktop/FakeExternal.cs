using CloudAndBear.Ui.Services;

/// <summary>Lažni prozor spoljnog programa: beleži šta mu desktop šalje.</summary>
public sealed class FakeClient : IClientWindow
{
    private readonly List<SurfaceLayer> _layers = [];

    public FakeClient(string title, int width, int height, uint color)
    {
        Title = title;
        Draw(width, height, color);
    }

    public List<string> Log { get; } = [];
    public string Title { get; set; }
    public string AppId => "fake";
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsClosed { get; private set; }
    public event Action? Changed;
    public event Action? Closed;

    private static SurfaceImage Image(int width, int height, uint color)
    {
        var image = new SurfaceImage(width, height, width * 4, opaque: true) { Version = 1 };
        for (var i = 0; i < image.Pixels.Length; i += 4) BitConverter.TryWriteBytes(image.Pixels.AsSpan(i), color);
        return image;
    }

    /// <summary>Nova glavna slika (jedna boja).</summary>
    public void Draw(int width, int height, uint color)
    {
        (Width, Height) = (width, height);
        _layers.Clear();
        _layers.Add(new SurfaceLayer(Image(width, height, color), 0, 0));
        Changed?.Invoke();
    }

    /// <summary>Menja boju iste slike (kao novi bafer iste veličine).</summary>
    public void Repaint(uint color)
    {
        var image = _layers[0].Image;
        for (var i = 0; i < image.Pixels.Length; i += 4) BitConverter.TryWriteBytes(image.Pixels.AsSpan(i), color);
        image.Version++;
        Changed?.Invoke();
    }

    public void Add(int x, int y, int width, int height, uint color)
    {
        _layers.Add(new SurfaceLayer(Image(width, height, color), x, y));
        Changed?.Invoke();
    }

    public void Rename(string title)
    {
        Title = title;
        Changed?.Invoke();
    }

    /// <summary>Program je zatvorio prozor.</summary>
    public void Exit()
    {
        IsClosed = true;
        Closed?.Invoke();
    }

    public int Count(string entry) => Log.Count(l => l == entry);

    public void Read(Action<IReadOnlyList<SurfaceLayer>> reader) => reader(_layers);
    public void Shown() => Log.Add("shown");
    public void Resize(int width, int height) => Log.Add($"resize {width}x{height}");
    public void Focus(bool focused) => Log.Add($"focus {focused}");
    public void Close() => Log.Add("close");
    public void Kill() => Log.Add("kill");
    public void PointerMove(double x, double y) => Log.Add($"move {Math.Round(x)},{Math.Round(y)}");
    public void PointerLeave() => Log.Add("leave");
    public void PointerButton(uint button, bool pressed) => Log.Add($"button {button} {pressed}");
    public void PointerScroll(double horizontal, double vertical) => Log.Add($"scroll {horizontal} {vertical}");
    public void Key(uint code, bool pressed) => Log.Add($"key {code} {pressed}");
}

public sealed class FakeApps : IExternalApps
{
    public IReadOnlyList<ExternalProgram> Programs { get; } = [new("Foot (proba)", "/usr/bin/foot")];
    public List<string> Launched { get; } = [];
    public string? Error { get; set; }
    public (int W, int H) Screen { get; private set; }
    public event Action<IClientWindow>? Opened;

    public void Open(IClientWindow window) => Opened?.Invoke(window);

    public string? Launch(ExternalProgram program)
    {
        Launched.Add(program.Command);
        return Error;
    }

    public void SetScreenSize(int width, int height) => Screen = (width, height);
}
