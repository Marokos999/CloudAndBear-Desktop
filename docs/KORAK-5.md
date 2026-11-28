# Korak 5: Debianovi grafički programi

Plan od 2026-11-28. Prihvaćen je put A (Firefox ESR kao prvi pregledač, bez puta C). **Faze 1, 2 i 3 su urađene i prošle u VM-u** istog dana; na laptopu još nisu probane.

## Cilj

Pregledač i drugi Debianovi programi rade **u prozorima našeg desktopa**: naši okviri, traka, pokretač, Alt+Tab i zaključavanje.

Gotovo je kad na laptopu iz pokretača otvoriš pregledač i radi: stranice i kartice, meniji, kucanje sa č ć š đ ž, kopiranje u naš uređivač i nazad, promena veličine, zvuk, video, preuzimanje fajla, a pad programa ne ruši desktop.

## Šta nedostaje

Na Waylandu program sam crta sliku svog prozora i predaje je **kompozitoru**, a kompozitor je prikazuje i programu šalje tastaturu i miša. Naš desktop crta preko DRM-a (EGL/GBM) i zna samo za svoje aplikacije: nema deo koji prima tuđe prozore.

## Tri puta

| | A) naš kompozitor u desktopu | B) gotov kompozitor ispod | C) pregledač na zasebnom ekranu |
|---|---|---|---|
| Kako | desktop prima prozore programa i crta ih u našem okviru | labwc (ili sličan) drži ekran, a desktop postaje običan Wayland program | `cage` prikazuje pregledač preko celog ekrana, na drugom virtuelnom terminalu |
| Grafiku pišemo mi | sve | panel i aplikacije; okvire i Alt+Tab crta kompozitor | samo dugme koje ga otvara |
| Posao | najveći | veliki (prepravka ljuske) | mali |
| Zrelost | naš kod i mlada biblioteka | zreo kompozitor, ali Avalonia Wayland je eksperimentalan | zreo, odvojen od nas |
| Programi pri nadogradnji desktopa | zatvaraju se | ostaju otvoreni | desktop i pregledač su odvojeni |
| Programi za X11 | ne | da (XWayland) | da (XWayland) |

**Preporuka: A.** Jedini ispunjava "svu grafiku pišemo mi" i ostaje pri odluci da je desktop jedan proces koji drži ekran, a za protokol postoji gotova .NET biblioteka. Prvo ide mali dokaz (faza 1), pre nego što se uloži veliki posao.

B ima smisla ako A zapne: manje našeg koda i veća otpornost, ali se menja ljuska. Pozadina i panel traže protokol layer-shell, a podršku za njega u Avaloniji nisam našao.

C je privremeno rešenje ako ti pregledač treba odmah. Uglavnom se kasnije baca. Avalonia ne predaje ekran drugom programu: kartica (`DrmCard.Fd`) je dostupna, pa bismo to uradili sami (`drmDropMaster` i `drmSetMaster`) i za to vreme prestali da čitamo tastaturu i miša. Nije isprobano.

## Šta je provereno

