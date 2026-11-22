namespace CloudAndBear.Ui.Services;

/// <summary>
/// Lozinka naloga pod kojim radi desktop, za ekran prvog pokretanja. Postavlja se samo dok je nalog bez lozinke
/// (kasnije je menja korisnik komandom passwd, uz staru lozinku).
/// </summary>
public interface IAccountService
{
    string UserName { get; }

    /// <summary>Da li nalog već ima lozinku (tada se korak sa lozinkom preskače).</summary>
    Task<bool> HasPasswordAsync();

    /// <summary>Postavlja lozinku. Vraća tekst greške za korisnika, a null kad je uspelo.</summary>
    Task<string?> SetPasswordAsync(string password);
}
