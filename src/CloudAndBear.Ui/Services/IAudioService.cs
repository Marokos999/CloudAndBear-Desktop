namespace CloudAndBear.Ui.Services;

/// <param name="Available">Ima zvučne kartice sa kontrolom jačine.</param>
/// <param name="Volume">Jačina 0..100.</param>
/// <param name="CanMute">Kontrola ima prekidač (utišavanje).</param>
/// <param name="Problem">Zašto zvuk nije dostupan (prikazuje se korisniku).</param>
public sealed record AudioState(bool Available, int Volume = 0, bool Muted = false, bool CanMute = false, string Problem = "")
{
    public static AudioState Unavailable(string problem) => new(false, Problem: problem);
}

/// <summary>
/// Jačina zvuka računara. Na uređaju ALSA preko amixer-a (<see cref="AlsaAudioService"/>), u pregledu na PC-u
/// izmišljena (<see cref="FakeAudioService"/>).
/// </summary>
public interface IAudioService
{
    Task<AudioState> GetAsync();

    /// <summary>Postavlja jačinu (0..100) i uključuje zvuk ako je bio utišan. Vraća novo stanje.</summary>
    Task<AudioState> SetVolumeAsync(int percent);

    /// <summary>Utišava ili vraća zvuk. Vraća novo stanje.</summary>
    Task<AudioState> ToggleMuteAsync();
}
