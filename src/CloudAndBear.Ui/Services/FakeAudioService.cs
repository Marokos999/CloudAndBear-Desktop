namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljen zvuk za pregled na PC-u i za proveru.</summary>
public sealed class FakeAudioService : IAudioService
{
    private int _volume = 60;
    private bool _muted;
    private int _output = 1;

    /// <summary>Test može da glumi računar bez zvučne kartice.</summary>
    public bool Available { get; set; } = true;

    /// <summary>Izlazi za izbor; test ih menja (priključene Bluetooth slušalice).</summary>
    public List<(int Id, string Name)> Outputs { get; } = [(1, "Zvučnici laptopa"), (2, "HDMI ekran")];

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

    public Task<AudioState> SelectOutputAsync(int id)
    {
        if (Outputs.Any(o => o.Id == id)) _output = id;
        return Task.FromResult(State());
    }

    private AudioState State() => Available
        ? new AudioState(true, _volume, _muted, CanMute: true)
        {
            Outputs = Outputs.Select(o => new AudioOutput(o.Id, o.Name, o.Id == _output)).ToList(),
        }
        : AudioState.Unavailable("nema zvučne kartice");
}
