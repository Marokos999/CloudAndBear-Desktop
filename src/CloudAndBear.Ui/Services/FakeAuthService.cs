namespace CloudAndBear.Ui.Services;

/// <summary>
/// Izmišljen nalog za pregled na PC-u: lozinka je "bear" (ili ona koju test zada). Isti objekat je i provera lozinke
/// zaključanog ekrana i postavljanje lozinke u prvom pokretanju, pa lozinka postavljena u čarobnjaku važi i na zaključanom ekranu.
/// </summary>
public sealed class FakeAuthService : IAuthService, IAccountService
{
    private string _password;
    private bool _changed;
    private readonly TimeSpan _delay;

    public FakeAuthService(string password = "bear", TimeSpan? delay = null, string userName = "marko")
    {
        _password = password;
        _delay = delay ?? TimeSpan.FromMilliseconds(600);
        UserName = userName;
    }

    public string UserName { get; }

    /// <summary>Test može da glumi računar bez administratora.</summary>
    public string? AdminUser { get; set; } = "marko";

    /// <summary>Dok korisnik ne postavi svoju lozinku, pregled kaže koja je (da se na PC-u može otključati).</summary>
    public string? Hint => _changed ? null : $"Pregled na PC-u: lozinka je {_password}";

    /// <summary>Koliko je puta lozinka proveravana (za proveru u testu).</summary>
    public int Attempts { get; private set; }

    /// <summary>Test može da isključi zaključavanje, kao nalog bez lozinke.</summary>
    public bool HasPassword { get; set; } = true;

    /// <summary>Test može da zada grešku pri postavljanju lozinke (na primer da nema dozvole).</summary>
    public string? SetPasswordError { get; set; }

    public Task<LockCheck> CheckAsync() => Task.FromResult(HasPassword
        ? new LockCheck(true)
        : new LockCheck(false, $"Nalog {UserName} nema lozinku, pa se ekran ne zaključava."));

    public async Task<bool> VerifyAsync(string password)
    {
        Attempts++;
        if (_delay > TimeSpan.Zero) await Task.Delay(_delay);   // kao pravi PAM, koji usporava pogrešne pokušaje
        return password == _password;
    }

    public Task<bool> HasPasswordAsync() => Task.FromResult(HasPassword);

    public Task<string?> SetPasswordAsync(string password)
    {
        if (SetPasswordError is not null) return Task.FromResult<string?>(SetPasswordError);
        if (HasPassword) return Task.FromResult<string?>("Nalog već ima lozinku.");   // kao pravi pomoćni program

        _password = password;
        _changed = true;
        HasPassword = true;
        return Task.FromResult<string?>(null);
    }
}
