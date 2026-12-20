namespace CloudAndBear.Ui.Services;

/// <summary>
/// Prelazak na drugi nalog: desktop se ponovo pokreće kao taj korisnik i kreće zaključan (traži njegovu lozinku).
/// Programi dosadašnjeg korisnika se pri tome zatvaraju, jer je desktop jedna sesija.
/// </summary>
public interface IUserSwitchService
{
    /// <summary>Desktop je pokrenut prelaskom sa drugog naloga: mora da krene zaključan, bez obzira na podešavanja.</summary>
    bool MustStartLocked { get; }

    /// <summary>Prelazi na nalog; null kad je prelazak pokrenut (desktop se gasi), inače razlog.</summary>
    Task<string?> SwitchAsync(string name);
}

public sealed class FakeUserSwitchService : IUserSwitchService
{
    public bool MustStartLocked { get; set; }

    public string? Problem { get; set; }

    public List<string> Switched { get; } = [];

    public Task<string?> SwitchAsync(string name)
    {
        if (Problem is null) Switched.Add(name);
        return Task.FromResult(Problem);
    }
}

/// <summary>Prelazak preko pomoćne skripte <c>switch-user</c> (pkexec; bez lozinke za onoga ko sedi za računarom).</summary>
public sealed class LinuxUserSwitchService(string helper = "/usr/lib/cloudandbear/switch-user", string mark = "/run/cloudandbear/locked-start") : IUserSwitchService
{
    public bool MustStartLocked
    {
        get
        {
            try
            {
                return File.Exists(mark) && File.ReadAllText(mark).Trim() == Environment.UserName;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return true;   // oznaka postoji a ne čita se: sigurnije je krenuti zaključan
            }
        }
    }

    public async Task<string?> SwitchAsync(string name)
    {
        if (UserNames.Validate(name, []) is { } problem) return problem;
        if (!File.Exists(helper)) return "Prelazak na drugi nalog nije instaliran (nedostaje switch-user).";

        var result = await ProcessRunner.RunAsync("pkexec", [helper, name], timeoutSeconds: 60);
        return result.Ok ? null : ProcessRunner.FirstLine(result);
    }
}
