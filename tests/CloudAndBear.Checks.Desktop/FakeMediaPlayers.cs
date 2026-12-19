using CloudAndBear.Ui.Services;

/// <summary>Plejer za provere: pamti radnje; <see cref="HasPlayer"/> kaže da li ih iko prima.</summary>
internal sealed class FakeMediaPlayers : IMediaPlayers
{
    public bool HasPlayer { get; set; } = true;

    public List<MediaAction> Sent { get; } = [];

    public Task<bool> SendAsync(MediaAction action)
    {
        if (HasPlayer) Sent.Add(action);
        return Task.FromResult(HasPlayer);
    }
}
