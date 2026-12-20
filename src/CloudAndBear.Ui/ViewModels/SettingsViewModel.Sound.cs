using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Kartica Zvuk: izbor izlaza i mikrofona, jačina i utišavanje mikrofona i pojačanje preko 100 %. Sama jačina zvuka
/// ostaje u brzim podešavanjima i na tasterima.
/// </summary>
public sealed partial class SettingsViewModel
{
    private IAudioService? _audio;
    private AudioState _sound = AudioState.Unavailable("");
    private AudioInputState _mic = AudioInputState.None;

    public ICommand RefreshSoundCommand { get; private set; } = null!;

    private void InitSound(IAudioService? audio)
    {
        _audio = audio;
        RefreshSoundCommand = new AsyncRelayCommand(RefreshSoundAsync);
        _ = RefreshSoundAsync();
    }

    public async Task RefreshSoundAsync()
    {
        if (_audio is null) return;

        try
        {
            SetSound(await _audio.GetAsync(), await _audio.GetInputAsync());
        }
        catch (Exception e)
        {
            SetSound(AudioState.Unavailable(e.Message), AudioInputState.None);
        }
    }

    private void SetSound(AudioState? sound, AudioInputState? mic)
    {
        _sound = sound ?? _sound;
        _mic = mic ?? _mic;
        foreach (var name in new[]
                 {
                     nameof(HasSound), nameof(SoundText), nameof(SoundOutputs), nameof(SoundOutput), nameof(HasMic), nameof(MicText),
                     nameof(SoundInputs), nameof(SoundInput), nameof(MicVolume), nameof(MicVolumeText), nameof(MicMuted),
                 })
            Raise(name);
    }

    public bool HasSound => _sound.Available;

    public string SoundText => _sound.Available ? "Jačina se menja u brzim podešavanjima i tasterima na tastaturi."
        : _sound.Problem.Length > 0 ? $"Zvuk nije dostupan: {_sound.Problem}." : "Zvuk nije dostupan.";

    // spisak se menja samo kad se promene imena: nov spisak bi izboru u kartici poništio izabranu stavku
    private IReadOnlyList<string> _outputNames = [], _inputNames = [];

    private static IReadOnlyList<string> Names(IReadOnlyList<string> known, IReadOnlyList<AudioOutput> items)
    {
        var names = items.Select(i => i.Name).ToList();
        return names.SequenceEqual(known) ? known : names;
    }

    public IReadOnlyList<string> SoundOutputs => _outputNames = Names(_outputNames, _sound.Outputs);

    /// <summary>Izlaz na koji programi puštaju zvuk (zvučnici, slušalice, HDMI).</summary>
    public int SoundOutput
    {
        get => _sound.Outputs.ToList().FindIndex(o => o.Selected);
        set
        {
            if (_audio is null || value < 0 || value >= _sound.Outputs.Count || value == SoundOutput) return;

            _ = SelectAsync(async () => SetSound(await _audio.SelectOutputAsync(_sound.Outputs[value].Id), null));
        }
    }

    /// <summary>Klizač jačine ide do 150 %.</summary>
    public bool AudioBoost
    {
        get => _settings.Current.AudioBoost;
        set
        {
            _settings.Update(s => s with { AudioBoost = value });
            Raise();
        }
    }

    public bool HasMic => _mic.Available;

    public string MicText => _mic.Available ? "" : "Mikrofon nije nađen.";

    public IReadOnlyList<string> SoundInputs => _inputNames = Names(_inputNames, _mic.Inputs);

    public int SoundInput
    {
        get => _mic.Inputs.ToList().FindIndex(i => i.Selected);
        set
        {
            if (_audio is null || value < 0 || value >= _mic.Inputs.Count || value == SoundInput) return;

            _ = SelectAsync(async () => SetSound(null, await _audio.SelectInputAsync(_mic.Inputs[value].Id)));
        }
    }

    public double MicVolume
    {
        get => _mic.Volume;
        set
        {
            var percent = (int)Math.Round(value);
            if (_audio is null || !_mic.Available || percent == _mic.Volume) return;

            _mic = _mic with { Volume = percent };   // klizač ne čeka odgovor
            Raise(nameof(MicVolumeText));
            _ = SelectAsync(async () =>
            {
                var state = await _audio.SetInputVolumeAsync(percent);
                if (_mic.Volume == percent) SetSound(null, state);
            });
        }
    }

    public string MicVolumeText => _mic.Available ? $"{_mic.Volume} %" : "—";

    public bool MicMuted
    {
        get => _mic.Muted;
        set
        {
            if (_audio is null || !_mic.Available || value == _mic.Muted) return;

            _ = SelectAsync(async () => SetSound(null, await _audio.ToggleInputMuteAsync()));
        }
    }

    private async Task SelectAsync(Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (Exception e)
        {
            SetSound(AudioState.Unavailable(e.Message), null);
        }
    }
}
