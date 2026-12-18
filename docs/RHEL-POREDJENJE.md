# RHEL 10.3 i Cloud & Bear: šta smo videli i šta smo preuzeli (2026-12-18)

Marko je hteo da vidi šta ima RHEL, jer je to uzor za DevOps i Cloud inženjere. Pregled je rađen u VirtualBox VM-u `RHEL10`
(Server with GUI, pokrenut sistem, SSH bez root-a) i u WSL distribuciji `RHEL10` (minimalna slika, spiskovi paketa iz
repozitorijuma). Ništa nije menjano u RHEL-u. Zaključak: RHEL je najjači u stabilnosti, usklađenosti i upravljanju, a alati za
Kubernetes (`helm`, `kubectl`, `oc`, `k9s`, `terraform`, `opentofu`, `yq`, `trivy`) nisu u njegovim osnovnim repozitorijumima,
kao ni na Debianu.

## Kako je građen

- Paketi se prave na Red Hat-ovoj internoj farmi (`x86-64-02.build.eng.rdu2.redhat.com`) i potpisuju ključem "release key 2".
  Kernel je 6.12 (`6.12.0-264.x.el10_3`), preveden za x86-64-v3 (zato traži noviji procesor).
- Dva repozitorijuma: BaseOS (970 paketa) i AppStream (4.754). **Nema modula** (`dnf module list` je prazan).
- Okruženja pri instalaciji: Server, Server with GUI, Minimal, Workstation, Virtualization Host, Custom. Iznad njih su paketne
  grupe (na primer Container Management: `buildah`, `podman`, opciono `toolbox`).
- Instalirani Server with GUI: 1.264 paketa, oko 1,6 GB memorije u mirovanju, dizanje 23 s. Diskovi: GPT, EFI 600 MB, `/boot`
  2 GB XFS, LVM sa XFS korenom i swap-om, bez šifrovanja.

## Šta je podrazumevano uključeno

| Oblast | Stanje |
|---|---|
| Zaštita | SELinux enforcing (targeted, MLS), `firewalld` (zona public), `auditd` |
| Kriptografija | politika `DEFAULT` (ostale: FUTURE, FIPS, LEGACY); OpenSSH nudi hibridnu post-kvantnu razmenu ključeva prvu (`mlkem768x25519`) |
| Rad sistema | `kdump` (rezervisano 256 MB), `tuned` (balanced), `chronyd`, `rsyslog`, `insights-client`, `fwupd` |
| Usluge koje slušaju | SSH (22), `cockpit` (9090, svi interfejsi), `avahi` (5353), `cups` (samo lokalno) |
| Dnevnik | `journald` nije trajan; logovi idu u `/var/log` preko `rsyslog`-a |
| Lozinke | yescrypt, bez isteka (`PASS_MAX_DAYS 99999`), `authselect` profil `local` |

**Sysctl je blaži od našeg sloja 1:** `ptrace_scope` 0, `rp_filter` 0, preusmeravanja uključena, `kexec` dozvoljen
(`kptr_restrict` 1, `dmesg_restrict` 1, zaštita datoteka 1). RHEL se oslanja na SELinux, a ne na sysctl.

**Servisi nisu u sandbox-u:** `systemd-analyze security` ocenjuje većinu (`atd`, `auditd`, `avahi`, `crond`, `cups`, `gdm`,
`getty`, `dbus-broker`) kao UNSAFE ili EXPOSED, dobro prolaze samo `chronyd`, `colord` i `fwupd`. To potvrđuje odluku iz
`docs/SIGURNOST.md` (sloj 2) da sandbox servisa nije glavna zaštita.

## Šta nudi (iz repozitorijuma)

- **Kontejneri:** `podman` 6.1, `buildah`, `skopeo`, `toolbox`, `cockpit-podman`.
- **Slika sistema kao kontejner:** `bootc`, `image-builder`, `osbuild-composer`, `greenboot` (provera zdravlja posle nadogradnje, uz
  vraćanje), grupa "Image based rpm-ostree support".
- **Usklađenost:** `openscap-scanner` i `scap-security-guide` sa profilima `cis`, `cis_server_l1`, `cis_workstation_l1/l2`,
  `stig`, `stig_gui`, `pci-dss`, `hipaa`, `anssi_bp28_*`, `bsi`, `cui`, `e8`, `ism_o*`; za svaki Ansible playbook.
  Uz to `fapolicyd` (dozvoljeni programi), `aide` (provera fajlova), `usbguard`, `audit`.
- **Upravljanje:** `rhel-system-roles` (Ansible uloge: `network`, `firewall`, `selinux`, `sshd`, `timesync`, `storage`,
  `kdump`, `journald`, `crypto_policies`, `podman`, `snapshot`, `nbde_client` i druge), `ansible-core`, `cockpit` (moduli:
  `podman`, `machines`, `storaged`, `packagekit`, `ostree`, `image-builder`, `session-recording`), `tuned` (profili,
  uključujući `balanced-battery`, `powersave`, `throughput-performance`, `network-latency`, `virtual-guest`),
  `dnf-automatic`, `kdump-utils`, `sos`, `rhc`.
