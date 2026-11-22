# CloudAndBear.Device: desktop na Debianu (DRM)

`src/CloudAndBear.Device` je domaćin koji pokreće isti desktop (`CloudAndBear.Ui`) na pravom ekranu Debiana, bez X11 i Waylanda: Avalonia crta preko DRM/KMS, a ulaz čitamo sami.

| Fajl | Šta radi |
|---|---|
| `Program.cs` | bira grafičku karticu na kojoj je ekran (laptop ima dve), pokreće Avaloniju na DRM-u, daje servisima zajednički raspored tastature |
| `KeyboardInputBackend.cs` | čita tastature iz `/dev/input` (hot-plug na sekundu), gasi tastere virtuelnog terminala iza desktopa (`K_OFF`), vraća ih pri izlasku |
| `KeyTranslator.cs` | čista logika: evdev kod → Key, tekst, modifikatori, Caps Lock, AltGr, rasporedi, Alt+Shift (proverena običnim testom) |
| `PointerInput.cs` | miš i touchpad preko libinput-a (hot-plug na sekundu, tap-to-click, točkić i skrol sa dva prsta) |

Kursor miša crta `DesktopView` (Avalonia ga na DRM-u ne crta). Rasporedi tastature (US, SR, SR-US) su u `CloudAndBear.Ui/Input`; izbor se pamti u `/var/lib/cloudandbear/layout`. Podešavanja (pozadina, automatsko zaključavanje) su u `/var/lib/cloudandbear/settings.json`.

## Opcije

`CloudAndBear.Device --card=/dev/dri/card1 --scale=1.5` (bez opcija: kartica sa priključenim ekranom, razmera 1.0).

## Prečice (uređaj i pregled)

Ctrl+Alt+L zaključava ekran (vidi niže), Ctrl+Alt+Q izlazi u konzolu (servis vraća prijavu na tty1, radi i zaključano), Alt+Shift menja raspored tastature (ili klik na oznaku u traci), ostalo je u `docs/DESKTOP.md`. Desni Alt je AltGr na srpskim rasporedima (treći nivo slova, bez Alt-a), a na US rasporedu običan Alt.

## Paketi na Debianu

Biblioteke koje DRM stek traži: `libgl1 libfontconfig1 libdrm2 libegl1 libgbm1 libinput10 libevdev2 libgl1-mesa-dri libegl-mesa0 libpam0g` (PAM za zaključani ekran), **font `fonts-dejavu-core`** (terminal i Kontejneri koriste monospace), `kbd` (`kbd_mode` pri izlasku), `polkitd`, `pkexec`, `systemd`. Po želji `network-manager` (Mreža), `docker.io` (Kontejneri), `kubectl` (Kubernetes). Sve ovo je u `Depends`/`Recommends` paketa `cloudandbear-desktop` (vidi niže).

## Paket `cloudandbear-desktop` (.deb)

Pravi se iz `package/` (isti fajlovi iz `deploy/` koje koristi `install.sh`). Treba samo `dpkg-deb` (na Windowsu WSL):

```powershell
dotnet publish src/CloudAndBear.Device -c Release -r linux-x64 --self-contained -o publish
wsl -d Ubuntu --cd "D:\CloudAndBear Desktop" -- bash package/build-deb.sh          # izlaz: package/out/cloudandbear-desktop_0.2.0+DATUM_amd64.deb (oko 37 MB)
```

```bash
sudo apt install ./cloudandbear-desktop_*.deb                                      # na uređaju: povuče i zavisnosti
bash package/build-repo.sh                                                         # (neobavezno) apt repozitorijum od paketa u package/out
```

