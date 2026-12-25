namespace CloudAndBear.Ui.Services;

/// <summary>Instaliran program za pokretač (iz <c>.desktop</c> fajla).</summary>
/// <param name="Command">Program i argumenti.</param>
/// <param name="Terminal">Program za terminal (pokreće se u našem Terminalu).</param>
/// <param name="Icon">PNG slika ikone, ako postoji.</param>
/// <param name="Id">Ime <c>.desktop</c> fajla bez nastavka (po njemu se kači na traku i spaja sa svojim prozorima).</param>
/// <param name="Categories">Kategorije iz <c>.desktop</c> fajla (<c>Development</c>, <c>Network</c>...), za grupe u pokretaču.</param>
public sealed record ExternalProgram(string Name, IReadOnlyList<string> Command, bool Terminal = false, string? Icon = null, string? Id = null,
    IReadOnlyList<string>? Categories = null)
{
    public bool Equals(ExternalProgram? other) =>
        other is not null && Name == other.Name && Terminal == other.Terminal && Icon == other.Icon && Id == other.Id
        && Command.SequenceEqual(other.Command);

    public override int GetHashCode() => HashCode.Combine(Name, Terminal, Icon, Id, Command.Count);
}

/// <summary>Program kome pripada prozor (za traku).</summary>
/// <param name="Id">Ime njegovog <c>.desktop</c> fajla; ako ga nema, <c>app_id</c> prozora.</param>
/// <param name="Name">Naziv programa, ako je poznat.</param>
/// <param name="Icon">PNG ikona, ako postoji.</param>
public sealed record WindowProgram(string Id, string? Name = null, string? Icon = null);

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

    /// <summary>Slika na grafičkoj kartici: <see cref="Pixels"/> je tada prazan, a crta se <see cref="Gpu"/>.</summary>
    public SurfaceImage(GpuBuffer gpu)
    {
        Width = gpu.Width;
        Height = gpu.Height;
        Stride = (int)gpu.Stride;
        Opaque = gpu.Opaque;
        Pixels = [];
        Gpu = gpu;
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public bool Opaque { get; }
    public byte[] Pixels { get; }
    public GpuBuffer? Gpu { get; }

    /// <summary>Raste sa svakim novim sadržajem.</summary>
    public long Version { get; set; }
}

/// <summary>Deo slike u tačkama bafera.</summary>
public readonly record struct SourceArea(double X, double Y, double Width, double Height);

/// <summary>
/// Sloj prozora (glavna površina, potpovršina ili meni): slika, položaj od gornjeg levog ugla prozora i veličina na
/// ekranu. Meniji (<see cref="Popup"/>) smeju da izađu iz prozora.
/// </summary>
public readonly record struct SurfaceLayer(SurfaceImage Image, int X, int Y, bool Popup = false)
{
    public int Width { get; init; } = Image.Width;

    public int Height { get; init; } = Image.Height;

    public SourceArea Source { get; init; } = new(0, 0, Image.Width, Image.Height);
}

/// <summary>
/// Ekran kako ga vide spoljni programi: njegova radna površina u koordinatama desktopa. <paramref name="Scale"/> je
/// razmera desktopa (1 = 100 %): programi crtaju sliku većom za ceo broj (<c>wl_output.scale</c>), pa je oštra.
/// </summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height, double Scale = 1);

/// <summary>Kako program želi da izgleda kursor nad njegovim prozorom.</summary>
public enum CursorKind { Default, Hidden, Image }

/// <summary>Kursor programa; slika se ne menja posle predaje. <paramref name="Scale"/>: slika je toliko puta veća od kursora.</summary>
public readonly record struct ClientCursor(CursorKind Kind, SurfaceImage? Image = null, int HotspotX = 0, int HotspotY = 0, int Scale = 1);

