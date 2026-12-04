namespace CloudAndBear.Ui.Services;

/// <summary>Podešavanja desktopa koja ostaju posle ponovnog pokretanja (raspored tastature se pamti posebno).</summary>
/// <param name="AnimatedWallpaper">Animirana pozadina; isključena = statična slika (štedi procesor).</param>
/// <param name="AutoLockMinutes">Posle koliko minuta mirovanja se ekran zaključava; 0 = nikad.</param>
/// <param name="LockOnStart">Desktop se pokreće zaključan (kao prijava).</param>
/// <param name="PauseWallpaperOnBattery">Dok računar radi na bateriji animacija stoji (vidi se statična slika).</param>
/// <param name="ExtendDesktop">Spoljni monitor proširuje radnu površinu; isključeno = prikazuje istu sliku.</param>
/// <param name="MonitorOnLeft">Pri proširenju monitor je levo od ekrana računara, a inače desno.</param>
/// <param name="PinnedApps">
/// Programi zakačeni na traku, redom: naziv naše aplikacije ili ime <c>.desktop</c> fajla programa. null = podrazumevani.
/// </param>
/// <param name="DoNotDisturb">Ne uznemiravaj: obaveštenja koja niko nije tražio se ne prikazuju (ostaju u spisku).</param>
/// <param name="Mouse">Miš; null = podrazumevano (isto važi za <c>Touchpad</c>, <c>Keys</c>, <c>Power</c> i <c>Display</c>).</param>
/// <param name="Wallpaper">
/// Izabrana pozadina (<see cref="WallpaperCatalog"/>: <c>bear</c>, generisana ili <c>file:putanja</c>); null = medved.
/// </param>
public sealed record DesktopSettings(bool AnimatedWallpaper = true, int AutoLockMinutes = 0, bool LockOnStart = false,
    bool PauseWallpaperOnBattery = true, bool ExtendDesktop = true, bool MonitorOnLeft = false,
    IReadOnlyList<string>? PinnedApps = null, bool DoNotDisturb = false, MouseSettings? Mouse = null,
    TouchpadSettings? Touchpad = null, InputKeyboardSettings? Keys = null, PowerSettings? Power = null,
    DisplaySettings? Display = null, FormatSettings? Formats = null, AccessibilitySettings? Accessibility = null,
    string? Wallpaper = null, bool Tiling = false, bool Fetch = true, IReadOnlyDictionary<string, string>? EnvironmentWallpapers = null)
{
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
