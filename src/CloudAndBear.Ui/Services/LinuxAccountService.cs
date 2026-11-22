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
    public LinuxAccountService(string pkexec = "pkexec", string helper = "/usr/lib/cloudandbear/set-password", string passwd = "passwd")
    {
        _pkexec = pkexec;
        _helper = helper;
        _passwd = passwd;
    }

    public string UserName { get; } = Environment.UserName;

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