- [NWayland.Server](https://www.nuget.org/packages/NWayland.Server) 0.12.5 (jun 2026, MIT, repozitorijum sebe opisuje kao "WIP"): Wayland server napisan u .NET-u, sa prenosom fajl deskriptora, koji je potreban za deljenu memoriju.
- Isti [repozitorijum](https://github.com/AvaloniaUI/NWayland) ima primer `samples/SubcompositorHost`: kompozitor koji prozore programa prikazuje kao Avalonia kontrole (objavljuje deljenu memoriju, `xdg-shell`, tastaturu i miša, međuspremnik; nema `linux-dmabuf` ni `viewporter`). Autori upozoravaju da je nedovršen i da ga niko nije pregledao: služi kao dokaz da put postoji, ne kao gotov kod.
- [Avalonia 12.1](https://avaloniaui.net/blog/release-12-1) ima Wayland pozadinu (za put B), označenu kao eksperimentalnu.
- Avalonia 12.1.6 koju koristimo: `DrmCard` javno daje `Fd`; `drmDropMaster` u biblioteci ne postoji.
- Debian 13: [`cage`](https://packages.debian.org/trixie/cage) 0.2.0; [`firefox-esr`](https://packages.debian.org/trixie/firefox-esr) traži ALSA; [`chromium`](https://packages.debian.org/trixie/chromium) traži ALSA i `libpulse0`; [`pipewire-audio`](https://packages.debian.org/trixie/pipewire-audio) donosi zamenu za PulseAudio i Bluetooth zvuk.

**Još nije provereno:** brzina na laptopu i da li pregledači rade bez `linux-dmabuf` (očekujem da rade, sporijim softverskim crtanjem).

## Faze (put A)

Svaka faza se završava paketom i probom u VM-u, pa na laptopu.

### Faza 1: dokaz (mala)

- NWayland.Server u `CloudAndBear.Device`; Wayland utičnica u `XDG_RUNTIME_DIR`.
- Najmanji skup: prozor, deljena memorija, tastatura, miš, ekran. Prozor programa je kontrola u našem okviru.
- Proba sa `foot` (mali Wayland terminal iz Debiana, ne traži grafičku karticu).

**Prolazi ako:** `foot` se otvori u našem prozoru, kuca se, menja veličinu i zatvara; `kill -9` na njemu ne ruši desktop; izmereno je vreme po slici na 1280×800 i 1920×1080 (cilj na laptopu: ispod 16 ms).
**Ako ne prođe:** popravka u našoj kopiji biblioteke, a ako ni to ne ide, razgovor o putu B.

**Rezultat (2026-11-28): prošla u VM-u** (Debian 13, `foot` 1.21 iz apt-a).

- `foot` se otvara iz pokretača (i iz našeg Terminala) u našem okviru; kucanje, č ć š na SR rasporedu, maksimizovanje, promena veličine mišem, točkić po istoriji, izbor mišem, zatvaranje na X i dva prozora rade. `kill -9` na jednom ne dira desktop ni drugi.
- Brzina na 1280×800 uz stalan ispis: 37–47 slika u sekundi, od čega kopiranje slike programa oko 1 ms (ostalo je softversko crtanje VM-a). **1920×1080 nije izmereno u VM-u** (nije prešao na tu veličinu); sam put kroz server na toj veličini u WSL-u je oko 1 ms po slici. Meri se na laptopu.
- Server proverava `tests/CloudAndBear.Probe.Wayland` protiv prave `libwayland-client` (50 provera: protokoli, unos, potpovršine, neispravni i srušeni programi, curenje fajlova, slova po rasporedima).
- U biblioteci: `AddClient(Socket)` odmah prekida vezu, pa se predaje sam deskriptor; prekinuta veza baca izuzetak pri slanju, koji hvatamo. Zbog toga ne treba njena kopija.

### Faza 2: pregledač radi (najveća)

- Protokoli koje programi traže: meniji (`xdg_popup`), `viewporter`, izgled kursora, međuspremnik zajednički sa uređivačem i terminalom (potpovršine, naš okvir i tastatura US, SR, SR-US urađeni su u fazi 1).
- Skrol sa dva prsta (fini pomeraji); ponovno prikazan prozor programa koji ga je sakrio.
- Prozori: naslov i dugme u traci, maksimizovanje, minimizovanje, Alt+Tab; dok je zaključano programi se ne vide i ne dobijaju unos.
- Pokretač čita `.desktop` fajlove iz `/usr/share/applications` (ime, ikona, programi za terminal idu u naš terminal).
- Svaki program se pokreće u svojoj korisničkoj systemd jedinici.

**Prolazi ako:** Firefox ESR iz pokretača otvara stranice, kartice i menije, kuca i kopira.

**Rezultat (2026-11-28): prošla u VM-u** (Debian 13, Firefox ESR 153.8 iz apt-a, 1280×800).

- Iz pokretača (sa ikonom) se otvara u veličini koju sam izabere. Rade: stranice (i preko HTTPS-a), kartice, glavni meni, desni klik i podmeni, padajući spisak, oblačić, kursor ruke i teksta, kucanje sa č ć š đ ž, kopiranje u naš uređivač i nazad, točkić, uvećanje i vraćanje, pomeranje prevlačenjem trake sa karticama, dijalog "Save As" kao zaseban prozor, zatvaranje i ponovno pokretanje.
- Kopiranje slike od 1204×714 traje 0,5–1,7 ms; dok se stranica menja desktop prikazuje 12–21 sliku u sekundi (softversko crtanje VM-a), a kad miruje troši oko 1 % procesora.
- Popravljeno posle prve probe: uz stanja "priljubljen" pre nego što desktop zada veličinu, GTK programi se skupe na najmanju (Firefox 500×304); Firefox je crtao i svoju dugmad za prozor (GTK ne zna za `xdg-decoration`); prečica desktopa sa Alt (na primer Alt+Gore) otvarala je njegov meni.
- Server sada proverava 117 provera u `tests/CloudAndBear.Probe.Wayland` (i meniji, `viewporter`, oblast unosa, kursor, međuspremnik, zahtevi prozora, sakriven pa ponovo prikazan prozor).
- Ostaje: GTK dijalozi crtaju svoju naslovnu traku unutar našeg prozora; ikone programa samo u PNG-u; ako je instaliran `gsettings-desktop-schemas`, GTK programi možda ipak pokažu dugmad (nije probano). **Nije probano:** laptop, 1920×1080, preuzimanje fajla, `foot` posle ovih izmena.

### Faza 3: zvuk i sesija (srednja)

- `pipewire-audio` (i Bluetooth slušalice); naša kontrola zvuka prilagođena njemu.
- Korisnički D-Bus; `xdg-open`, pa linkovi i preuzeti fajlovi otvaraju odgovarajuću aplikaciju (i naše).

**Prolazi ako:** video na stranici ima zvuk, a klizač u traci ga menja.

**Rezultat (2026-11-28): prošla u VM-u** (Debian 13, PipeWire 1.4.2, Firefox ESR 153.8, AC97 kartica bez izlaza na računar).

- Posle instalacije paketa na čist sistem PipeWire radi bez ijednog ručnog koraka (desktop učita jedinice i pokrene zvuk u korisničkom systemd-u).
- Klizač, tasteri za jačinu i izbor izlaza (druga, probna virtuelna kartica) rade; stranica u Firefoxu pušta ton, snimljen na izlazu (oko 440 Hz), a tokom puštanja prelazi na izabrani izlaz. Pomeranje jačine menja i ALSA mikser kartice.
- `xdg-open` iz Terminala: adresa i HTML u Firefox, tekst u uređivač, slika u Slike, folder u Fajlove, PDF u Firefox. Preuzet fajl iz Firefoxa otvara se u uređivaču, a "prikaži u fascikli" u Fajlovima; PDF iz Fajlova otvara Firefox.
- Pokrenut Firefox dolazi napred kad dobije novi dokument (protokol `xdg-activation`).
- Poznato: `xdg-open` iz Terminala, kad Firefox još ne radi, čeka dok se on ne zatvori, a zatvaranje tog Terminala zatvara i Firefox (tako radi `xdg-open` van velikih desktopa; pomaže `&` ili pokretanje iz pokretača).
- `foot` se i posle faza 2 i 3 otvara u našem prozoru, prima kucanje i ispisuje (34 slike u sekundi na 696×494 u VM-u).
- **Nije probano:** laptop, čujan zvuk, Bluetooth slušalice, video fajl u formatu sa kompresijom. Proba na laptopu: `docs/LAPTOP.md`.

### Faza 4: grafička kartica (velika)

- `linux-dmabuf`: bafer programa ide pravo na grafičku karticu, bez kopiranja kroz procesor.
- Meri se samo na laptopu; VM nema pravu grafičku karticu.
- Radi se ako merenja iz faza 2 i 3 pokažu da je video ili skrolovanje presporo.

**Prolazi ako:** video 1080p ide bez trzanja uz umereno opterećenje procesora.

### Faza 5: ostali programi (po potrebi)

LibreOffice, GIMP i slično, prevlačenje fajlova, više prozora istog programa. Svaki program se proba posebno.

## Rizici

| Rizik | Šta radimo |
|---|---|
| Greška u kompozitoru ruši ceo desktop (isti proces) | zasebna nit; neispravan program se samo odjavljuje; deljena memorija se čita tako da skraćen fajl ne može da sruši proces (čitanjem, ne preslikavanjem u memoriju) |
| Nadogradnja ili restart desktopa zatvara sve programe | upozorenje pre toga, kao za nesačuvane izmene |
| Biblioteka je mlada i ima malo korisnika | licenca MIT: po potrebi držimo svoju kopiju u repozitorijumu |
| Softversko crtanje je sporo za video | faza 4 |
| Neki program traži protokol koji nemamo | spisak programa za probu; dodaje se redom |

## Van plana

Stari X11 programi (XWayland), deljenje ekrana, više monitora, štampanje (ostalo iz koraka 1).