- **Jezici i servisi:** Go, Node 22, Java 21 i 25, Rust, `postgresql` 16, `mariadb`, `nginx`, `haproxy`, `keepalived`,
  `libvirt`, `qemu-kvm`.

## Šta smo preuzeli: paket `cloudandbear-tools`

Paket (`package/build-tools-deb.sh`, `deploy/tools/`), koji traži `cloudandbear-desktop`, pa stiže običnom nadogradnjom
(`apt full-upgrade`, jer je to nova zavisnost). Marko je 2026-12-18 odlučio da ulazi sve iz pregleda, a AppArmor se napušta u
korist SELinux-a. Zato je u paketu i ono što je prvo bilo odbačeno; opasniji delovi su instalirani, ali isključeni dok se ne
probaju u VM-u.

| Alat | Odakle ideja | Stanje | Čemu služi |
|---|---|---|---|
| `fwupd` | RHEL i Fedora | radi | nadogradnja firmvera laptopa i diskova (`fwupdmgr update`) |
| `distrobox` (uz `podman`) | RHEL `toolbox`, Fedora | radi | kutije sa alatima (AlmaLinux, Fedora) po okruženju |
| `sosreport` | RHEL `sos` | radi | dijagnostika jednom naredbom (`sudo sos report`) |
| `openscap-scanner`, `ssg-debian` | RHEL `scap-security-guide` | radi | provera usklađenosti (`oscap`); sadržaj za Debian 13 proveriti posle instalacije |
| `systemd-zram-generator` | Fedora | radi | sabijeni swap u memoriji (polovina memorije, najviše 4 GB) |
| `systemd-oomd` | Fedora | radi | gasi program koji guta memoriju pre zamrzavanja (`user.slice`, pritisak 60 % duže od 20 s) |
| `tuned` | RHEL | radi, profil `balanced` | profili potrošnje i performansi (`tuned-adm profile ...`) |
| `kdump-tools` | RHEL `kdump` | uključuje se jednom po računaru | snimak pada jezgra; `crashkernel` važi posle restarta; zato je `kernel.kexec_load_disabled = 0` |
| `cockpit`, `cockpit-podman`, `cockpit-storaged` | RHEL | radi | web konzola na `https://localhost:9090`; naš zid ne pušta 9090 sa mreže |
| `firewalld` | RHEL | **instaliran, isključen** | zone i servisi; pored našeg zida lomi prosleđivanje Dockeru i kind-u, pa prelazak traži probu |
| `usbguard` | RHEL | **instaliran, isključen** | dozvole za USB uređaje; bez pravila blokira nove uređaje i diskove koje desktop montira |
| SELinux (`selinux-basics`, `selinux-policy-default`, `selinux-utils`, `policycoreutils`, `setools`) | RHEL | **instaliran, nije aktivan** | zamena za AppArmor; vidi niže |

### SELinux umesto AppArmor-a (postupno)

Jezgro može da ima samo jedan glavni sistem kontrole pristupa, pa se SELinux uključuje umesto AppArmor-a. Debian ga nema
podrazumevano, politika (`selinux-policy-default`) je slabija od RHEL-ove, a naš desktop, Docker i Podman nisu na njoj probani.
Zato ide ovim redom (u VM-u pre laptopa):

1. `sudo selinux-activate` dodaje parametre jezgra i traži ponovno označavanje svih fajlova pri sledećem dizanju (traje).
2. Posle restarta: `sestatus` (mod je permissive, samo beleži), pa `sudo ausearch -m avc -ts boot` pokazuje šta bi bilo blokirano.
3. Tek kad nema odbijanja za desktop, Docker, Podman i Chrome: `sudo selinux-config-enforcing` i restart.

Kartica Bezbednost sama prelazi na SELinux kad je aktivan: zelen je u režimu enforcing, žut u režimu permissive. `apparmor`
ostaje instaliran (zavisnost paketa zaštite), ali bez glavne uloge u jezgru ne radi ništa.

### Šta još nije preuzeto

- **Blaži sysctl:** naš je stroži (jedino `kexec` je popušten zbog `kdump`-a).
- **`crypto-policies`:** Debian nema isti mehanizam; ostaje ručno podešavanje.
- **`bootc`, `greenboot`:** ideja (provera posle nadogradnje, vraćanje prethodne verzije paketa) ostaje otvorena stavka; repozitorijum
  već čuva poslednje 3 verzije.
- **Prelazak sa našeg `nftables` zida na `firewalld`:** posebna celina (zone u NetworkManager-u, Docker i kind u zoni `trusted`), traži VM.

## Ostalo

- WSL distribucija `RHEL10` (10.3, 251 paket) je dovoljna za upite o paketima bez lozinke (`wsl -d RHEL10 -u root -e ...`).
- Pregled pokrenutog VM-a nije mogao da pročita ono što traži root (pravila `firewalld`, audit pravila).
