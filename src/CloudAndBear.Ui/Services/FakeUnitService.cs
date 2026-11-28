namespace CloudAndBear.Ui.Services;

/// <summary>Izmišljeni servisi za pregled na PC-u i za proveru.</summary>
public sealed class FakeUnitService : IUnitService
{
    private readonly List<ServiceUnit> _units =
    [
        new("NetworkManager.service", "Network Manager", "active", "running", "enabled"),
        new("cloudandbear-desktop.service", "CloudAndBear Desktop (Avalonia, DRM)", "active", "running", "enabled"),
        new("docker.service", "Docker Application Container Engine", "active", "running", "enabled"),
        new("nginx.service", "A high performance web server", "failed", "failed", "enabled"),
        new("ssh.service", "OpenBSD Secure Shell server", "active", "running", "enabled"),
        new("apache2.service", "", "inactive", "dead", "disabled"),
        new("fstrim.service", "Discard unused blocks on filesystems from /etc/fstab", "inactive", "dead", "static"),
    ];

    public Task<(IReadOnlyList<ServiceUnit> Units, string? Error)> ListAsync() =>
        Task.FromResult<(IReadOnlyList<ServiceUnit>, string?)>(([.. _units.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase)], null));

    public Task<(string Text, string? Error)> LogAsync(string unit) => Task.FromResult<(string, string?)>(unit switch
    {
        "apache2.service" => ("", "nema zapisa od pokretanja računara"),
        "nginx.service" => ("Nov 28 10:02:11 nginx[812]: nginx: [emerg] bind() to 0.0.0.0:80 failed (98: Address already in use)\nNov 28 10:02:11 systemd[1]: nginx.service: Failed with result 'exit-code'.", null),
        _ => ($"Nov 28 09:58:01 systemd[1]: Starting {unit}...\nNov 28 09:58:02 systemd[1]: Started {unit}.", null),
    });

    public PackageCommand Control(string verb, string unit) =>
        new($"Servisi: {verb} {unit}", "systemctl", [verb, unit]);

    /// <summary>Izvršava "uspelu" naredbu iz izmišljenog terminala.</summary>
    public void Apply(IReadOnlyList<string> arguments)
    {
        if (arguments is not [var verb, var name]) return;

        var i = _units.FindIndex(u => u.Name == name);
        if (i < 0) return;
        _units[i] = verb switch
        {
            "start" or "restart" => _units[i] with { Active = "active", Sub = "running" },
            "stop" => _units[i] with { Active = "inactive", Sub = "dead" },
            "enable" => _units[i] with { Enabled = "enabled" },
            "disable" => _units[i] with { Enabled = "disabled" },
            _ => _units[i],
        };
    }
}
