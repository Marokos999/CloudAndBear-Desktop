using System.Runtime.Versioning;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Postavlja lozinku naloga cloudandbear. Desktop radi bez root prava, pa zove pomoćnu skriptu
/// (<c>deploy/cloudandbear-set-password</c>) preko <c>pkexec</c>; polkit pravilo dozvoljava to samo ovom nalogu, a
/// skripta radi samo dok nalog nema lozinku. Lozinka ide skripti preko standardnog ulaza, nikad kroz argumente.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxAccountService : IAccountService
{
    private const int NotAuthorized = 126;   // pkexec: polkit nije dozvolio
    private const int Dismissed = 127;       // pkexec: nema dozvole ili greška

    private readonly string _pkexec;
    private readonly string _helper;
    private readonly string _passwd;

    /// <param name="pkexec">Program koji pokreće skriptu kao root (test zadaje svoj).</param>
    /// <param name="helper">Pomoćna skripta.</param>
    /// <param name="passwd">Program za stanje naloga.</param>
    /// <param name="group">Spisak grupa.</param>
    /// <param name="users">Spisak naloga.</param>
    public LinuxAccountService(string pkexec = "pkexec", string helper = "/usr/lib/cloudandbear/set-password", string passwd = "passwd",
        string group = "/etc/group", string users = "/etc/passwd", string? userName = null)
    {
        _pkexec = pkexec;
        _helper = helper;
        _passwd = passwd;
        UserName = userName ?? Environment.UserName;
        AdminUser = FindAdmin(group, users, UserName);
    }

    public string UserName { get; }

    /// <summary>null i kad desktop već radi kao administrator: tada običan Terminal ima sudo.</summary>
    public string? AdminUser { get; }

    // prvi (po uid-u) običan korisnik iz grupe sudo koji može da se prijavi
    private static string? FindAdmin(string group, string users, string current)
    {
        try
        {
            // /etc/group: sudo:x:27:ime1,ime2
            var members = File.ReadLines(group).FirstOrDefault(l => l.StartsWith("sudo:", StringComparison.Ordinal))
                ?.Split(':').ElementAtOrDefault(3)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (members is null or { Length: 0 } || members.Contains(current)) return null;

            // /etc/passwd: ime:x:uid:gid:opis:home:ljuska
            return File.ReadLines(users).Select(l => l.Split(':'))
                .Where(p => p.Length >= 7 && members.Contains(p[0]) && !p[6].EndsWith("nologin") && !p[6].EndsWith("/false"))
                .Select(p => (Name: p[0], Uid: int.TryParse(p[2], out var uid) ? uid : 0))
                .Where(u => u.Uid >= 1000)
                .OrderBy(u => u.Uid)
                .Select(u => u.Name)
                .FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<bool> HasPasswordAsync()
    {
        var (has, error) = await AccountStatus.ReadAsync(_passwd);
        return error is null && has;   // ako stanje ne može da se pročita, korak sa lozinkom se nudi
    }

    public async Task<string?> SetPasswordAsync(string password)
    {
        var result = await ProcessRunner.RunAsync(_pkexec, [_helper], timeoutSeconds: 30, input: password + "\n");
        if (result.Ok) return null;

        return result.ExitCode switch
        {
            3 => "Nalog već ima lozinku.",
            4 => "Lozinka nije prihvaćena (prazna ili prekratka).",
            NotAuthorized or Dismissed => $"Nemam dozvolu da postavim lozinku. Izađi u konzolu (Ctrl+Alt+Q) i otkucaj: sudo passwd {UserName}",
            _ => $"Lozinka nije postavljena: {ProcessRunner.FirstLine(result)}",
        };
    }
}
