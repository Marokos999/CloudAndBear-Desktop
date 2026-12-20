namespace CloudAndBear.Ui.Services;

/// <summary>Podešavanja desktopa koja ostaju posle ponovnog pokretanja (raspored tastature se pamti posebno).</summary>
/// <param name="AutoLockMinutes">Posle koliko minuta mirovanja se ekran zaključava; 0 = nikad. Podrazumevano 10, kao u ML4W.</param>
/// <param name="LockOnStart">Desktop se pokreće zaključan (kao prijava).</param>
/// <param name="ExtendDesktop">Spoljni monitor proširuje radnu površinu; isključeno = prikazuje istu sliku.</param>
/// <param name="MonitorOnLeft">Pri proširenju monitor je levo od ekrana računara, a inače desno.</param>
/// <param name="UsbBlockWhenLocked">Novi USB uređaji čekaju otključavanje dok je ekran zaključan.</param>
/// <param name="Accent">Boja naglaska (<c>#RRGGBB</c>) umesto narandžaste iz teme; null = boja teme. Okruženje sa svojom bojom je zadržava.</param>
/// <param name="AppGpu">Programi smeju da crtaju preko grafičke kartice (<c>linux-dmabuf</c>); važi za programe pokrenute posle promene.</param>
/// <param name="AudioBoost">Klizač jačine ide do 150 % (softversko pojačanje) umesto do 100 %.</param>
/// <param name="CameraSharpen">Softversko izoštravanje slike u programu Kamera, 0..100.</param>
/// <param name="CameraPhotoWidth">Širina fotografije iz Kamere (uvećava se do 2K); 0 je veličina koju daje kamera.</param>
/// <param name="CameraDenoise">Smanjenje šuma u programu Kamera (usrednjavanje mirnih delova slike kroz vreme).</param>
/// <param name="FilesIconView">Fajlovi pokazuju fascikle i fajlove kao mrežu ikona umesto spiska.</param>
/// <param name="UpdateOnShutdown">Pre gašenja i restarta se instaliraju nadogradnje koje čekaju.</param>
/// <param name="WindowsPerEnvironment">Prozor se vidi samo u okruženju u kom je otvoren.</param>
/// <param name="MonitorVertical">Pri proširenju monitor je iznad (uz MonitorOnLeft) ili ispod ekrana računara, a ne pored.</param>
/// <param name="DesktopIcons">Fajlovi iz foldera Desktop se vide kao ikone na desktopu.</param>
/// <param name="EditorWrap">Uređivač prelama duge redove na širinu prozora.</param>
/// <param name="WeatherPlace">Mesto za vreme u kalendaru; prazno = vreme se ne traži.</param>
/// <param name="ScreenReader">Čitač ekrana izgovara kontrolu pod tastaturom, aktivni prozor i obaveštenja.</param>
/// <param name="MonitorOff">Spoljni monitor se ne koristi ("samo glavni ekran").</param>
/// <param name="LauncherGroups">Programi koje je korisnik sam premestio u grupu pokretača (ključ programa → grupa).</param>
/// <param name="PinnedApps">
/// Programi zakačeni na traku, redom: naziv naše aplikacije ili ime <c>.desktop</c> fajla programa. null = podrazumevani.
/// </param>
/// <param name="DoNotDisturb">Ne uznemiravaj: obaveštenja koja niko nije tražio se ne prikazuju (ostaju u spisku).</param>
/// <param name="Mouse">Miš; null = podrazumevano (isto važi za <c>Touchpad</c>, <c>Keys</c>, <c>Power</c> i <c>Display</c>).</param>
/// <param name="AutoHide">Statusna traka gore i dok okruženja levo su sakriveni; pojavljuju se kad miš dođe do ivice.</param>
/// <param name="NightLight">Filter plave svetlosti: topao sloj preko cele slike.</param>
/// <param name="Preset">
/// Verzija podrazumevanih vrednosti koje je fajl već primio (<see cref="CurrentPreset"/>). Fajl bez ovog polja je stariji pa
/// jednom dobija nove podrazumevane vrednosti (<see cref="SettingsService"/>), posle toga se one više ne diraju.
/// </param>
/// <param name="Wallpaper">
/// Izabrana pozadina (<see cref="WallpaperCatalog"/>: <c>bear</c>, generisana ili <c>file:putanja</c>); null = medved.
/// </param>
public sealed record DesktopSettings(int AutoLockMinutes = 10, bool LockOnStart = false,
    bool ExtendDesktop = true, bool MonitorOnLeft = false,
    IReadOnlyList<string>? PinnedApps = null, bool DoNotDisturb = false, MouseSettings? Mouse = null,
    TouchpadSettings? Touchpad = null, InputKeyboardSettings? Keys = null, PowerSettings? Power = null,
    DisplaySettings? Display = null, FormatSettings? Formats = null, AccessibilitySettings? Accessibility = null,
    string? Wallpaper = null, bool Tiling = false, bool Fetch = true, bool AutoHide = false, bool NightLight = false,
    int Preset = DesktopSettings.CurrentPreset, IReadOnlyDictionary<string, string>? LauncherGroups = null, bool MonitorOff = false, bool UsbBlockWhenLocked = true, string? Accent = null, bool AppGpu = true, bool AudioBoost = false,
    int CameraSharpen = 40, int CameraPhotoWidth = 0, bool CameraDenoise = true, bool FilesIconView = false, bool UpdateOnShutdown = false, bool WindowsPerEnvironment = true, bool MonitorVertical = false, bool DesktopIcons = true, bool EditorWrap = false, string WeatherPlace = "", bool ScreenReader = false,
    IReadOnlyDictionary<string, string>? AppPermissions = null, bool PanelOff = false, bool RemoteDesktop = false,
    bool RemoteDesktopLan = false, int CameraLiveWidth = 0, string? Environment = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? DockApps = null)
{
    /// <summary>
    /// 1: postavke iz ML4W-a (automatsko zaključavanje posle 10 minuta, prirodno pomeranje na dodirnoj tabli).
    /// 2: sakrivena traka i dok (<see cref="AutoHide"/>) za uređaj.
    /// </summary>
    public const int CurrentPreset = 2;

    public AccessibilitySettings AccessibilityOrDefault() => Accessibility ?? new AccessibilitySettings();

    public DisplaySettings DisplayOrDefault() => Display ?? new DisplaySettings();

    public FormatSettings FormatsOrDefault() => Formats ?? new FormatSettings();

    public PowerSettings PowerOrDefault() => Power ?? new PowerSettings();

    public MouseSettings MouseOrDefault() => Mouse ?? new MouseSettings();

    public TouchpadSettings TouchpadOrDefault() => Touchpad ?? new TouchpadSettings();

    public InputKeyboardSettings KeysOrDefault() => Keys ?? new InputKeyboardSettings();
}

public interface ISettingsService
{
    DesktopSettings Current { get; }

    /// <summary>
    /// Desktop se pokreće prvi put (nema fajla sa podešavanjima), pa se prikazuje ekran prvog pokretanja.
    /// U pregledu na PC-u (bez fajla) to nije slučaj, osim kad je zadato CLOUDANDBEAR_FIRSTRUN=1.
    /// </summary>
    bool IsFirstRun { get; }

    /// <summary>Prvo pokretanje je gotovo: upisuje fajl, pa se ekran više ne prikazuje.</summary>
    void CompleteFirstRun();

    /// <summary>Podešavanja su se promenila (poziva se na niti koja ih je promenila).</summary>
    event Action? Changed;

    /// <summary>Menja podešavanja (na primer <c>s => s with { AutoLockMinutes = 10 }</c>) i pamti ih.</summary>
    void Update(Func<DesktopSettings, DesktopSettings> change);
}
