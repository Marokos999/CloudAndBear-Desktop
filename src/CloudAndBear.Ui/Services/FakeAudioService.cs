namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljen zvuk za pregled na PC-u i za proveru.</summary>
public sealed class FakeAudioService : IAudioService
{
    private int _volume = 60;
    private bool _muted;

    /// <summary>Test može da glumi računar bez zvučne kartice.</summary>
    public bool Available { get; set; } = true;

    /// <summary>Koliko puta je jačina postavljena (da se vidi spajanje brzih promena klizača).</summary>
    public int Sets { get; private set; }

    public Task<AudioState> GetAsync() => Task.FromResult(State());

    public Task<AudioState> SetVolumeAsync(int percent)
    {
        if (Available)
        {
            Sets++;
            _volume = Math.Clamp(percent, 0, 100);
            _muted = false;
        }

        return Task.FromResult(State());
    }

    public Task<AudioState> ToggleMuteAsync()
    {
        if (Available) _muted = !_muted;
        return Task.FromResult(State());
    }

    private AudioState State() =>
        Available ? new AudioState(true, _volume, _muted, CanMute: true) : AudioState.Unavailable("nema zvučne kartice");
}
