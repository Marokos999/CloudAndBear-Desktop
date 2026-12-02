# Zaštita Cloud & Bear sistema: plan (2026-12-02)

**Stanje:** Marko je potvrdio plan (AppArmor, ne SELinux) i **sloj 1 (osnova) je napravljen** kao paket `cloudandbear-security` (zaštitni zid, ojačan SSH, sysctl, automatske zakrpe, AppArmor); opis i način provere su u `docs/DEVICE.md` ("Zaštita sistema"). Nije još probano na uređaju. Ostali slojevi (2 do 5) čekaju. Security je i okruženje u doku (`docs/DESKTOP.md`).

## Stanje danas (iz repoa)

- **Dobro:** desktop radi kao nalog `cloudandbear` (ne root), polkit akcije (restart, isključenje, `apt`, nalozi, SSH) traže lozinku administratora, paketi su iz potpisanog apt repoa.
- **Nedostaje:** firewall (`nftables`/`ufw` nisu u slici), automatske bezbednosne zakrpe, ojačan SSH, sysctl ojačavanje jezgra, šifrovanje diska u instalateru (`cryptsetup` je u slici, ali instalater ga ne nudi), audit log.
- **Proveriti:** AppArmor nije u spisku paketa; Debian ga podrazumeva, ali slika se pravi bez preporučenih paketa.
- **Rizici:** prvi korisnik je u grupi `docker` (praktično root, `preseed.cfg`), a servis desktopa nema systemd sandbox (ne sme `NoNewPrivileges`, jer PAM zove `unix_chkpwd`).

## AppArmor ili SELinux

Preporuka: **AppArmor**. Debian ga ima uključenog od verzije 10 ([Debian wiki](https://wiki.debian.org/AppArmor/Progress)), a Docker i Podman dolaze sa AppArmor profilima. SELinux na Debianu radi, ali traži politiku, označavanje celog sistema, kernel parametre i ručno rešavanje odbijanja; za laptop sa jednim korisnikom to je veći trošak. SELinux može kao zasebna laboratorijska opcija ako se želi zbog učenja.

## Slojevi i redosled

1. **Osnova:** `nftables` (blokira dolazni saobraćaj, SSH samo kad je uključen u kartici), `apparmor` + `apparmor-utils` + `apparmor-profiles` u slici, `unattended-upgrades` samo za `trixie-security`, ojačan SSH (`sshd_config.d`: bez root prijave, `MaxAuthTries 3`, bez X11), sysctl ojačavanje jezgra.
2. **Izolacija desktopa:** systemd sandbox servisa (sve što ne smeta osim `NoNewPrivileges`), AppArmor profil za desktop i pomoćne skripte (prvo complain, pa enforce), odluka o grupi `docker` (Podman bez root-a ili Docker uz upozorenje u kartici "Nalozi").
3. **Kartica "Bezbednost" u Podešavanjima** (**napravljena, samo čitanje**): semafor za firewall, AppArmor, zakrpe, šifrovanje diska, SSH (ključ ili lozinka), Secure Boot, ojačavanje jezgra i grupu `docker`; uz žuto i crveno stoji naredba za popravku (kuca se u Terminalu). Dugme "Popravi" preko `pkexec` ostaje za kasnije. Nije još probano na uređaju.
4. **Nadzor:** trajni `journald`, `auditd` sa osnovnim pravilima (sudo, `/etc/passwd`, SSH), `lynis` u slici kao merilo, `debsums`.
5. **Lanac isporuke:** potpisan ISO (SHA256SUMS potpis) pored potpisanog apt repoa.

Svaki korak se proverava u VM-u pre laptopa. Okruženje Security u doku dobija alate iz ovih koraka (kartica "Bezbednost", `lynis` ispis) kad budu gotovi.