- **Sadržaj:** program u `/opt/cloudandbear-desktop`, servis u `/usr/lib/systemd/system`, nalog u `/usr/lib/sysusers.d`, PAM (`cloudandbear-desktop`, `cloudandbear-lock`; conffile), polkit pravila i akcija u `/usr/share/polkit-1`, `/usr/lib/cloudandbear/set-password` (root, 755). Simboli `.pdb` se ne pakuju.
- **Ista imena kao raniji GUI:** paket menja raniji `cloudandbear-desktop` (0.1.x, servis `cloudandbear-gui`), pa verzija mora biti veća (zato 0.2.0+). `postinst` pri nadogradnji gasi raniji servis, briše njegovu vezu i pravilo i, ako je bio uključen, uključuje i pokreće novi. Ručne kopije iz `install.sh` (u `/etc`) se brišu da ne zasene paketne. Ne mešaj `install.sh` i paket na istom uređaju.
- **Skripte:** `postinst` uključuje servis samo pri prvoj instalaciji ili prenosu (ko ga je kasnije isključio, nadogradnja ga ne vraća), pokreće ga stop, pauza, start, a u chroot-u pri izgradnji slike (nema systemd) ne pokreće ništa. `purge` briše `/var/lib/cloudandbear` (podešavanja, raspored), pa se posle ponovne instalacije opet prikazuje ekran prvog pokretanja; nalog i njegova lozinka ostaju.
- **Provereno (2026-11-22):** `.\tests\linux\probe-package-docker.ps1` (Docker Desktop, kontejner `debian:trixie`, 53 provere) radi pravi `apt install ./paket`: zavisnosti se razrešavaju iz Debiana 13, nalog `cloudandbear` nastaje (grupe video, input, render, docker; bez lozinke), fajlovi i prava su pravilni (`dpkg -V`), `systemd-analyze verify` nema primedbi na servis, nijedna biblioteka ne nedostaje, program se pokreće (pada tek na `/dev/dri`, jer kontejner nema ekran), `set-password` radi sa pravim `chpasswd`, `remove` i `purge` rade, a nadogradnja sa lažnog ranijeg GUI-ja (isto ime paketa, 0.1.x) uklanja njegove fajlove, vezu i pravilo i prenosi uključenost. Uz to 24 provere skripti u izolovanom okruženju (`bash tests/linux/probe-package.sh`, kao root u WSL-u ili VM-u).
- **`lintian`:** greške su zbog samostalnog .NET programa u `/opt` (`dir-or-file-in-opt`, ugrađene biblioteke freetype, libjpeg, libpng, zlib u SkiaSharp, neočišćene `.so`) i neće se menjati; upozorenja su zbog `systemctl` u skriptama (umesto `deb-systemd-helper`).
- **Nije probano:** pokretanje servisa posle instalacije na pravom Debianu (kontejner nema systemd kao PID 1 ni ekran), `pkexec` sa polkit pravilom, prva instalacija na VM-u ili laptopu. Bez `/dev/dri` program pada neuhvaćenim izuzetkom (core dump) umesto poruke; servis ga restartuje i posle tri pada vraća konzolu (`OnFailure=getty`).

## Postavljanje na uređaj bez paketa (razvoj)

```powershell
dotnet publish src/CloudAndBear.Device -r linux-x64 --self-contained -c Release -o publish
scp -r publish korisnik@uredjaj:cab-device
scp -r deploy korisnik@uredjaj:deploy
```

```bash
sudo bash ~/deploy/install.sh        # program u /opt/cloudandbear-desktop, servis, nalog cloudandbear, PAM, polkit
```

`deploy/`: `cloudandbear-desktop.service` (tty1, nalog `cloudandbear`, vraća getty pri izlazu), `cloudandbear.sysusers` (grupe video, input, render, docker), PAM za logind sesiju (`cloudandbear-desktop.pam`) i PAM za zaključani ekran (`cloudandbear-lock.pam`), polkit pravila (restart, isključenje, NetworkManager bez lozinke). Stari servis `cloudandbear-gui` install.sh gasi, jer deli nalog i tty1.

