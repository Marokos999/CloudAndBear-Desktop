# CloudAndBear Desktop

Avalonia 12 / .NET 10 desktop za CloudAndBear (Debian, bez ikakvog drugog GUI-ja). Ovde su ceo izgled, paket, servis i ISO slika (`image/`, na GitHubu workflow **ISO**). Nove verzije desktopa uređaj povlači preko apt-a (workflow **Paket**); vidi `docs/DEVICE.md`.

## Struktura

| Folder | Šta je |
|---|---|
| `src/CloudAndBear.Ui` | ceo izgled: tema (`Theme/`), pogledi (`Views/`), `App`. Ovde se radi dizajn. |
| `src/CloudAndBear.Preview` | prozor za pregled na PC-u (Windows/Linux) |
| `tools/CloudAndBear.Snapshot` | iscrtava pogled u PNG bez prozora (za proveru i review) |
| `src/CloudAndBear.Device` | DRM domaćin za Debian: ulaz (tastatura, miš), raspored tastature, pravi servisi (vidi `docs/DEVICE.md`) |
| `src/CloudAndBear.Wayland` | Wayland server: prozori spoljnih programa u našem desktopu (vidi `docs/KORAK-5.md`) |
| `tests/` | provere (vidi niže): `CloudAndBear.Checks.*` se pokreću na PC-u, `CloudAndBear.Probe.Linux`, `CloudAndBear.Probe.Wayland` i `tests/linux/` na pravom Linuxu |
| `package/` | pravljenje paketa `cloudandbear-desktop` (.deb) i apt repozitorijuma (vidi `docs/DEVICE.md`) |
| `deploy/` | servis, nalog, PAM (sesija i zaključani ekran) i polkit pravila, `install.sh` za uređaj |
| `image/` | live ISO (live-build u Debian kontejneru): `build.sh`, `build.ps1` za PC, `config-overlay/` (spisak paketa, brend, preseed instalatera, boot meni) |
| `assets/` | logo: original (`logo-cloudandbear-original.png`) i oblak bez medveda i slova (`cloudandbear-cloud.svg` tamnoplav, `-light.svg` svetao za tamnu pozadinu); pozadina desktopa: opis i seed slike (`wallpaper-bear-prompt.txt`, sličice petlje su u `src/CloudAndBear.Ui/Assets/wallpaper`, statična slika u `Assets/wallpaper-bear.jpg`) |

## Pokretanje

```powershell
dotnet run --project src/CloudAndBear.Preview
dotnet run --project src/CloudAndBear.Preview -- --size=1920x1080    # veličina prozora, F11 = ceo ekran
dotnet run --project tools/CloudAndBear.Snapshot -- snapshots 1920x1080 1366x768
```

## Provere

```powershell
.\run-checks.ps1              # gradi i pokreće sve provere, ispisuje zbir (izlazni kod 0 = sve prošlo)
.\run-checks.ps1 -NoBuild     # samo pokreće
dotnet run --project tests/CloudAndBear.Checks.Desktop    # jedna provera; snimci ekrana idu u snapshots/checks
```

| Provera | Šta proverava |
|---|---|
| `Checks.Desktop` | desktop bez prozora (Avalonia.Headless): prozori, prečice, pokretač i napajanje, aplikacije, zaključani ekran, prvo pokretanje, podešavanja, obaveštenja, pozadina |
| `Checks.Terminal` | emulator terminala (sintetičke i nasumične sekvence, kodiranje miša); sa `--pty`, `--render`, `--logo`, `--shapes` probe na Linuxu i iscrtavanje u PNG |
| `Checks.Services` | servisi (Docker preko lažnog API-ja na soketu, kubectl i ostali preko lažnih programa), tekst uređivača i upis fajlova, orijentacija slika, čitanje `.desktop` fajlova, zvuk (PipeWire i ALSA), zahtevi za otvaranje |
| `Checks.Device` | prevođenje tastera uređaja u slova za US, SR i SR-US, pamćenje rasporeda |

