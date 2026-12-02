namespace CloudAndBear.Ui.Services;

/// <summary>
/// Nalozi iz <c>/etc/passwd</c> i grupe sudo iz <c>/etc/group</c>, stanje SSH-a iz systemd-a. Izmene pokreće pomoćna skripta
/// (<c>deploy/cloudandbear-user-admin</c>) preko <c>pkexec</c>; polkit uvek traži lozinku administratora.
/// </summary>
public sealed class LinuxUserAdminService(string passwd = "/etc/passwd", string group = "/etc/group", string? current = null,
    string helper = "/usr/lib/cloudandbear/user-admin") : IUserAdminService
{
    private readonly string _current = current ?? Environment.UserName;

    public IReadOnlyList<LocalUser> Users()
    {
        try
        {
            var admins = File.ReadLines(group).FirstOrDefault(l => l.StartsWith("sudo:", StringComparison.Ordinal))
                ?.Split(':').ElementAtOrDefault(3)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

            // ime:x:uid:gid:opis:home:ljuska; nalozi bez prijave (nologin, false) i sistemski (uid ispod 1000, nobody 65534) se preskaču
            return [.. File.ReadLines(passwd).Select(l => l.Split(':'))
                .Where(p => p.Length >= 7 && int.TryParse(p[2], out var uid) && uid is >= 1000 and < 60000
                            && !p[6].EndsWith("nologin") && !p[6].EndsWith("/false"))
                .Select(p => new LocalUser(p[0], int.Parse(p[2]), admins.Contains(p[0]), p[0] == _current))
                .OrderBy(u => u.Uid)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public async Task<SshState> SshStateAsync()
    {
        // "systemctl cat" uspeva samo kad jedinica postoji (openssh-server je instaliran)
        if (!(await ProcessRunner.RunAsync("systemctl", ["cat", "ssh.service"], timeoutSeconds: 5)).Ok) return SshState.Missing;

        var active = (await ProcessRunner.RunAsync("systemctl", ["is-active", "ssh.service"], timeoutSeconds: 5)).Ok;
        var enabled = (await ProcessRunner.RunAsync("systemctl", ["is-enabled", "ssh.service"], timeoutSeconds: 5)).Ok;
        return new SshState(true, active, enabled);
    }

    public PackageCommand AddUser(string name, bool admin)
    {
        if (UserNames.Validate(name, Users().Select(u => u.Name)) is { } problem) throw new ArgumentException(problem, nameof(name));

        // ime i vrsta idu kao $1 i $2, ljuska ih ne tumači; lozinku novog naloga skripta traži u terminalu
        return new PackageCommand($"Novi nalog: {name}", "/bin/sh",
            ["-c", "pkexec \"$1\" add \"$2\" \"$3\" && echo Gotovo.", "sh", helper, name, admin ? "admin" : "user"]);
    }

    public PackageCommand Ssh(bool on) =>
        new(on ? "SSH: uključivanje" : "SSH: isključivanje", "/bin/sh",
            ["-c", "pkexec \"$1\" ssh \"$2\" && echo Gotovo.", "sh", helper, on ? "on" : "off"]);
}

/// <summary>Izmišljeni nalozi i SSH za pregled na PC-u i provere; izmene samo pamti.</summary>
public sealed class FakeUserAdminService : IUserAdminService
{
    public List<LocalUser> Accounts { get; } =
    [
        new("marko", 1000, true, true),
        new("devops", 1001, false, false),
    ];

    public SshState State { get; set; } = new(true, false, false);

    public IReadOnlyList<LocalUser> Users() => Accounts;

    public Task<SshState> SshStateAsync() => Task.FromResult(State);

    public PackageCommand AddUser(string name, bool admin)
    {
        if (UserNames.Validate(name, Accounts.Select(u => u.Name)) is { } problem) throw new ArgumentException(problem, nameof(name));

        Last = $"add {name} {(admin ? "admin" : "user")}";
        return new PackageCommand($"Novi nalog: {name}", "echo", [Last]);
    }

    public PackageCommand Ssh(bool on)
    {
        Last = on ? "ssh on" : "ssh off";
        return new PackageCommand(on ? "SSH: uključivanje" : "SSH: isključivanje", "echo", [Last]);
    }

    /// <summary>Poslednja tražena radnja, za proveru u testu.</summary>
    public string? Last { get; private set; }
}
