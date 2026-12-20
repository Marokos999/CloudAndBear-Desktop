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
            _volume = Math.Clamp(percent, 0, IAudioService.MaxBoost);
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

    // ---- mikrofon ----

    private int _micVolume = 80;
    private bool _micMuted;
    private int _input = 11;

    /// <summary>Ulazi za izbor; prazan spisak glumi računar bez mikrofona.</summary>
    public List<(int Id, string Name)> Inputs { get; } = [(11, "Ugrađeni mikrofon"), (12, "USB slušalice")];

    public Task<AudioInputState> GetInputAsync() => Task.FromResult(InputState());

    public Task<AudioInputState> SetInputVolumeAsync(int percent)
    {
        _micVolume = Math.Clamp(percent, 0, 100);
        return GetInputAsync();
    }

    public Task<AudioInputState> ToggleInputMuteAsync()
    {
        _micMuted = !_micMuted;
        return GetInputAsync();
    }

    public Task<AudioInputState> SelectInputAsync(int id)
    {
        if (Inputs.Any(i => i.Id == id)) _input = id;
        return GetInputAsync();
    }

    private AudioInputState InputState() => Available && Inputs.Count > 0
        ? new AudioInputState(true, _micVolume, _micMuted) { Inputs = Inputs.Select(i => new AudioOutput(i.Id, i.Name, i.Id == _input)).ToList() }
        : AudioInputState.None;

    private AudioState State() => Available
        ? new AudioState(true, _volume, _muted, CanMute: true)
        {
            Outputs = Outputs.Select(o => new AudioOutput(o.Id, o.Name, o.Id == _output)).ToList(),
        }
        : AudioState.Unavailable("nema zvučne kartice");
}