/// <summary>
/// Šta program traži od svog prozora (dugmad i traka koju sam crta; <see cref="Activate"/> da dođe napred, na primer
/// kad pokrenut pregledač dobije nov link).
/// </summary>
public enum WindowRequest { Maximize, Restore, Minimize, Move, Activate, Fullscreen, ExitFullscreen }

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

    /// <summary>Kursor koji program traži dok je miš nad prozorom.</summary>
    ClientCursor Cursor { get; }

    /// <summary>Čita trenutne slojeve, od donjeg ka gornjem. Pikseli važe samo dok traje poziv.</summary>
    void Read(Action<IReadOnlyList<SurfaceLayer>> reader);

    /// <summary>Nova slika, veličina, naslov ili meni.</summary>
    event Action? Changed;

    event Action? Closed;

    event Action? CursorChanged;

    event Action<WindowRequest>? Requested;

    /// <summary>Poslednja slika je prikazana: program sme da nacrta sledeću.</summary>
    void Shown();

    /// <summary>Traži od programa da prozor nacrta u ovoj veličini.</summary>
    void Resize(int width, int height);

    /// <summary>Gde je sadržaj prozora na ekranu: da meniji ostanu na njemu.</summary>
    void Place(int x, int y);

    void SetMaximized(bool maximized);

    /// <summary>Program je tražio ceo ekran (i pre prve slike).</summary>
    bool WantsFullscreen { get; }

    /// <summary>
    /// Javlja programu da je (ili više nije) preko celog ekrana i koliki mu je sadržaj tada: oboje mora u istoj poruci.
    /// </summary>
    void SetFullscreen(bool fullscreen, int width, int height);

    /// <summary>Tastatura je (ili više nije) na ovom prozoru.</summary>
    void Focus(bool focused);

    /// <summary>Zatvara otvorene menije (klik van programa).</summary>
    void DismissPopups();

    /// <summary>Učtivo zatvaranje: program može da pita za nesačuvan rad.</summary>
    void Close();

    /// <summary>Prekida vezu sa programom koji ne odgovara.</summary>
    void Kill();

    void PointerMove(double x, double y);

    void PointerLeave();

    /// <param name="button">Linux kod dugmeta (levo 0x110, desno 0x111, srednje 0x112).</param>
    void PointerButton(uint button, bool pressed);

    /// <summary>Točkić ili dva prsta, u podeocima; pozitivno je nadole i udesno.</summary>
    void PointerScroll(double horizontal, double vertical);

    /// <param name="code">Linux (evdev) kod tastera; raspored tastature primenjuje sam program.</param>
    void Key(uint code, bool pressed);
}

/// <summary>Spoljni programi na desktopu.</summary>
public interface IExternalApps
{
    /// <summary>Instalirani programi za pokretač (spisak se može promeniti posle instalacije).</summary>
    IReadOnlyList<ExternalProgram> Programs { get; }

    /// <summary>Program je otvorio prozor (događaj stiže sa niti kompozitora).</summary>
    event Action<IClientWindow>? Opened;

    /// <summary>Program je kopirao tekst u međuspremnik (sa niti kompozitora).</summary>
    event Action<string>? Copied;

    /// <summary>Program je kopirao sliku (PNG, sa niti kompozitora).</summary>
    event Action<byte[]>? CopiedImage
    {
        add { }
        remove { }
    }

    /// <summary>Neki program upravo prevlači sadržaj (drag and drop): miš tada ide prozoru ispod pokazivača, ne onom u kom je pritisnut.</summary>
    bool IsDragging => false;

    /// <summary>
    /// Desktop počinje prevlačenje fajlova (iz Fajlova) ka programima: prozor ispod pokazivača ih dobija kao spisak adresa.
    /// <paramref name="done"/> javlja da li je program preuzeo fajlove (sa niti kompozitora).
    /// </summary>
    void BeginFileDrag(IReadOnlyList<string> paths, Action<bool>? done = null)
    {
    }

    /// <summary>Kraj prevlačenja koje je počeo desktop: spuštanje na prozor ispod pokazivača, ili prekid.</summary>
    void EndDrag(bool drop)
    {
    }

