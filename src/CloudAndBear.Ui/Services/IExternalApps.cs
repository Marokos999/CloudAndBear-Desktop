namespace CloudAndBear.Ui.Services;

/// <summary>Program koji sam crta svoj prozor (Wayland), a desktop zna da ga pokrene.</summary>
public sealed record ExternalProgram(string Name, string Command);

/// <summary>
/// Slika jednog dela prozora: pikseli u redosledu B, G, R, A (Wayland ARGB8888 i XRGB8888), red dug <see cref="Stride"/>
/// bajtova. <see cref="Opaque"/>: četvrti bajt se ne gleda.
/// </summary>
public sealed class SurfaceImage
{
    public SurfaceImage(int width, int height, int stride, bool opaque)
    {
        Width = width;
        Height = height;
        Stride = stride;
        Opaque = opaque;
        Pixels = new byte[stride * height];
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public bool Opaque { get; }
    public byte[] Pixels { get; }

    /// <summary>Raste sa svakim novim sadržajem.</summary>
    public long Version { get; set; }
}

/// <summary>Sloj prozora (glavna površina ili potpovršina) i njegov položaj od gornjeg levog ugla prozora.</summary>
public readonly record struct SurfaceLayer(SurfaceImage Image, int X, int Y);

/// <summary>
/// Prozor spoljnog programa. Radnje se smeju zvati sa UI niti (izvršava ih kompozitor), a događaji stižu sa njegove niti.
/// </summary>
public interface IClientWindow
{
    string Title { get; }
    string AppId { get; }

    /// <summary>Veličina prozora koju je program nacrtao.</summary>
    int Width { get; }

    int Height { get; }

    bool IsClosed { get; }

    /// <summary>Čita trenutne slojeve, od donjeg ka gornjem. Pikseli važe samo dok traje poziv.</summary>
    void Read(Action<IReadOnlyList<SurfaceLayer>> reader);

    /// <summary>Nova slika, veličina ili naslov.</summary>
    event Action? Changed;

    event Action? Closed;

    /// <summary>Poslednja slika je prikazana: program sme da nacrta sledeću.</summary>
    void Shown();

    /// <summary>Traži od programa da prozor nacrta u ovoj veličini.</summary>
    void Resize(int width, int height);

    /// <summary>Tastatura je (ili više nije) na ovom prozoru.</summary>
    void Focus(bool focused);

    /// <summary>Učtivo zatvaranje: program može da pita za nesačuvan rad.</summary>
    void Close();

    /// <summary>Prekida vezu sa programom koji ne odgovara.</summary>
    void Kill();

    void PointerMove(double x, double y);

    void PointerLeave();

    /// <param name="button">Linux kod dugmeta (levo 0x110, desno 0x111, srednje 0x112).</param>
    void PointerButton(uint button, bool pressed);

    /// <summary>Točkić, u podeocima; pozitivno je nadole i udesno.</summary>
    void PointerScroll(double horizontal, double vertical);

    /// <param name="code">Linux (evdev) kod tastera; raspored tastature primenjuje sam program.</param>
    void Key(uint code, bool pressed);
}

/// <summary>Spoljni programi na desktopu.</summary>
public interface IExternalApps
{
    /// <summary>Programi ponuđeni u pokretaču.</summary>
    IReadOnlyList<ExternalProgram> Programs { get; }

    /// <summary>Program je otvorio prozor (događaj stiže sa niti kompozitora).</summary>
    event Action<IClientWindow>? Opened;

    /// <summary>Pokreće program; vraća poruku kad ne uspe.</summary>
    string? Launch(ExternalProgram program);

    /// <summary>Veličina radne površine, koju programi vide kao ekran.</summary>
    void SetScreenSize(int width, int height);
}

/// <summary>Bez spoljnih programa (pregled na PC-u, i uređaj bez Wayland servera).</summary>
public sealed class NoExternalApps : IExternalApps
{
    public IReadOnlyList<ExternalProgram> Programs => [];

    public event Action<IClientWindow>? Opened
    {
        add { }
        remove { }
    }

    public string? Launch(ExternalProgram program) => "Spoljni programi ovde ne rade.";

    public void SetScreenSize(int width, int height)
    {
    }
}
