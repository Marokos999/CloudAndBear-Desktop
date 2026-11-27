using CloudAndBear.Ui.Services;

/// <summary>Zvuk koji odgovara tek kad test pozove <see cref="Release"/>: za proveru spajanja brzih promena.</summary>
public sealed class SlowAudioService : IAudioService
{
    private TaskCompletionSource<AudioState>? _pending;
    private AudioState _next = new(true, 50, CanMute: true);

    /// <summary>Redom sve tražene jačine.</summary>
    public List<int> Requested { get; } = new();

    public Task<AudioState> GetAsync() => Task.FromResult(new AudioState(true, 50, CanMute: true));

    public Task<AudioState> SetVolumeAsync(int percent)
    {
        Requested.Add(percent);
        _next = new AudioState(true, percent, CanMute: true);
        _pending = new TaskCompletionSource<AudioState>();
        return _pending.Task;
    }

    public Task<AudioState> ToggleMuteAsync() => GetAsync();

    public void Release() => _pending?.TrySetResult(_next);
}
