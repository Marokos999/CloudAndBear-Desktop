namespace CloudAndBear.Ui.Services;

/// <summary>Podešavanja desktopa koja ostaju posle ponovnog pokretanja (raspored tastature se pamti posebno).</summary>
/// <param name="AnimatedWallpaper">Animirana pozadina; isključena = statična slika (štedi procesor).</param>
/// <param name="AutoLockMinutes">Posle koliko minuta mirovanja se ekran zaključava; 0 = nikad.</param>
/// <param name="LockOnStart">Desktop se pokreće zaključan (kao prijava).</param>
public sealed record DesktopSettings(bool AnimatedWallpaper = true, int AutoLockMinutes = 0, bool LockOnStart = false);

public interface ISettingsService
{
    DesktopSettings Current { get; }

    /// <summary>Podešavanja su se promenila (poziva se na niti koja ih je promenila).</summary>
    event Action? Changed;

    /// <summary>Menja podešavanja (na primer <c>s => s with { AutoLockMinutes = 10 }</c>) i pamti ih.</summary>
    void Update(Func<DesktopSettings, DesktopSettings> change);
}
