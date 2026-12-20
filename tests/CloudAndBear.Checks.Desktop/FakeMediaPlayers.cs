using CloudAndBear.Ui.Services;

/// <summary>
/// Plejer za provere: pamti radnje; <see cref="HasPlayer"/> kaže da li ih iko prima, a <see cref="Current"/> šta pušta
/// (pusti/pauziraj mu menja stanje kao kod pravog plejera).
/// </summary>
internal sealed class FakeMediaPlayers : IMediaPlayers
{
    public bool HasPlayer { get; set; } = true;

    public MediaInfo? Current { get; set; }

    public List<MediaAction> Sent { get; } = [];

    public Task<bool> SendAsync(MediaAction action)
    {
        if (!HasPlayer) return Task.FromResult(false);

        Sent.Add(action);
        if (Current is not null && action == MediaAction.PlayPause) Current = Current with { IsPlaying = !Current.IsPlaying };
        return Task.FromResult(true);
    }

    public Task<MediaInfo?> CurrentAsync() => Task.FromResult(HasPlayer ? Current : null);
}
