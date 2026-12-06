# ML4W OS kao uzor za Cloud & Bear: nalazi i plan primene (2026-12-02)

Marko hoće da Cloud & Bear izgleda i radi kao ML4W OS (Arch + Hyprland + ML4W dotfiles, reel `nxtech._`). Ovaj dokument je istraživanje: šta ML4W stvarno ima, tačne vrednosti dizajna i kako se to prevodi na naš Avalonia desktop. Plan koraka je na dnu, a stariji plan je u `docs/DIZAJN.md`.

## Izvori i ograničenja

- Dokumentacija `ml4w.com/os` i izvorni kod `github.com/mylinuxforwork` (grana main, pročitano 2026-12-02). Vrednosti ispod su iz podrazumevanih konfiguracija i QML fajlova; oznaka *(sažetak)* znači da je fajl bio isečen pa vrednost nije doslovna.
- **ISO 2.17.1 je prekinut na njihovom serveru:** `ml4w-os-2.17.1-x86_64.iso` (1.162.706.944 B, server vraća baš toliko) ima prekinut `airootfs.sfs` (deklarisano 2,4 GB, stvarno oko 0,9 GB, ostatak prazan). Vredi javiti projektu.
- **ISO 2.17 je ispravan i pročitan** (2026-12-02): `ml4w-os-2.17-x86_64.iso`, 2.915.762.176 B, sistem 2026.11.04, 302.413 fajla. Sa `https://ml4w.com/iso/ml4w-os/` je skinut u `D:\cabscratch\ml4w-iso-2.17\`; sistem datoteka je otvoren samo za čitanje (`unsquashfs` u WSL-u, ništa se nije pokretalo), a izvučeni su dotfiles (461 fajl, 35 MB) u `D:\cabscratch\ml4w-config\`. Ništa od toga ne ide u repo.
- **Licenca:** pozadine (`mylinuxforwork/wallpaper`) su GPL-2.0, a za ostalo licencu treba proveriti pre bilo kakvog preuzimanja. **Mi uzimamo vrednosti i ideje, ne kod ni slike**: sve crtamo sami.
- **Ne piše nigde:** tačne boje (generišu se iz pozadine), fontovi dok-a i menija napajanja, razmak između prozora iznad onog u Hyprland konfiguraciji.

## Šta ML4W ima (stek iz `pkglist`)

Hyprland 0.57 (kompozitor), Quickshell 0.3 (trake, dok, bočna traka, meni napajanja, birač pozadine), Waybar (druga statusna traka), Rofi (pokretač), SwayNC (centar obaveštenja), hyprlock/hypridle (zaključavanje i mirovanje), matugen (boje iz pozadine), awww/hyprpaper (pozadina), kitty (terminal), cliphist (klipbord), fastfetch (ispis sistema), grim/slurp (snimak ekrana), Font Awesome, JetBrainsMono i FiraCode Nerd fontovi, Adwaita/Breeze kursori.

## Vrednosti dizajna

| Deo | Vrednosti |
|---|---|
| **Prozori (Hyprland)** | zaobljenje 10, razmak između prozora 10, razmak od ivice 16, okvir 2 px (aktivan: prelaz iz `primary` u `on_primary`, 90°), neaktivan prozor providnost 0,9, senka domet 32, boja crna 31 %, blur veličina 4 sa 4 prolaza |
| **Animacije** | prozor se otvara "popin" od 60 % (brzina 3, kriva `md3_decel`), zatvara sa `md3_accel`, radne površine klize (brzina 7), slojevi klize; postoje varijante: classic, dynamic, fast, smooth, disabled |
| **Statusna traka** (gore) | plutajuća "pilula", visina 40, razmak od ivice 16, zaobljenje 12, okvir 2, providnost 0,6 skupljena i 0,8 raširena, širi se na lebdenje i prečicu (350 ms, OutQuint). Levo: terminal, radne površine, klipbord. Sredina: pokretač, sat (klik otvara kalendar sa brojem nedelje), obaveštenja. Desno: ažuriranja, baterija, profil napajanja, jačina zvuka, sistemska oblast, logo (otvara bočnu traku), napajanje |
| **Dok** (dole) | centrirana pilula, zaobljenje 16, unutrašnji razmak 12, ikone 32, razmak 8, 16 od ivice, providnost 0,7, okvir 2, krije se sam; desni klik na ikonu: zakači, otkači, zatvori; levo dugme pokretača |
| **Bočna traka** (desno) | fioka 420 px sa unutrašnjim razmakom 20, zaobljenje 10, okvir 2, providnost 0,95, klizi 350 ms. Gore: svetla/tamna tema, birač boje, snimak ekrana, prečice. Sekcije: Zvuk (jačina, mikrofon, kartice plejera), Svetlina (plus filter plave svetlosti), Izgled (pozadina, tema, providnost, blur, providna ivica), Widgets, Sistem (pokretač, plutajući/pločasti prozori, igrački režim, ispis sistema pri otvaranju terminala) |
| **Birač pozadine** | leva fioka 420 px sa pretragom i meniju (nasumična, efekti, obriši keš); mreža od 2 kolone sličica (visina 0,8 širine, zaobljenje 10, lebdenje: okvir 2 px u akcentu). Poseban režim preko celog ekrana: red kartica (visina 36 % ekrana, zaobljenje 12, srednja puna veličina, krajnje 40 %, trenutna sa okvirom 3 px), strelice i Enter |
| **Meni napajanja** | pilula sa desne ivice, zaobljenje 40, pet dugmadi od 50 px redom: zaključaj, mirovanje, odjava, restart, gašenje; providnost 0,9, Escape zatvara |
| **Centar obaveštenja** | gore desno, 360×700, zaobljenje 12, redovi: ne uznemiravaj, mreža 4 dugmeta (Wi-Fi, Bluetooth, nem, zaključaj), naslov sa "Obriši sve", obaveštenja; iskačuća obaveštenja 360 px, zaobljenje 12, traju 4 s (nisko 2, kritično 6) |
| **Pokretač (rofi)** | prozor 56×35 em; levo ploča sa pretragom (zaobljenje 2 em) i prekidačima režima, desno jedna kolona stavki (zaobljenje 1,5 em, ikona 3 em), izabrana stavka na boji površine |
| **Zaključani ekran** | prethodno zamućena pozadina, veliki sat dole desno (70, Fira Sans Semibold), korisnik, slika naloga 280 sa zaobljenjem 40 i okvirom 4, polje za lozinku 200×50 sa zaobljenjem 10 |
| **Mirovanje** | dim posle 8 min, zaključavanje 10, ekran isključen 11, mirovanje 30 (mi imamo slično u "Napajanje") |
| **Terminal (kitty)** | JetBrainsMono Nerd 12, providnost 0,7, razmak 10, bez naslovne trake |
| **Fontovi** | Fira Sans Semibold (traka, obaveštenja, zaključani ekran), Font Awesome ikone |
| **Boje** | `matugen` pravi Material paletu od pozadine (preko 50 uloga: `primary`, `on_primary`, `surface`, `surface_container*`, `outline`, `error`, ...) i upisuje je u sve programe; dugme tamna/svetla tema |

## Potvrđeno iz ISO-a 2.17 (pravi fajlovi)

| Šta | Vrednost |
|---|---|
| **Font** | `Fira Sans Semibold` svuda (Quickshell tema, rofi `Fira Sans 11`, zaključani ekran); terminal `JetBrainsMono Nerd Font` |
| **Veličine slova** (pregled radnih površina) | 12, 15, 16 (osnovna), 19, 22; naslov dobrodošlice 28, oznake u bočnoj traci 16, stavke menija 14, sitni tekst 13 |
| **Lestvica zaobljenja** | 2, 8, 12, 17, 23, pun krug (9999); ekran 23, prozor 18; kartice 10, redovi 7 do 8, prekidač 13 sa dugmetom 11 |
| **Trajanja** | pilule i fioke 350 ms OutQuint, pojava sadržaja 250 ms, prekidač 150 ms, pregled radnih površina 500 / 400 / 200 ms |
| **Pregled radnih površina** | mreža 2 reda × 5 kolona, razmera sličice 0,16, razmak 5, unutrašnji razmak 10, 100 px od vrha; neaktivan monitor 40 % |
| **Ikone** | skup SVG linijskih ikona (baterija, zvono, svetlina, zvuk, mikrofon, snimak ekrana, pozadina, napajanje...), 18 do 20 px |
| **Živa paleta** (generisana iz podrazumevane pozadine) | pozadina `#0e1514`, `primary` `#81d5cd`, `on_primary` `#003734`, `surface_container` `#1a2120`, `outline` `#899391`, `tertiary` `#afc9e7`, `error` `#ffb4ab`; izvorna boja `#458680` (zelenkasto-plava) |
| **Rofi** | okvir 2 px, zaobljenje 2 em, font `Fira Sans 11`; dok koristi temu "glass" |
| **Podrazumevani izbori** | statusna traka Quickshell, pokretač Walker, birač pozadine Quickshell, zamućenje 50×30 |
| **Dodatno u slici** | SDDM teme (`ml4w`, `maldives`, `maya`, `elarun`), GRUB tema `starfield`, hypr-app-switcher (Alt+Tab), Welcome aplikacija (naslov, verzija, prečice, dugmad Input / Monitors / All Keybinds) |

