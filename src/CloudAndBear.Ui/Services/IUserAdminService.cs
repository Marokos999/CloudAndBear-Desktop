using System.Text.RegularExpressions;

namespace CloudAndBear.Ui.Services;

/// <summary>Nalog na računaru (običan korisnik, ne sistemski).</summary>
/// <param name="InDocker">U grupi docker, što je praktično root (kontejner može da montira ceo disk).</param>
public sealed record LocalUser(string Name, int Uid, bool IsAdmin, bool IsCurrent, bool InDocker = false);

/// <param name="Installed">Postoji SSH server (paket openssh-server).</param>
/// <param name="Active">SSH server radi sada.</param>
/// <param name="Enabled">SSH server se pokreće sa računarom.</param>
public sealed record SshState(bool Installed, bool Active, bool Enabled)
{
    public static readonly SshState Missing = new(false, false, false);
}

/// <summary>
/// Nalozi i SSH. Spisak naloga i stanje SSH-a se čitaju bez posebnih prava, a izmene (novi nalog, uključivanje SSH-a) idu kroz
/// <c>pkexec</c> u prozoru terminala, gde se unosi lozinka administratora (isto kao u Programima i Servisima).
/// </summary>
public interface IUserAdminService
{
    /// <summary>Nalozi koji se prijavljuju (uid od 1000), po uid-u.</summary>
    IReadOnlyList<LocalUser> Users();

    Task<SshState> SshStateAsync();

    /// <summary>Naredba za novi nalog (administrator je u grupi sudo); baca izuzetak za neispravno ime.</summary>
    PackageCommand AddUser(string name, bool admin);

    /// <summary>Naredba za uključivanje (i pokretanje sa računarom) ili isključivanje SSH servera.</summary>
    PackageCommand Ssh(bool on);

    /// <summary>Postoji grupa docker (paket docker.io je instaliran), pa ima smisla nuditi pristup.</summary>
    bool DockerAvailable { get; }

    /// <summary>Naredba koja stavlja nalog u grupu docker ili ga izbacuje; baca izuzetak za nalog kog nema.</summary>
    PackageCommand Docker(string name, bool on);
}

public static partial class UserNames
{
    public const int MaxLength = 31;

    [GeneratedRegex(@"^[a-z_][a-z0-9_-]*$")]
    private static partial Regex Valid();

    /// <summary>Tekst greške za neispravno ime naloga, a null kad je ime dobro.</summary>
    public static string? Validate(string? name, IEnumerable<string> existing)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Ukucaj ime naloga.";
        if (name.Length > MaxLength) return $"Ime je predugo (najviše {MaxLength} znakova).";
        if (!Valid().IsMatch(name)) return "Ime sme da ima samo mala slova bez kvačica, cifre, _ i -, a počinje slovom.";
        return existing.Contains(name, StringComparer.Ordinal) ? $"Nalog „{name}“ već postoji." : null;
    }
}
