namespace CloudAndBear.Ui.Services;

/// <summary>Profil napajanja, kao u GNOME-u i Plasmi: manja potrošnja, ravnoteža ili puna snaga.</summary>
public enum PowerProfile
{
    Saver,

    Balanced,

    Performance,
}

/// <param name="Available">Računar ima servis za profile (<c>tuned</c>); bez njega se izbor ne prikazuje.</param>
public sealed record PowerProfileStatus(bool Available, PowerProfile Profile = PowerProfile.Balanced);

/// <summary>Profil napajanja računara. Promena vraća null kad uspe, inače poruku za korisnika.</summary>
public interface IPowerProfileService
{
    Task<PowerProfileStatus> GetAsync();

    Task<string?> SetAsync(PowerProfile profile);
}

/// <summary>Izmišljeni profil za pregled na PC-u i za proveru.</summary>
public sealed class FakePowerProfileService : IPowerProfileService
{
    public bool Available { get; set; } = true;

    public PowerProfile Profile { get; set; } = PowerProfile.Balanced;

    /// <summary>Test može da glumi nalog bez dozvole.</summary>
    public string? Denied { get; set; }

    public Task<PowerProfileStatus> GetAsync() => Task.FromResult(new PowerProfileStatus(Available, Profile));

    public Task<string?> SetAsync(PowerProfile profile)
    {
        if (Denied is null) Profile = profile;
        return Task.FromResult(Denied);
    }
}
