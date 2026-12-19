# Plan: šta preuzimamo iz drugih distribucija za svakodnevnu upotrebu

Radni spisak. Marko pregleda druge sisteme (RHEL 10, zatim Fedora) i bira šta hoće u Cloud & Bear-u; ovde se beleži šta je
viđeno, šta je predloženo i šta je odlučeno. Sistemski deo RHEL-a (paketi, zaštita, `cloudandbear-tools`) je u
`docs/RHEL-POREDJENJE.md`; ovaj dokument je o **desktopu i svakodnevnoj upotrebi**. Stanje C&B-a je u `docs/DESKTOP.md`.

Uzori se koriste za raspored i ponašanje, u izgledu C&B-a, ne kao kopija tuđeg sistema.

## Stanje (2026-12-19)

- Ništa odavde još nije rađeno niti odlučeno. Marko je rekao da prvo hoće da pregleda i Fedoru, pa da se bira iz oba.
- Predložen prvi korak (čeka odluku): automatsko zaključavanje i prekidač profila napajanja.

## RHEL 10.3, pregled desktopa (2026-12-19)

VM `rhe10` u VirtualBox-u na Markovom drugom računaru, mreža Bridged, `192.168.1.43`, korisnik `marokos`, SSH ključem
`~/.ssh/cloudandbear` (bez `sudo`-a). GNOME 49 na Waylandu, 1.269 paketa, Workstation izbor programa.

| Oblast | Kako je u RHEL-u | Stanje u C&B-u | Predlog |
|---|---|---|---|
| Zaključavanje | posle 5 min mirovanja, lozinka odmah (`idle-delay 300`, `lock-delay 0`) | ručno | automatsko zaključavanje sa podesivim vremenom |
| Napajanje | profili štednja/balans/performanse preko `tuned-ppd`; dugme za gašenje uspavljuje | `tuned` instaliran (profil `balanced`), bez prekidača u desktopu | prekidač profila u brzim podešavanjima |
| Portali | `xdg-desktop-portal` + `-gnome`/`-gtk`: izbor fajla, snimak i deljenje ekrana za programe | nema | svoj portal; bez njega Chrome ne deli ekran |
| Štampa | `cups` + `avahi`, štampači se sami nađu na mreži | nema | paket i panel "Štampači" |
| Ažuriranja | GNOME Software: paketi, Flatpak i firmver (`fwupd`) uz obaveštenje | `apt` i `fwupdmgr` u terminalu | panel "Ažuriranja" |
| USB | novi USB uređaji se blokiraju dok je ekran zaključan (`UsbProtection`) | `usbguard` instaliran, isključen | isto pravilo, vezano za naš zaključani ekran |
| Osnovni programi | kalkulator, PDF čitač (Papers), slike (Loupe), pregled diska (Baobab), sistemski monitor, kamera, znakovi, satovi | PDF otvara Firefox; kalkulatora nema | kalkulator; ostalo po Markovom izboru |
| Podešavanja | paneli: ekrani, zvuk, Bluetooth, Wi-Fi, štampači, region, korisnici, datum, miš, tastatura, privatnost, deljenje, nalozi, pretraga, obaveštenja, podrazumevani programi | deo postoji | proći spisak i označiti šta fali |
| Snimanje ekrana spolja | GNOME ga odbija ako ga ne pokrene korisnik ("Screenshot is not allowed") | nije provereno | proveriti da naš kompozitor ne daje snimak drugim programima |
| Pristupačnost | Orca, AT-SPI | nema | kasnije |
| Izgled | font Red Hat Text/Mono, boja naglaska se bira, dugme samo za zatvaranje na prozoru | — | boja naglaska kao podešavanje (po želji) |

Ne kopirati: dizanje traje 47 s (`kdump` sam 27 s); zid je u zoni `public` sa Cockpit-om otvorenim ka mreži.

Nije pročitano (traži `sudo`): podešavanja SSH servera, pravila `firewalld`-a.

Snimci ekrana: `snapshots/rhel10/` (van gita). Pravi ih Marko Print Screen-om u VM-u, preuzimaju se iz
`~/Pictures/Screenshots`. Za sada postoji samo jedan mali isečak.

## Fedora

Još nije pregledana. Marko ima "još mnogo toga" da pokaže odatle.

## Ranije otvoreno (iz rada na osnovama, 2026-12-19)

- Sat, mreža i zvuk u donjoj traci (sada su u gornjoj pilulici; desna strana trake je prazna).
- `firefox-esr` kao obavezna zavisnost umesto preporuke (uređaj ne instalira preporuke).
- GPU ubrzanje za programe (`linux-dmabuf`), prevlačenje između programa, slika iz programa u međuspremnik desktopa.
- Snimci ekrana privremeno u folder "linux screenshots" na uređaju (čeka da uređaj bude dostupan).
