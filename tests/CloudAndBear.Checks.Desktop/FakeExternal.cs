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
    public string AppId { get; set; } = "fake";
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsClosed { get; private set; }
    public ClientCursor Cursor { get; private set; }
    public event Action? Changed;
    public event Action? Closed;
    public event Action? CursorChanged;
    public event Action<WindowRequest>? Requested;

    public static SurfaceImage Image(int width, int height, uint color)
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

    /// <summary>Sloj po želji (isečak, druga veličina).</summary>
    public void Add(SurfaceLayer layer)
    {
        _layers.Add(layer);
        Changed?.Invoke();
    }

    public void OpenMenu(int x, int y, int width, int height, uint color)
    {
        _layers.Add(new SurfaceLayer(Image(width, height, color), x, y, Popup: true));
        Changed?.Invoke();
    }

    public void CloseMenus()
    {
        _layers.RemoveAll(l => l.Popup);
        Changed?.Invoke();
    }

    public void SetCursor(ClientCursor cursor)
    {
        Cursor = cursor;
        CursorChanged?.Invoke();
    }

    public void Ask(WindowRequest request) => Requested?.Invoke(request);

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
    public void Place(int x, int y) => Log.Add($"place {x},{y}");
    public void SetMaximized(bool maximized) => Log.Add($"maximized {maximized}");
    public bool WantsFullscreen { get; set; }
    public void SetFullscreen(bool fullscreen, int width, int height) => Log.Add($"fullscreen {fullscreen} {width}x{height}");
    public void Focus(bool focused) => Log.Add($"focus {focused}");
    public void DismissPopups() => Log.Add("dismiss");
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
    private List<ExternalProgram> _programs = [new("Foot (proba)", ["/usr/bin/foot"])];

    public IReadOnlyList<ExternalProgram> Programs => _programs.ToList();
    public List<string> Launched { get; } = [];
    public List<string> Clipboard { get; } = [];
    public string? Error { get; set; }
    public bool InhibitsIdle { get; set; }
    public (int W, int H) Screen => Screens is [var main, ..] ? (main.Width, main.Height) : default;
    public IReadOnlyList<ScreenArea> Screens { get; private set; } = [];
    public event Action<IClientWindow>? Opened;
    public event Action<string>? Copied;

    public void Install(params ExternalProgram[] programs) => _programs = [.. _programs, .. programs];

    public void Open(IClientWindow window) => Opened?.Invoke(window);

    public void CopyFromProgram(string text) => Copied?.Invoke(text);

    public event Action<byte[]>? CopiedImage;

    /// <summary>Program je kopirao sliku.</summary>
    public void CopyImageFromProgram(byte[] png) => CopiedImage?.Invoke(png);

    /// <summary>Neki program upravo prevlači sadržaj.</summary>
    public bool IsDragging { get; set; }

    /// <summary>Prevlačenja fajlova koja je desktop započeo, i kako su završena (true: spušteno).</summary>
    public List<IReadOnlyList<string>> FileDrags { get; } = [];

    public List<bool> DragEnds { get; } = [];

    public void BeginFileDrag(IReadOnlyList<string> paths, Action<bool>? done = null)
    {
        FileDrags.Add(paths);
        IsDragging = true;
    }

    public void EndDrag(bool drop)
    {
        DragEnds.Add(drop);
        IsDragging = false;
    }

    /// <summary>Program koji prevlači nudi fajlove (spisak adresa).</summary>
    public bool DragHasFiles { get; set; }

    /// <summary>Kada je desktop javio da je pokazivač nad našim prozorom koji prima fajlove (true) ili da ga je napustio.</summary>
    public List<bool> OverDesktop { get; } = [];

    public void DragOverDesktop(bool over) => OverDesktop.Add(over);

    /// <summary>Fajlovi koje program šalje kad ih desktop preuzme, i da li traži premeštanje.</summary>
    public IReadOnlyList<string> DropPaths { get; set; } = [];

    public bool DropMoves { get; set; }

    /// <summary>Koliko puta je desktop preuzeo fajlove.</summary>
    public int Drops { get; private set; }

    public void DropOnDesktop(Action<IReadOnlyList<string>, bool> done)
    {
        Drops++;
        IsDragging = false;
        DragHasFiles = false;
        done(DropPaths, DropMoves);
    }

    public void SetClipboard(string text) => Clipboard.Add(text);

    public List<byte[]> ClipboardImages { get; } = [];

    public void SetClipboardImage(byte[] png) => ClipboardImages.Add(png);

    public string? Launch(ExternalProgram program)
    {
        Launched.Add(string.Join(" ", program.Command));
        return Error;
    }

    public void SetScreens(IReadOnlyList<ScreenArea> screens) => Screens = screens.ToList();

    /// <summary>Programi po <c>app_id</c>.</summary>
    public Dictionary<string, WindowProgram> Known { get; } = [];

    public WindowProgram Identify(string appId) => Known.GetValueOrDefault(appId) ?? new WindowProgram(appId);

    public event Action<string>? OpenRequested;

    /// <summary>Kao xdg-open koji traži da desktop otvori putanju.</summary>
    public void AskToOpen(string path) => OpenRequested?.Invoke(path);

    /// <summary>Program za vrste koje desktop ne otvara (null: nema ga).</summary>
    public ExternalProgram? Handler { get; set; }

    public List<string> HandlerAsked { get; } = [];

    /// <summary>Podrazumevani pregledač (ime .desktop fajla); null = nije izabran.</summary>
    public string? Browser { get; set; }

    public Task<string?> DefaultBrowserAsync() => Task.FromResult(Browser);

    public Task<(ExternalProgram? Program, string? Problem)> FindHandlerAsync(string path)
    {
        HandlerAsked.Add(path);
        return Task.FromResult<(ExternalProgram?, string?)>(Handler is { } program
            ? (program with { Command = [.. program.Command, path] }, null)
            : (null, "Nema instaliranog programa za ovu vrstu fajla (application/pdf)."));
    }
}

/// <summary>Snimci ekrana programa za provere: vraća zadatu sliku i beleži šta je traženo.</summary>
public sealed class FakeScreenshots : IAppScreenshots
{
    public string? Path { get; set; }

    public List<string> Asked { get; } = [];

    public Task<string?> GetAsync(string url)
    {
        Asked.Add(url);
        return Task.FromResult(Path);
    }
}

/// <summary>Lažna mreža za provere: zadate strane i fajlovi po adresi, sve ostalo je 404; beleži šta je traženo.</summary>
public sealed class FakeWeb : System.Net.Http.HttpMessageHandler
{
    public Dictionary<string, string> Pages { get; } = [];

    public Dictionary<string, byte[]> Files { get; } = [];

    public List<string> Asked { get; } = [];

    protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancel)
    {
        var url = request.RequestUri!.AbsoluteUri;
        Asked.Add(url);
        var response = Pages.TryGetValue(url, out var page) ? new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(page) }
            : Files.TryGetValue(url, out var bytes) ? new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.ByteArrayContent(bytes) }
            : new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        return Task.FromResult(response);
    }
}
