namespace CloudAndBear.Ui.Services;

/// <summary>Ocena jedne provere: zeleno je u redu, žuto traži pažnju, crveno je rupa, sivo se ne može reći.</summary>
public enum SecurityLevel
{
    Good,
    Warn,
    Bad,
    Unknown,
}

/// <param name="Id">Kratko ime provere (firewall, apparmor, updates, disk, ssh, secureboot, kernel, groups).</param>
/// <param name="Detail">Šta je nađeno, jednom rečenicom.</param>
/// <param name="Hint">Šta uraditi (prazno kad je u redu).</param>
/// <param name="Fix">Reč za pomoćnu skriptu security-fix kad se može popraviti dugmetom; prazno kad ne može.</param>
public sealed record SecurityCheck(string Id, string Title, SecurityLevel Level, string Detail, string Hint = "", string Fix = "")
{
    /// <summary>Savet kad SSH prima lozinke. Poseban fajl u sshd_config.d, pa nadogradnja paketa ne pita za izmenjen conffile.</summary>
    public const string SshKeyHint = "Prvo dodaj javni ključ računara sa kog se spajaš u ~/.ssh/authorized_keys (ssh-copy-id; sa Windowsa dopiši .pub fajl) "
        + "i proveri da ulazi. Tek onda: echo 'PasswordAuthentication no' | sudo tee /etc/ssh/sshd_config.d/05-samo-kljuc.conf && sudo systemctl reload ssh";

    /// <summary>Popravka preko pkexec (traži lozinku administratora), za pokretanje u Terminalu.</summary>
    public PackageCommand FixCommand() => new($"Popravka: {Title}", "/bin/sh",
        ["-c", "pkexec /usr/lib/cloudandbear/security-fix \"$1\" && echo Gotovo.", "sh", Fix]);
}

/// <summary>
/// Stanje zaštite sistema za karticu "Bezbednost": samo čitanje, bez posebnih prava (stanje servisa, fajlovi u /sys, /proc i /etc).
/// Kartica kaže šta uraditi, a ono što može bezbedno (uključiti zid, AppArmor, zakrpe, primeniti jezgro) nudi dugmetom "Popravi".
/// </summary>
public interface ISecurityService
{
    Task<IReadOnlyList<SecurityCheck>> CheckAsync();
}

/// <summary>Izmišljeno stanje za pregled na PC-u i provere (ima po jedan primer svake ocene).</summary>
public sealed class FakeSecurityService : ISecurityService
{
    public List<SecurityCheck> Checks { get; } =
    [
        new("firewall", "Zaštitni zid", SecurityLevel.Good, "Radi: dolazni saobraćaj se odbija osim ping-a, SSH-a sa kućne mreže i kontejnera."),
        new("apparmor", "AppArmor", SecurityLevel.Good, "Uključen u jezgru, profili su učitani."),
        new("updates", "Bezbednosne zakrpe", SecurityLevel.Good, "Instaliraju se same; poslednja provera je danas."),
        new("disk", "Šifrovanje diska", SecurityLevel.Warn, "Disk nije šifrovan: ko dođe do laptopa, čita sve na njemu.",
            "Šifrovanje se bira pri instalaciji; naknadno samo ponovnom instalacijom."),
        new("ssh", "SSH server", SecurityLevel.Warn, "Radi, a lozinke su uključene.",
            SecurityCheck.SshKeyHint),
        new("secureboot", "Secure Boot", SecurityLevel.Bad, "Isključen: može da se podigne i nepotpisan sistem.",
            "Ne uključuj ga dok sistem nema ceo potpisan lanac: dpkg --no-pager -l shim-signed grub-efi-amd64-signed mora da pokaže ii za oba."),
        new("kernel", "Ojačavanje jezgra", SecurityLevel.Good, "Primenjeno (adrese jezgra, eBPF, ptrace)."),
        new("groups", "Grupe sa root pravima", SecurityLevel.Unknown, "Nema podataka u pregledu."),
    ];

    public Task<IReadOnlyList<SecurityCheck>> CheckAsync() => Task.FromResult<IReadOnlyList<SecurityCheck>>([.. Checks]);
}
