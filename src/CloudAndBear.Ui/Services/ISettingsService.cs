namespace CloudAndBear.Ui.Services;

/// <summary>Podešavanja desktopa koja ostaju posle ponovnog pokretanja (raspored tastature se pamti posebno).</summary>
/// <param name="AnimatedWallpaper">Animirana pozadina; isključena = statična slika (štedi procesor).</param>
/// <param name="AutoLockMinutes">Posle koliko minuta mirovanja se ekran zaključava; 0 = nikad.</param>
/// <param name="LockOnStart">Desktop se pokreće zaključan (kao prijava).</param>
/// <param name="PauseWallpaperOnBattery">Dok računar radi na bateriji animacija stoji (vidi se statična slika).</param>
/// <param name="ExtendDesktop">Spoljni monitor proširuje radnu površinu; isključeno = prikazuje istu sliku.</param>
/// <param name="MonitorOnLeft">Pri proširenju monitor je levo od ekrana računara, a inače desno.</param>
public sealed record DesktopSettings(bool AnimatedWallpaper = true, int AutoLockMinutes = 0, bool LockOnStart = false,
    bool PauseWallpaperOnBattery = true, bool ExtendDesktop = true, bool MonitorOnLeft = false);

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
