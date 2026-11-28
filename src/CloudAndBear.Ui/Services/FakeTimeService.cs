namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljeno vreme za pregled na PC-u i za proveru.</summary>
public sealed class FakeTimeService : ITimeService
{
    private TimeStatus _status = new(true, "Europe/Belgrade", true, true);

    /// <summary>Test može da glumi nalog bez dozvole.</summary>
    public string? Denied { get; set; }

    public Task<TimeStatus> GetAsync() => Task.FromResult(_status);

    public Task<IReadOnlyList<string>> ZonesAsync() => Task.FromResult<IReadOnlyList<string>>(
    [
        "America/New_York", "Asia/Tokyo", "Europe/Belgrade", "Europe/Berlin", "Europe/London", "Europe/Moscow", "Europe/Paris", "Europe/Sarajevo", "Europe/Zagreb", "UTC",
    ]);

    public Task<string?> SetZoneAsync(string zone)
    {
        if (Denied is null) _status = _status with { Zone = zone };
        return Task.FromResult(Denied);
    }

    public Task<string?> SetAutomaticAsync(bool automatic)
    {
        // kao pravi sistem: oznaka "usklađen" ostaje i posle isključivanja
        if (Denied is null) _status = _status with { Automatic = automatic, Synchronized = automatic || _status.Synchronized };
        return Task.FromResult(Denied);
    }
}
