using System.Globalization;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Stanje zaštite iz sistema, bez posebnih prava: <c>systemctl</c> za servise, <c>/sys</c> i <c>/proc</c> za jezgro i EFI, <c>/etc</c> za
/// SSH i grupe, <c>findmnt</c> i <c>lsblk</c> za šifrovanje diska. Koren (<paramref name="root"/>) i pokretač naredbi mogu da se
/// zamene u proverama.
/// </summary>
public sealed class LinuxSecurityService(string root = "/", Func<string, string[], Task<CommandResult>>? run = null,
    Func<DateTime>? now = null) : ISecurityService
{
    private const string SecureBootVariable = "SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c";

    private readonly Func<string, string[], Task<CommandResult>> _run = run ?? ((program, args) => ProcessRunner.RunAsync(program, args, timeoutSeconds: 5));
    private readonly Func<DateTime> _now = now ?? (() => DateTime.UtcNow);

    private string Path(string absolute) => System.IO.Path.Combine(root, absolute.TrimStart('/'));

    private string? Read(string absolute)
    {
        try
        {
            return File.ReadAllText(Path(absolute)).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<SecurityCheck>> CheckAsync()
    {
        var firewall = await FirewallAsync();
        return
        [
            firewall,
            await AccessControlAsync(),
            await UpdatesAsync(),
            await DiskAsync(),
            await SshAsync(firewall.Level == SecurityLevel.Good),
            SecureBoot(),
            Kernel(),
            Groups(),
        ];
    }

    private async Task<bool> UnitExistsAsync(string unit) => (await _run("systemctl", ["cat", unit])).Ok;

    private async Task<bool> UnitActiveAsync(string unit) => (await _run("systemctl", ["is-active", unit])).Ok;

    private async Task<bool> UnitEnabledAsync(string unit) => (await _run("systemctl", ["is-enabled", unit])).Ok;

    private async Task<SecurityCheck> FirewallAsync()
    {
        const string title = "Zaštitni zid";
        if (!await UnitExistsAsync("cloudandbear-firewall.service"))
            return new("firewall", title, SecurityLevel.Warn, "Paket cloudandbear-security nije instaliran: dolazni saobraćaj se ne filtrira.",
                "sudo apt install cloudandbear-security");
        if (await UnitActiveAsync("cloudandbear-firewall.service"))
            return new("firewall", title, SecurityLevel.Good, "Radi: dolazni saobraćaj se odbija osim ping-a, SSH-a sa kućne mreže i kontejnera.");

        return await UnitEnabledAsync("cloudandbear-firewall.service")
            ? new("firewall", title, SecurityLevel.Bad, "Uključen je, ali ne radi: pravila nisu učitana.",
                "sudo systemctl start cloudandbear-firewall, pa journalctl -u cloudandbear-firewall ako ne uspe", "firewall")
            : new("firewall", title, SecurityLevel.Bad, "Isključen: svi dolazni portovi su otvoreni.", "sudo systemctl enable --now cloudandbear-firewall", "firewall");
    }

    // Obavezna kontrola pristupa: SELinux kad je aktivan u jezgru (selinuxfs je montiran; samo jedan od dva može da bude glavni),
    // inače AppArmor. SELinux se uključuje naredbom selinux-activate, prvo kao permissive (samo beleži), pa tek onda enforcing.
    private async Task<SecurityCheck> AccessControlAsync()
    {
        const string title = "SELinux";
        var enforce = Read("/sys/fs/selinux/enforce");
        if (enforce == "1")
            return new("selinux", title, SecurityLevel.Good, "Uključen i sprovodi pravila (enforcing).");
        if (enforce == "0")
            return new("selinux", title, SecurityLevel.Warn, "Uključen, ali samo beleži (permissive): ništa ne blokira.",
                "Pogledaj šta bi blokirao (sudo ausearch -m avc -ts boot), pa sudo selinux-config-enforcing i restart.");

        return await AppArmorAsync();
    }

    private async Task<SecurityCheck> AppArmorAsync()
    {
        const string title = "AppArmor";
        if (Read("/sys/module/apparmor/parameters/enabled") != "Y")
            return new("apparmor", title, SecurityLevel.Bad, "Nije uključen u jezgru.", "sudo apt install apparmor, pa restart računara");
        return await UnitActiveAsync("apparmor.service")
            ? new("apparmor", title, SecurityLevel.Good, "Uključen u jezgru, profili su učitani.")
            : new("apparmor", title, SecurityLevel.Warn, "Jezgro ga ima, ali profili nisu učitani.", "sudo systemctl start apparmor", "apparmor");
    }

    private async Task<SecurityCheck> UpdatesAsync()
    {
        const string title = "Bezbednosne zakrpe";
        var configured = File.Exists(Path("/etc/apt/apt.conf.d/52cloudandbear-security")) && File.Exists(Path("/usr/bin/unattended-upgrade"));
        if (!configured)
            return new("updates", title, SecurityLevel.Warn, "Automatske zakrpe nisu uključene.", "sudo apt install cloudandbear-security");
        if (!await UnitEnabledAsync("apt-daily-upgrade.timer"))
            return new("updates", title, SecurityLevel.Warn, "Podešene su, ali dnevni časovnik je isključen.", "sudo systemctl enable --now apt-daily-upgrade.timer", "updates");

        var stamp = Path("/var/lib/apt/periodic/unattended-upgrades-stamp");
        if (!File.Exists(stamp))
            return new("updates", title, SecurityLevel.Good, "Instaliraju se same; još nije bilo prve provere.");

        var days = (int)Math.Max(0, (_now() - File.GetLastWriteTimeUtc(stamp)).TotalDays);
        var when = days == 0 ? "danas" : days == 1 ? "juče" : $"pre {days.ToString(CultureInfo.InvariantCulture)} dana";
        return days > 7
            ? new("updates", title, SecurityLevel.Warn, $"Poslednja provera je bila {when}.", "sudo unattended-upgrade -v, pa pogledaj /var/log/unattended-upgrades")
            : new("updates", title, SecurityLevel.Good, $"Instaliraju se same; poslednja provera {when}.");
    }

    private async Task<SecurityCheck> DiskAsync()
    {
        const string title = "Šifrovanje diska";
        var type = await _run("findmnt", ["-no", "FSTYPE", "/"]);
        if (type.Ok && type.Output.Trim() is "overlay" or "squashfs" or "aufs")
            return new("disk", title, SecurityLevel.Unknown, "Živi sistem: radi iz memorije, disk nije u upotrebi.");

        var source = await _run("findmnt", ["-no", "SOURCE", "/"]);
        var device = source.Ok ? source.Output.Trim().Split('[')[0] : "";
        if (device.Length == 0)
            return new("disk", title, SecurityLevel.Unknown, "Ne može da se utvrdi na kom je disku sistem.");

        var chain = await _run("lsblk", ["-s", "-r", "-n", "-o", "TYPE", device]);
        return chain.Ok && chain.Output.Split('\n', StringSplitOptions.TrimEntries).Contains("crypt")
            ? new("disk", title, SecurityLevel.Good, "Disk je šifrovan (LUKS).")
            : new("disk", title, SecurityLevel.Warn, "Disk nije šifrovan: ko dođe do laptopa, čita sve na njemu.",
                "Šifrovanje se bira pri instalaciji; naknadno samo ponovnom instalacijom.");
    }

    private async Task<SecurityCheck> SshAsync(bool firewallOn)
    {
        const string title = "SSH server";
        if (!await UnitExistsAsync("ssh.service"))
            return new("ssh", title, SecurityLevel.Good, "Nije instaliran: nema šta da se napadne.");
        if (!await UnitActiveAsync("ssh.service"))
            return new("ssh", title, SecurityLevel.Good, "Isključen (uključuje se u Podešavanjima, Nalozi i SSH).");

        var scope = firewallOn ? " Zaštitni zid ga propušta samo sa kućne mreže (aplikacija Mreža) ili preko Tailscale-a." : " Zaštitni zid ne radi, pa je dostupan odasvud.";
        return PasswordLogin()
            ? new("ssh", title, SecurityLevel.Warn, "Radi, a prijava lozinkom je uključena." + scope,
                SecurityCheck.SshKeyHint)
            : new("ssh", title, SecurityLevel.Good, "Radi samo uz ključ." + scope);
    }

    // prva zadata vrednost važi: prvo fajlovi iz sshd_config.d po imenu, pa sam sshd_config (Include je na vrhu); podrazumevano da
    private bool PasswordLogin()
    {
        var files = new List<string>();
        var dropIns = Path("/etc/ssh/sshd_config.d");
        if (Directory.Exists(dropIns)) files.AddRange(Directory.GetFiles(dropIns, "*.conf").OrderBy(f => System.IO.Path.GetFileName(f), StringComparer.Ordinal));
        files.Add(Path("/etc/ssh/sshd_config"));

        foreach (var file in files)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var line in lines.Select(l => l.Trim()))
            {
                var parts = line.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 2 && parts[0].Equals("PasswordAuthentication", StringComparison.OrdinalIgnoreCase))
                    return !parts[1].Equals("no", StringComparison.OrdinalIgnoreCase);
            }
        }

        return true;
    }

    private SecurityCheck SecureBoot()
    {
        const string title = "Secure Boot";
        if (!Directory.Exists(Path("/sys/firmware/efi")))
            return new("secureboot", title, SecurityLevel.Unknown, "Računar se diže u BIOS načinu (bez UEFI-ja): Secure Boot ne postoji.");

        byte[] data;
        try
        {
            data = File.ReadAllBytes(Path("/sys/firmware/efi/efivars/" + SecureBootVariable));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new("secureboot", title, SecurityLevel.Unknown, "Stanje ne može da se pročita.");
        }

        // četiri bajta atributa, pa vrednost (1 = uključen)
        return data.Length >= 5 && data[4] == 1
            ? new("secureboot", title, SecurityLevel.Good, "Uključen: dižu se samo potpisani pokretač i jezgro.")
            : new("secureboot", title, SecurityLevel.Bad, "Isključen: može da se podigne i nepotpisan sistem.",
                "Ne uključuj ga dok sistem nema ceo potpisan lanac: dpkg --no-pager -l shim-signed grub-efi-amd64-signed mora da pokaže ii za oba.");
    }

    private SecurityCheck Kernel()
    {
        const string title = "Ojačavanje jezgra";
        (string Name, string Path, Func<int, bool> Ok)[] wanted =
        [
            ("adrese jezgra", "/proc/sys/kernel/kptr_restrict", v => v >= 1),
            ("poruke jezgra", "/proc/sys/kernel/dmesg_restrict", v => v == 1),
            ("eBPF", "/proc/sys/kernel/unprivileged_bpf_disabled", v => v >= 1),
            ("ptrace", "/proc/sys/kernel/yama/ptrace_scope", v => v >= 1),
        ];

        var missing = wanted.Where(w => !int.TryParse(Read(w.Path), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || !w.Ok(value))
            .Select(w => w.Name).ToList();
        return missing.Count == 0
            ? new("kernel", title, SecurityLevel.Good, "Primenjeno (adrese i poruke jezgra, eBPF, ptrace).")
            : new("kernel", title, SecurityLevel.Warn, $"Nije primenjeno: {string.Join(", ", missing)}.", "sudo apt install cloudandbear-security, pa sudo sysctl --system",
                File.Exists(Path("/etc/sysctl.d/90-cloudandbear-hardening.conf")) ? "kernel" : "");
    }

    // grupa docker je praktično root (kontejner može da montira ceo disk); samo se javlja, jer DevOps rad često traži Docker
    private SecurityCheck Groups()
    {
        const string title = "Grupe sa root pravima";
        var group = Read("/etc/group");
        if (group is null) return new("groups", title, SecurityLevel.Unknown, "Spisak grupa ne može da se pročita.");

        var docker = group.Split('\n').Select(l => l.Split(':')).FirstOrDefault(p => p.Length >= 4 && p[0] == "docker")
            ?.ElementAtOrDefault(3)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return docker.Length == 0
            ? new("groups", title, SecurityLevel.Good, "Nijedan nalog nije u grupi docker.")
            : new("groups", title, SecurityLevel.Warn, $"U grupi docker: {string.Join(", ", docker)}. Ko je u njoj, ima root pristup preko kontejnera.",
                "Isključi Docker nalogu u Podešavanjima (Nalozi i SSH), ili za kontejnere bez root-a koristi Podman (već je u sistemu).");
    }
}