Paket se proverava pravim `apt install` u kontejneru Debian 13: `.\tests\linux\probe-package-docker.ps1` (Docker Desktop mora da radi, posle `package/build-deb.sh`). Skripte paketa (`postinst`, `prerm`, `postrm`) se proveravaju i u izolovanom okruženju: `sudo bash tests/linux/probe-package.sh` (posle `package/build-deb.sh`, kao root u WSL-u ili VM-u), a pomoćna skripta aplikacije Programi sa `sudo bash tests/linux/probe-apt-run.sh`. Izbor naloga desktopa: `sh tests/linux/probe-generator.sh`.

Wayland server protiv prave `libwayland-client` (Linux, bez root prava): `dotnet publish tests/CloudAndBear.Probe.Wayland -r linux-x64 --self-contained -c Release -o publish-wayland`, pa `./publish-wayland/CloudAndBear.Probe.Wayland`.

Na pravom Linuxu (WSL ili VM, kao root) proveravaju se PAM i postavljanje lozinke: `dotnet publish tests/CloudAndBear.Probe.Linux -r linux-x64 --self-contained -c Release -o publish-probe`, pa `sudo bash tests/linux/probe-account.sh publish-probe`. Skripta pravi privremeni nalog `cloudandbear` (ako ga nema) i briše ga. Ne proverava `pkexec` i polkit: to se proverava na uređaju.

Na pravom računaru (laptop) posle provere desktopa: `sudo bash laptop-report.sh` (fajl `tests/linux/laptop-report.sh`, prekopiran na uređaj) skuplja ekran, ulazne uređaje, zvuk, mrežu, napajanje, potrošnju procesora i dnevnik servisa u `cloudandbear-izvestaj.txt`. Samo čita stanje; imena mreža i lozinke ne upisuje, a MAC adrese prekriva.

## Pravila dizajna

1. **Jedan korenski pogled** (`DesktopView`), bez dodatnih prozora: na uređaju nema prozora (DRM, jedan ekran). Dijalozi i meniji su preklopi unutar pogleda.
2. **Sve vrednosti iz tokena** (`Theme/Tokens.axaml`): pogledi koriste `{DynamicResource ...}`, nikad ručno upisane boje i veličine.
3. **Izgled odvojen od logike**: `.axaml` pogledi ne sadrže logiku; stanje i radnje idu u ViewModel-e, sistemski pozivi u servise.
4. **Proveri na oba ekrana**: 1920x1080 i 1366x768 (laptop), bez miša (strelice + Enter) i sa mišem.
5. Fluent kontrole prate naše boje preko palete u `App.axaml`; `Accent` i `Background` tamo moraju biti isti kao u tokenima.

## Trenutno stanje

Desktop sa prozorima, trakom, pokretačem (sa napajanjem), tastaturom, obaveštenjima, ekranom prvog pokretanja (`CLOUDANDBEAR_FIRSTRUN=1` ga prikazuje u pregledu), zaključanim ekranom i aplikacijama Sistem, Mreža, Fajlovi, Uređivač teksta, Slike, Bluetooth, Programi (apt), Terminal, Kontejneri, Kubernetes, Servisi i Podešavanja (sa datumom i vremenom; na uređaju radi kao korisnik računara), svetlinom i prenosivim diskovima u traci (servisi: pravi na Linuxu, izmišljeni u pregledu na PC-u) i domaćinom za Debian proveren u VM-u (paket, prvo pokretanje, zaključani ekran, Podešavanja, miš u terminalu, ikona mreže i zvuk) i na laptopu (nadogradnja preko apt-a, 2026-11-28; vidi `docs/DEVICE.md`). Izgled "Čuvar oblaka": tamnoplava tema, narandžasti akcenat iz loga, animirana pozadina. Model i odluke su u `docs/DESKTOP.md`, uređaj u `docs/DEVICE.md`, istorija građenja u `docs/VODIC.md`.