Vrednosti iz izvornog koda na GitHubu (iznad) se poklapaju sa onima iz slike.

## Prevod na Cloud & Bear

**Ono što već imamo i samo dobija izgled:** pokretač (Start), brza podešavanja (Wi-Fi, Bluetooth, ne uznemiravaj, zvuk, svetlina) i kalendar sa obaveštenjima, pozadina (animirana ili statična), zaključani ekran, napajanje (crn ekran, mirovanje), prečice, snimak ekrana nije.

**Ono što nam fali:** dok i traka kao plutajuće pilule, bočna traka, birač pozadine, meni napajanja, pregled okruženja (ML4W ima `overview` za radne površine), boje iz pozadine, svetla tema, providnost, animacije prozora i fioka, prečice u listi, klipbord, snimak ekrana, ispis sistema.

**Ograničenja našeg crtanja i rešenja:**
- **Blur i providnost.** DRM crta softverski, pa pravi blur za svaki kadar nije moguć uz animiranu pozadinu. Rešenje je "staklo od unapred zamućene pozadine": panel nikad nema prozor ispod sebe (radna površina prozora ga zaobilazi), pa ispod njega uvek stoji samo pozadina. Zamućenu kopiju pozadine pravimo jednom (hyprlock radi isto), a panel crta isečak te kopije sa providnom bojom preko njega. Za animiranu pozadinu zamućujemo svaku sličicu pri učitavanju (proveriti memoriju i procesor u VM-u), a ostale površine ostaju neprozirne.
- **Boje iz pozadine.** Ceo Material algoritam (HCT) je veliki; prvo jednostavan izvod: dominantan ton pozadine postaje akcent, a tamnoplava noć ostaje osnova. Pun matugen-stil kasnije ako se pokaže potreba.
- **Raspored prozora (tiling).** Ne preuzimamo; opciono kasnije "lepljenje uz ivicu".

