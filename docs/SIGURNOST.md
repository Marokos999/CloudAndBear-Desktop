# Zaštita Cloud & Bear sistema: plan (2026-12-02)

**Stanje:** Marko je potvrdio plan (AppArmor, ne SELinux). **Sloj 1 (osnova)** je napravljen kao paket `cloudandbear-security` (zaštitni zid, ojačan SSH, sysctl, automatske zakrpe, AppArmor); opis i način provere su u `docs/DEVICE.md` ("Zaštita sistema"). **Sloj 2 (izolacija)** je odlučen i napravljen: grupa `docker` po nalogu, a sandbox i AppArmor profil za desktop se ne primenjuju (razlozi niže). **Sloj 3** je kartica "Bezbednost". Ništa od toga nije još probano na uređaju. Slojevi 4 i 5 čekaju. Security je i okruženje u doku (`docs/DESKTOP.md`).

## Stanje danas (iz repoa)

- **Dobro:** desktop radi kao nalog `cloudandbear` (ne root), polkit akcije (restart, isključenje, `apt`, nalozi, SSH) traže lozinku administratora, paketi su iz potpisanog apt repoa.
- **Nedostaje:** firewall (`nftables`/`ufw` nisu u slici), automatske bezbednosne zakrpe, ojačan SSH, sysctl ojačavanje jezgra, šifrovanje diska u instalateru (`cryptsetup` je u slici, ali instalater ga ne nudi), audit log.
- **Proveriti:** AppArmor nije u spisku paketa; Debian ga podrazumeva, ali slika se pravi bez preporučenih paketa.
- **Rizici:** prvi korisnik je u grupi `docker` (praktično root, `preseed.cfg`; od sloja 2 admin to bira po nalogu u Podešavanjima), a servis desktopa nema systemd sandbox i neće ga imati (vidi sloj 2: sve što se otvori u Terminalu nasleđuje ograničenja).

## AppArmor ili SELinux

Preporuka: **AppArmor**. Debian ga ima uključenog od verzije 10 ([Debian wiki](https://wiki.debian.org/AppArmor/Progress)), a Docker i Podman dolaze sa AppArmor profilima. SELinux na Debianu radi, ali traži politiku, označavanje celog sistema, kernel parametre i ručno rešavanje odbijanja; za laptop sa jednim korisnikom to je veći trošak. SELinux može kao zasebna laboratorijska opcija ako se želi zbog učenja.

## Slojevi i redosled

1. **Osnova:** `nftables` (blokira dolazni saobraćaj, SSH samo kad je uključen u kartici), `apparmor` + `apparmor-utils` + `apparmor-profiles` u slici, `unattended-upgrades` samo za `trixie-security`, ojačan SSH (`sshd_config.d`: bez root prijave, `MaxAuthTries 3`, bez X11), sysctl ojačavanje jezgra.
2. **Izolacija desktopa** (**odlučeno i napravljeno 2026-12-02**, nije još probano na uređaju): zaključak je da za desktop nema pravog sandbox-a, a prava rupa je bila grupa `docker`.
   - **Docker (urađeno, Marko izabrao "prekidač po nalogu"):** servis desktopa više ne daje grupu `docker` sam (generator `cloudandbear-desktop-generator`; ranije ju je dobijao svaki korisnik pod kojim radi desktop, čak i kad nije bio član). Članstvo korisnika systemd ionako uzima iz `/etc/group`, pa prvi korisnik iz instalatera (`preseed.cfg`) i dalje ima Docker i aplikacija Kontejneri radi. Admin ga uključuje ili isključuje po nalogu u Podešavanjima (Nalozi i SSH), a to radi `pkexec user-admin docker IME on|off`; promena važi od sledeće prijave. Novi nalozi iz `user-admin add` ga ne dobijaju. Izuzetak je živi sistem (`boot=live`): korisnik `live` je ionako root bez lozinke, a bez grupe Kontejneri ne bi radili. Kartica "Bezbednost" i dalje javlja članove grupe. Sistemski nalog `cloudandbear` (rezerva kad nema nijednog korisnika iz grupe `sudo`) ostaje u grupi `docker` zbog slike i proba.
   - **systemd sandbox servisa desktopa: ne primenjuje se.** Servis je cela korisnikova sesija: sve što se otvori u Terminalu (`sudo`, `apt`, `dmesg`, `ip`, `tcpdump`, Podman) nasleđuje ograničenja. `NoNewPrivileges` lomi `sudo` i `pkexec`; `ProtectSystem` i `ProtectKernelModules` lome `sudo apt` i `modprobe`; `ProtectKernelLogs` lomi `sudo dmesg` (jezgro ga već traži kao root); `CapabilityBoundingSet`, `DevicePolicy` i `ProtectProc` lome sudo, rad sa diskovima i `htop`. Što bi preostalo (`LockPersonality`, `RestrictRealtime`) ne donosi ništa vredno, a ne može da se proba na svakom programu.
   - **AppArmor profil za desktop: ne pravi se.** Programi koje desktop pokreće moraju da ostanu bez profila (`Ux`), pa bi se zaštitio samo sam proces desktopa, a on ionako može da pokrene bilo šta. Vredi tamo gde program ne pokreće druge: pregledač (kad nema gotov profil) i pomoćne skripte koje rade kao root; to ide kad se utvrdi šta se koristi. AppArmor se u kartici već proverava, a profili `docker-default` i Podmana dolaze sa paketima.
   - **Zaštitni zid (`cloudandbear-firewall.service`): bez sandbox-a.** Jedinica jednom učita root-ov fajl i završi; sandbox ne daje ništa, a pogrešna opcija bi tiho isključila zid na svim uređajima, pa se ne dira.
3. **Kartica "Bezbednost" u Podešavanjima** (**napravljena, samo čitanje**): semafor za firewall, AppArmor, zakrpe, šifrovanje diska, SSH (ključ ili lozinka), Secure Boot, ojačavanje jezgra i grupu `docker`; uz žuto i crveno stoji naredba za popravku (kuca se u Terminalu). Dugme "Popravi" preko `pkexec` ostaje za kasnije. Nije još probano na uređaju.
4. **Nadzor:** trajni `journald`, `auditd` sa osnovnim pravilima (sudo, `/etc/passwd`, SSH), `lynis` u slici kao merilo, `debsums`.
5. **Lanac isporuke:** potpisan ISO (SHA256SUMS potpis) pored potpisanog apt repoa.

Svaki korak se proverava u VM-u pre laptopa. Okruženje Security u doku dobija alate iz ovih koraka (kartica "Bezbednost", `lynis` ispis) kad budu gotovi.
