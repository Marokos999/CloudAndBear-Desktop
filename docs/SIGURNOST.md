# Zaštita Cloud & Bear sistema: plan (2026-12-02, stanje 2026-12-04)

**Stanje:** Marko je potvrdio plan (AppArmor, ne SELinux). Slojevi 1–5 su napravljeni. Provereno na laptopu i u svežoj instalaciji u VM-u sa Secure Boot-om (2026-12-04): SSH samo sa kućne mreže, dugme Docker u Nalozima, aplikacija Kontejneri i Chrome iza zida, potpisan apt repozitorijum, potpisan GRUB, kartica "Bezbednost". **Provereno i posle toga (isti dan):** objavljeni portovi kontejnera samo sa kućne mreže, `auditd` na laptopu, potpisan ISO, instalacija sa šifrovanim diskom i Secure Boot-om, instalacija bez `cdrom` izvora. Na laptopu su potvrđeni i trajan dnevnik, `lynis` i `debsums`, učitani probni AppArmor profili, dugme "Popravi", javni ključ u paketu, sistemski nalog van grupe `docker`, prijava samo SSH ključem i `kind` iza zida (`tests/linux/probe-security.sh`).

## Šta ostaje

- **AppArmor profili su u probnom režimu** (`/etc/apparmor.d/cloudandbear-helpers`): posle nekog vremena rada `sudo aa-logprof` pravi pravila, pa se prelazi na `enforce`. Profil za pregledač se ne piše.
- **SSH samo sa ključem** je na korisniku (kartica Bezbednost kaže kako); desktop ga ne nameće, da se ne zaključa uređaj bez ključa.
- **Šifrovanje diska:** u instalateru se bira "Guided - use entire disk and set up encrypted LVM". Postojeći sistem se šifruje samo ponovnom instalacijom.
- **Zamena ključa za potpis:** u `cloudandbear.asc` se stave stari i novi javni ključ i objavi starim ključem; kad uređaji nadograde, menja se tajna `APT_SIGNING_KEY_PRIVATE`.
- **Rizici:** prvi korisnik je u grupi `docker` (praktično root, `preseed.cfg`; admin to menja po nalogu u Podešavanjima); servis desktopa nema systemd sandbox i neće ga imati (vidi sloj 2).

## Odluka 2026-12-18: SELinux umesto AppArmor-a (postupno)

Marko je, posle pregleda RHEL 10.3 (`docs/RHEL-POREDJENJE.md`), odlučio da AppArmor ide u stranu, a SELinux dolazi. Paket
`cloudandbear-tools` ga instalira (`selinux-basics`, `selinux-policy-default`, `selinux-utils`, `policycoreutils`, `setools`), ali
**nije aktivan**: Debianova politika je slabija od RHEL-ove, a desktop, Docker i Podman nisu na njoj probani. Redosled: `sudo
selinux-activate` (restart, ponovno označavanje), mod permissive i čitanje odbijanja (`sudo ausearch -m avc -ts boot`), pa tek
`sudo selinux-config-enforcing`. Probati prvo u VM-u (`cab-debian-test` ili nova VM sa instalacijom sa slike), pa na laptopu.
Kartica Bezbednost prelazi na SELinux čim je aktivan. AppArmor profili za naše skripte (`cloudandbear-helpers`) tada ne važe
i treba ih zameniti SELinux modulom. Isto važi za `firewalld`: instaliran je isključen, a prelazak sa našeg `nftables` zida je
poseban korak.

## AppArmor ili SELinux (raniji zaključak)