**Fontovi:** predlog Fira Sans za interfejs i JetBrains Mono za terminal (obe slobodne licence OFL; imena Debian paketa `fonts-fira-sans` i `fonts-jetbrains-mono` treba proveriti za Debian 13 pre upotrebe). Danas Inter i DejaVu/Cascadia.

## Raspored: odluka

ML4W: statusna pilula gore, dok programa dole, bočna traka na desnoj ivici. Naš danas: Windows traka dole, a novi dok okruženja levo. Predlog:

- **Gore:** plutajuća statusna pilula (sat sa kalendarom, mreža, zvuk, baterija, obaveštenja, napajanje) koja se širi na lebdenje.
- **Levo:** dok okruženja (DevOps, Cloud, Network, Security), već gotov, samo plutajući.
- **Dole:** dok programa (Start, zakačeni i otvoreni programi) kao centrirana pilula, umesto trake preko cele širine.
- **Desno:** bočna traka sa brzim podešavanjima i meni napajanja.

Alternativa: zadržati Windows traku, a ostalo uzeti iz ML4W.

## Stanje (2026-12-02)

Urađeno kao izgled: pilule (statusna gore, dok okruženja levo, dok programa dole), radna površina između njih, **bočna traka** (fioka 420 px; sekcije Zvuk i Svetlina rade, Izgled i Sistem su prigušeni) **meni napajanja** (pilula sa pet dugmadi, Ctrl+Alt+P; sve radi) i **staklo od pozadine** (pilule crtaju zamućen isečak pozadine; zamućena kopija se pravi smanjivanjem 16 puta, bez efekta po kadru). **birač pozadine** (fioka sa mrežom sličica, Ctrl+Alt+W: medved, četiri generisane i slike iz foldera). Detalji u `docs/DESKTOP.md`. Sledi pravih 6 do 8 pozadina u paketu (Flux), karusel preko celog ekrana, boje iz pozadine, pokretač u dve ploče, pregled okruženja.