**Prvo pokretanje na uređaju:** dok ne postoji `/var/lib/cloudandbear/settings.json`, desktop prikazuje ekran prvog pokretanja (tastatura, lozinka naloga). Lozinku postavlja `pkexec /usr/lib/cloudandbear/set-password` (skripta i polkit akcija dolaze iz `deploy/`, paket `pkexec` mora biti instaliran: `apt install pkexec`). Za ponovni prikaz obriši fajl: `sudo rm /var/lib/cloudandbear/settings.json` pa `systemctl stop`, pauza, `start`.

**Zaključani ekran na uređaju:** servisni nalog nema lozinku dok je ne postavi ekran prvog pokretanja (ili rukom `sudo passwd cloudandbear`), pa se do tada ekran ne zaključava. Posle toga Ctrl+Alt+L traži tu lozinku. Servis ne sme da dobije `NoNewPrivileges` (PAM zove `unix_chkpwd`). Proveri u VM-u: bez lozinke Ctrl+Alt+L daje obaveštenje; sa lozinkom zaključava, pogrešna lozinka ostaje zaključano, tačna otključava.

**Pazi:** `systemctl restart cloudandbear-desktop` zaglavi servis pre pokretanja programa (trka sa `OnSuccess=getty`). Koristi `stop`, pauzu od par sekundi, pa `start`.

## Šta je provereno (VM `cab-debian-test`, Debian 13, VMSVGA, 2026-11-21)

- Servis kao nalog `cloudandbear`, desktop na DRM-u (1280x800), izlaz Ctrl+Alt+Q i povratak konzole.
- Tastatura iz `/dev/input` (VirtualBox PS/2): Alt+F1, kucanje u pretragu, Enter, Alt+Shift menja US → SR → SR-US i pamti izbor (preživljava ponovno pokretanje servisa), `č ć š đ ž` u terminalu.
- Miš (virtuelni, `/dev/uinput`, priključen posle pokretanja): kursor se crta, zadržavanje preko dugmeta, klik zatvara prozor, prevlačenje pomera prozor.
- Prave aplikacije: **Sistem** (procesor, memorija, disk, jezgro, procesor računara), **Kontejneri** (pravi Docker: spisak, stanje, port 8080->80), **Kubernetes** (pravi kubectl: konteksti iz `/var/lib/cloudandbear/kubeconfig`, greška klastera), **Terminal** (prava bash ljuska kao nalog cloudandbear, boje, `tty`, `exit`).

**Nije provereno:** pravi laptop (Acer Nitro: dve grafike, HiDPI), touchpad (tap-to-click, skrol sa dva prsta), USB tastatura priključena u hodu, točkić miša, Mreža sa pravim Wi-Fi-jem, pravi klaster, Docker akcije (start/stop/brisanje), restart i isključenje kroz polkit.

## Poznata ograničenja

- Terminal radi kao nalog `cloudandbear` (grupa docker, kubeconfig u `/var/lib/cloudandbear`), ne kao korisnik koji je instalirao sistem. Pravi korisnik dolazi sa ekranom za prijavu (desktop kao korisnik preko logind sesije).
- Kursor je uvek strelica (nema oblika za ivice prozora ni tekst).
- Razmera se zadaje ručno (`--scale`), nema automatske za velike ekrane.
- Terminal: bez miša za programe (htop, k9s) i bez ponovnog prelamanja pri promeni širine.

## Probni postupak (VM)

1. `VBoxManage startvm cab-debian-test --type headless`, pa Enter na GRUB meniju (`controlvm keyboardputscancode 1c 9c`).
2. Live sistem je prazan pri svakom pokretanju: ključ za SSH se ukuca na konzoli (`controlvm keyboardputstring`), pa `sudo apt-get install` paketi iz gornjeg spiska.
3. `scp` publish i deploy, `sudo bash ~/deploy/install.sh`, pa slike ekrana (`controlvm screenshotpng`), tasteri (`keyboardputscancode`, `keyboardputstring`) i miš preko `/dev/uinput`.
