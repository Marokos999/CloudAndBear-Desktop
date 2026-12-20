namespace CloudAndBear.Ui.Services;

/// <param name="Available">Ima zvučnog izlaza sa kontrolom jačine.</param>
/// <param name="Volume">Jačina 0..150 (preko 100 je pojačanje, vidi <see cref="IAudioService.MaxBoost"/>).</param>
/// <param name="CanMute">Kontrola ima prekidač (utišavanje).</param>
/// <param name="Problem">Zašto zvuk nije dostupan (prikazuje se korisniku).</param>
public sealed record AudioState(bool Available, int Volume = 0, bool Muted = false, bool CanMute = false, string Problem = "")
{
    /// <summary>Zvučnici, slušalice i drugi izlazi za izbor; prazno kad se ne mogu birati (ALSA bez zvučnog servera).</summary>
    public IReadOnlyList<AudioOutput> Outputs { get; init; } = [];

    public static AudioState Unavailable(string problem) => new(false, Problem: problem);
}

/// <summary>Zvučni izlaz; <see cref="Selected"/> je onaj na koji programi puštaju zvuk.</summary>
public sealed record AudioOutput(int Id, string Name, bool Selected);

/// <summary>Mikrofon: jačina snimanja 0..100 i ulazi za izbor.</summary>
public sealed record AudioInputState(bool Available, int Volume = 0, bool Muted = false)
{
    public IReadOnlyList<AudioOutput> Inputs { get; init; } = [];

    public static AudioInputState None { get; } = new(false);
}

/// <summary>
/// Jačina zvuka računara. Na uređaju PipeWire (<see cref="PipeWireAudioService"/>), bez njega ALSA preko amixer-a
/// (<see cref="AlsaAudioService"/>), u pregledu na PC-u izmišljena (<see cref="FakeAudioService"/>).
/// </summary>
public interface IAudioService
{
    Task<AudioState> GetAsync();

    /// <summary>Najveća jačina sa pojačanjem (PipeWire pojačava softverski; preko 100 % zvuk može da krči).</summary>
    public const int MaxBoost = 150;

    /// <summary>Postavlja jačinu (0..150) i uključuje zvuk ako je bio utišan. Vraća novo stanje.</summary>
    Task<AudioState> SetVolumeAsync(int percent);

    /// <summary>Utišava ili vraća zvuk. Vraća novo stanje.</summary>
    Task<AudioState> ToggleMuteAsync();

    /// <summary>Bira izlaz iz <see cref="AudioState.Outputs"/>. Vraća novo stanje.</summary>
    Task<AudioState> SelectOutputAsync(int id) => GetAsync();

    /// <summary>Mikrofon; bez zvučnog servera ga nema.</summary>
    Task<AudioInputState> GetInputAsync() => Task.FromResult(AudioInputState.None);

    Task<AudioInputState> SetInputVolumeAsync(int percent) => GetInputAsync();

    Task<AudioInputState> ToggleInputMuteAsync() => GetInputAsync();

    Task<AudioInputState> SelectInputAsync(int id) => GetInputAsync();
}