## Plan koraka

Svaki korak je prvo izgled sa snimkom, pa ponašanje, kao kod doka.

1. **Osnova izgleda:** tokeni (zaobljenja 10/12/16, okvir 2, razmaci 8/16, providnost, trajanje 350 ms OutQuint), plutajući paneli sa "staklom" od zamućene pozadine, fontovi.
2. **Statusna pilula gore i dok programa dole** (zamena trake, ako se izabere ML4W raspored).
3. **Bočna traka i meni napajanja:** fioka 420 px zdesna sa sekcijama iz tabele; meni napajanja sa pet dugmadi.
4. **Birač pozadine** (fioka + režim preko celog ekrana) i **boje iz pozadine**, tamna i svetla tema.
5. **Pokretač** u dve ploče, **centar obaveštenja** 360×700, **zaključani ekran** sa zamućenom pozadinom.
6. **Pregled okruženja**, animacije prozora i fioka, ispis sistema, prečice u listi, snimak ekrana, klipbord.

## Otvoreno

- ML4W raspored ili Windows traka (gore).
- Fira Sans i JetBrains Mono ili ostati na Inter i DejaVu.
- Boje iz pozadine u prvoj verziji ili tek posle.

## Viđeno uživo (VM, 2026-12-04)

ML4W 2.17 u VirtualBox-u (softversko crtanje). Izgled nose: velika fotografska pozadina; prozori bez razdvojene naslovne trake kao **zamućeno staklo** sa tamnom nijansom iz pozadine (oko 70–75 %), zaobljenje oko 12, tanak okvir u akcentu (aktivan svetliji), razmaci 14–16; statusna pilula gore (terminal, radne površine kao krugovi, mreža programa, **sat podebljan sa datumom ispod**, zvono, merač, jačina u %, logo, napajanje); bočna traka sa dugmadima kao okvirima, klizačima i prekidačima u akcentu; u terminalu fastfetch sa logom i uokvirenim ključevima.

**Primenjeno 2026-12-04:** staklo prozora (`GlassLayer` u `WindowFrame`), nijansa okruženja na površinama (`DesktopView.ApplyAccent`), planinske pozadine iz koda (`MountainWallpaper`) za Cloud, Network i Security, razmaci 14 na snimcima. Uz to: statusna pilula po uzoru (okruženja kao krugovi 1–4, dugme programa, podebljan sat sa datumom, jačina u %) i font Fira Sans (OFL, `Assets/Fonts`, uzet sa ML4W ISO-a). **Još nije:** automatsko slaganje prozora, karusel pozadina, fastfetch u terminalu, DevOps pozadina u istom stilu.

**Zatim (2026-12-04):** slaganje prozora (Ctrl+Alt+G ili prekidač u bočnoj traci; isključeno dok ga ne uključiš), bočna traka sa dugmadima u okviru i nazivima u boji okruženja, karusel pozadina (Ctrl+Alt+Shift+W, izbor se pamti po okruženju), ispis sistema pri otvaranju terminala (`fastfetch`, `deploy/cloudandbear-fastfetch.jsonc`; prekidač u bočnoj traci). Staklo prozora koristi jeftinije glačanje (kucanje sa crtanjem 41 prema 32 ms). **Na uređaju još nije probano.**

**Kasnije istog dana:** planinske i generisane pozadine su uklonjene; ostaje samo slika medveda sa munjama (vidi `docs/DESKTOP.md`).

## OS postavke iz ML4W-a (2026-12-06)

Pročitani su `hypr/input.lua`, `hypridle.conf`, `conf/keybindings/default.lua`, `conf/windows`, `conf/decorations`, `swaync` i `gtk-3.0` iz slike 2.17. Šta je preneto:

