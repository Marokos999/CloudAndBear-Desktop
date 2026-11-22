namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljena provera za pregled na PC-u: lozinka je "bear" (ili ona koju test zada).</summary>
public sealed class FakeAuthService : IAuthService
{
    private readonly string _password;
    private readonly TimeSpan _delay;

    public FakeAuthService(string password = "bear", TimeSpan? delay = null, string userName = "marko")
    {
        _password = password;
        _delay = delay ?? TimeSpan.FromMilliseconds(600);
        UserName = userName;
    }

    public string UserName { get; }

    public string? Hint => $"Pregled na PC-u: lozinka je {_password}";

    /// <summary>Koliko je puta lozinka proveravana (za proveru u testu).</summary>
    public int Attempts { get; private set; }

    /// <summary>Test može da isključi zaključavanje, kao nalog bez lozinke.</summary>
    public bool HasPassword { get; set; } = true;

    public Task<LockCheck> CheckAsync() => Task.FromResult(HasPassword
        ? new LockCheck(true)
        : new LockCheck(false, $"Nalog {UserName} nema lozinku, pa se ekran ne zaključava."));

    public async Task<bool> VerifyAsync(string password)
    {
        Attempts++;
        if (_delay > TimeSpan.Zero) await Task.Delay(_delay);   // kao pravi PAM, koji usporava pogrešne pokušaje
        return password == _password;
    }
}
