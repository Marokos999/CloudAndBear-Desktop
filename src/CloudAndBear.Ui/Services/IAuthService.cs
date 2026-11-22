namespace CloudAndBear.Ui.Services;

/// <summary>Da li ekran sme da se zaključa; ako ne, <see cref="Message"/> kaže zašto (prikazuje se korisniku).</summary>
public readonly record struct LockCheck(bool Allowed, string Message = "");

/// <summary>
/// Provera lozinke naloga pod kojim radi sesija (zaključani ekran). Desktop ne zna kako se lozinka proverava:
/// na Linuxu je to PAM, na PC-u izmišljena lozinka.
/// </summary>
public interface IAuthService
{
    /// <summary>Nalog čija se lozinka traži.</summary>
    string UserName { get; }

    /// <summary>Napomena na zaključanom ekranu (u pregledu na PC-u kaže koja je lozinka); null = nema.</summary>
    string? Hint { get; }

    /// <summary>
    /// Zaključavanje je dozvoljeno samo ako nalog ima lozinku: inače bi se ekran zaključao zauvek.
    /// </summary>
    Task<LockCheck> CheckAsync();

    /// <summary>Da li je lozinka tačna. Ne baca izuzetak za pogrešnu lozinku, samo vraća false.</summary>
    Task<bool> VerifyAsync(string password);
}