Preporuka (do 2026-12-18): **AppArmor**. Debian ga ima uključenog od verzije 10 ([Debian wiki](https://wiki.debian.org/AppArmor/Progress)), a Docker i Podman dolaze sa AppArmor profilima. SELinux na Debianu radi, ali traži politiku, označavanje celog sistema, kernel parametre i ručno rešavanje odbijanja; za laptop sa jednim korisnikom to je veći trošak. SELinux može kao zasebna laboratorijska opcija ako se želi zbog učenja.

## Slojevi i redosled

1. **Osnova:** `nftables` (blokira dolazni saobraćaj, SSH samo kad je uključen u kartici), `apparmor` + `apparmor-utils` + `apparmor-profiles` u slici, `unattended-upgrades` samo za `trixie-security`, ojačan SSH (`sshd_config.d`: bez root prijave, `MaxAuthTries 3`, bez X11), sysctl ojačavanje jezgra. SSH iz mreže prolazi samo na vezi označenoj kao kućna (zona `home`, kvačica u aplikaciji Mreža) ili preko Tailscale-a (**napravljeno i probano 2026-12-04**).
2. **Izolacija desktopa** (**odlučeno i napravljeno 2026-12-02**): zaključak je da za desktop nema pravog sandbox-a, a prava rupa je bila grupa `docker`.
   - **Docker (urađeno, Marko izabrao "prekidač po nalogu"):** servis desktopa više ne daje grupu `docker` sam (generator `cloudandbear-desktop-generator`; ranije ju je dobijao svaki korisnik pod kojim radi desktop, čak i kad nije bio član). Članstvo korisnika systemd ionako uzima iz `/etc/group`, pa prvi korisnik iz instalatera (`preseed.cfg`) i dalje ima Docker i aplikacija Kontejneri radi. Admin ga uključuje ili isključuje po nalogu u Podešavanjima (Nalozi i SSH), a to radi `pkexec user-admin docker IME on|off`; promena važi od sledeće prijave. Novi nalozi iz `user-admin add` ga ne dobijaju. Izuzetak je živi sistem (`boot=live`): korisnik `live` je ionako root bez lozinke, a bez grupe Kontejneri ne bi radili. Kartica "Bezbednost" i dalje javlja članove grupe. Sistemski nalog `cloudandbear` (rezerva kad nema nijednog korisnika iz grupe `sudo`) od 2026-12-04 nije u grupi `docker`.
   - **systemd sandbox servisa desktopa: ne primenjuje se.** Servis je cela korisnikova sesija: sve što se otvori u Terminalu (`sudo`, `apt`, `dmesg`, `ip`, `tcpdump`, Podman) nasleđuje ograničenja. `NoNewPrivileges` lomi `sudo` i `pkexec`; `ProtectSystem` i `ProtectKernelModules` lome `sudo apt` i `modprobe`; `ProtectKernelLogs` lomi `sudo dmesg` (jezgro ga već traži kao root); `CapabilityBoundingSet`, `DevicePolicy` i `ProtectProc` lome sudo, rad sa diskovima i `htop`. Što bi preostalo (`LockPersonality`, `RestrictRealtime`) ne donosi ništa vredno, a ne može da se proba na svakom programu.
   - **AppArmor profil za desktop: ne pravi se.** Programi koje desktop pokreće moraju da ostanu bez profila (`Ux`), pa bi se zaštitio samo sam proces desktopa, a on ionako može da pokrene bilo šta. Vredi tamo gde program ne pokreće druge: pregledač (kad nema gotov profil) i pomoćne skripte koje rade kao root; to ide kad se utvrdi šta se koristi. AppArmor se u kartici već proverava, a profili `docker-default` i Podmana dolaze sa paketima.
   - **Zaštitni zid (`cloudandbear-firewall.service`): bez sandbox-a.** Jedinica jednom učita root-ov fajl i završi; sandbox ne daje ništa, a pogrešna opcija bi tiho isključila zid na svim uređajima, pa se ne dira.
3. **Kartica "Bezbednost" u Podešavanjima** (**napravljena**): semafor za firewall, AppArmor, zakrpe, šifrovanje diska, SSH (ključ ili lozinka), Secure Boot, ojačavanje jezgra i grupu `docker`; uz žuto i crveno stoji naredba za popravku (kuca se u Terminalu). Dugme "Popravi" (`security-fix` preko `pkexec`) uključuje zid, AppArmor i dnevni časovnik zakrpa, i primenjuje sysctl.
4. **Nadzor** (**napravljeno 2026-12-04**): trajni `journald`, `auditd` sa osnovnim pravilima (sudo, `/etc/passwd`, SSH), `lynis` u slici kao merilo, `debsums`.
5. **Lanac isporuke** (**napravljeno 2026-12-04**): potpisan kontrolni zbir ISO-a (`cloudandbear-debian.iso.sha256.asc`, isti ključ) pored potpisanog apt repoa.

Svaki korak se proverava u VM-u pre laptopa. Okruženje Security u doku dobija alate iz ovih koraka (kartica "Bezbednost", `lynis` ispis) kad budu gotovi.