| ML4W | Kod nas |
|---|---|
| zaključavanje posle 10 min | `AutoLockMinutes` podrazumevano 10 (bilo 0). Stari `settings.json` bez polja `Preset` jednom dobija 10 ako je bilo 0; posle toga ostaje šta korisnik izabere. Zaključava samo ako nalog ima lozinku |
| ekran se gasi posle 11 min | ostaje 10: zaključavanje ide prvo u istom koraku (`CheckIdle`), pa je redosled isti |
| mirovanje posle 30 min | ostaje samo na bateriji; na struji 0, jer bi mirovanje prekinulo SSH sesije (zaštita pušta SSH sa kućne mreže) |
| prirodno pomeranje dodirne table | `TouchpadSettings.NaturalScroll` podrazumevano uključeno; miš ostaje običan. Sačuvan izbor dodirne table se ne dira |
| `follow_mouse = 1` | dok je slaganje prozora uključeno, miš iznad prozora ga aktivira bez klika (ne dok je nešto otvoreno iznad prozora: meni, pokretač, zaključan ekran). Bez slaganja nije, jer se prozori preklapaju |
| zaobljenje prozora 10 | `RadiusWindow` 10 (bilo 12) |
| obaveštenja 4 s | `NoticeDuration` 4 s (bilo 6); razlika po važnosti (nisko 2 s, kritično 6 s) nije izvedena |
| Super prečice | Super+Enter Terminal, B pregledač, E Fajlovi, Q zatvori, F ceo ekran, M maksimizuj, T slaganje, Tab sledeći prozor, strelice fokus po smeru, Shift+strelice veličina, W karusel, Ctrl+W birač pozadine, Ctrl+Enter pokretač, Ctrl+S brza podešavanja, Ctrl+C kalendar, Ctrl+P napajanje, Ctrl+L zaključaj, 1 do 6 okruženje u doku |
| Alt+Shift menja raspored | već postoji |

**Nije preneto:** dim posle 8 min; providnost neaktivnog prozora 0,9 (softversko crtanje bi svaki takav prozor crtalo u zasebnu sliku, što usporava; moglo bi samo za slaganje); okvir 2 px (pokušano: menja veličinu klijentskih prozora spoljnih programa, vraćeno na 1 px); razmak od ivice 16; Super+Shift+broj i Super+Alt+strelice (prozori ne pripadaju okruženjima, a zamena mesta u slaganju nije izvedena); snimak ekrana, kalkulator, emoji, klipbord, game mode i hyprsunset.

**Provereno:** headless provere (Super prečice, fokus po smeru i za mišem, nova podrazumevana podešavanja i prelaz starog fajla). **Na uređaju nije probano** (Super tasteri idu kroz `KeyTranslator`, koji `LeftMeta`/`RightMeta` već prevodi u `Meta`).

## Sakrivena traka i dok (uzor ML4W "autohide", 2026-12-06)

Statusna traka gore i dok okruženja levo mogu da se sakriju: prozori tada dobijaju ceo ekran (ostaje samo dok programa dole), a traka i dok se pojave kad miš dođe do gornje odnosno leve ivice. Uključuje se prekidačem "Sakrij traku i dok" u bočnoj traci, tasterima Ctrl+Alt+B ili Super+Alt+B.

- **Kako radi:** raspored se ne menja, samo se sakrivena traka ne vidi i ne prima miša (klasa `concealed`). Radna površina glavnog ekrana se računa kao ceo ekran bez doka programa (`UpdateLayoutMetrics`), pa se prozori ne pomeraju kad se traka pojavi, nego se ona crta iznad njih.
- **Pojavljivanje:** traka i dok izlaze blago (providnost i pomak od ivice 18 px, 0,2 s, `Panel#StatusHost`/`#EnvHost` u `PanelStyles.axaml`). Miš na samoj ivici (3 px) otkriva traku odnosno dok odmah; ostaju dok je miš na njima ili u pojasu između ivice i njih, a nestaju tek 400 ms posle odlaska miša (`ConcealDelay`). Dok je iznad trake otvoreno brzo podešavanje, kalendar, napajanje ili slično, traka ostaje vidljiva.
- **Podrazumevano:** u kodu isključeno (provere i pregled na PC-u ostaju isti), a na uređaju uključeno za novog korisnika. Stari `settings.json` ga jednom dobija uključenog (`Preset` 2), posle toga važi izbor korisnika.
- **Nije izvedeno:** sakrivanje doka programa dole i drugog ekrana (tamo traka ostaje).