    /// <summary>Program upravo prevlači fajlove (spisak adresa): naš prozor Fajlovi tada nudi da ih primi.</summary>
    bool DragHasFiles => false;

    /// <summary>
    /// Pokazivač sa fajlovima koje program prevlači došao je nad naš prozor koji ih prima (ili ga je napustio): program
    /// tako saznaje da li će fajlovi biti primljeni.
    /// </summary>
    void DragOverDesktop(bool over)
    {
    }

    /// <summary>
    /// Dugme je pušteno nad našim prozorom: desktop preuzima fajlove od programa. <paramref name="done"/> dobija putanje
    /// (prazno kad ništa nije stiglo) i da li program traži premeštanje umesto kopiranja; stiže sa niti kompozitora.
    /// </summary>
    void DropOnDesktop(Action<IReadOnlyList<string>, bool> done) => done([], false);

    /// <summary>Desktop je kopirao tekst: programi ga mogu nalepiti.</summary>
    void SetClipboard(string text);

    /// <summary>Desktop je kopirao sliku (PNG, na primer snimak ekrana): programi je mogu nalepiti.</summary>
    void SetClipboardImage(byte[] png);

    /// <summary>Pokreće program; vraća poruku kad ne uspe.</summary>
    string? Launch(ExternalProgram program);

    /// <summary>Pokrenut program se odmah ugasio sa greškom (sa pozadinske niti).</summary>
    event Action<ProgramFailure>? LaunchFailed
    {
        add { }
        remove { }
    }

    /// <summary>Program čiji prozor ima ovaj <see cref="IClientWindow.AppId"/>.</summary>
    WindowProgram Identify(string appId);

    /// <summary>
    /// Program (ili <c>xdg-open</c>) traži da desktop otvori fajl ili folder u svojoj aplikaciji (sa pozadinske niti).
    /// </summary>
    event Action<string>? OpenRequested;

    /// <summary>Instaliran program za otvaranje fajla koji desktop sam ne otvara, sa tim fajlom u komandi; ili razlog.</summary>
    Task<(ExternalProgram? Program, string? Problem)> FindHandlerAsync(string path);

    /// <summary>
    /// Podrazumevani pregledač: ime <c>.desktop</c> fajla (bez nastavka) programa koji otvara veb adrese, po korisnikovom
    /// izboru pa po spisku iz paketa; null ako nijedan nije izabran.
    /// </summary>
    Task<string?> DefaultBrowserAsync();

    /// <summary>
    /// Ekrani koje programi vide, glavni prvi (najviše dva): radne površine u koordinatama desktopa. Meniji ostaju na
    /// ekranu na kom se otvaraju.
    /// </summary>
    void SetScreens(IReadOnlyList<ScreenArea> screens);

    /// <summary>
    /// Neki program traži da ekran ostane upaljen (<c>zwp_idle_inhibit_manager_v1</c>: video, prezentacija). Dok je
    /// tako, mirovanje se ne računa (ekran se ne gasi, ne zaključava i računar ne prelazi u mirovanje).
    /// </summary>
    bool InhibitsIdle { get; }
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

    public event Action<string>? Copied
    {
        add { }
        remove { }
    }

    public void SetClipboard(string text)
    {
    }

    public void SetClipboardImage(byte[] png)
    {
    }

    public string? Launch(ExternalProgram program) => "Spoljni programi ovde ne rade.";

    public WindowProgram Identify(string appId) => new(appId);

    public event Action<string>? OpenRequested
    {
        add { }
        remove { }
    }

    public Task<string?> DefaultBrowserAsync() => Task.FromResult<string?>(null);

    public Task<(ExternalProgram? Program, string? Problem)> FindHandlerAsync(string path) =>
        Task.FromResult<(ExternalProgram?, string?)>((null, "Ovu vrstu fajla desktop još ne otvara (probaj iz Terminala)."));

    public void SetScreens(IReadOnlyList<ScreenArea> screens)
    {
    }

    public bool InhibitsIdle => false;
}
