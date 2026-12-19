# Model desktopa

Odluka 2026-11-20: **pravi desktop** (više prozora, traka, pokretač), ne jedna aplikacija preko celog ekrana.

## Šta to znači na ovom steku

- Na uređaju crta DRM/KMS: **jedan proces** drži ceo ekran, nema X11 ni Waylanda (pravilo: nikakav drugi GUI). Zato je naš shell sam kompozitor: desktop je jedan korenski `MainView`, a prozori žive unutar njega.
- Prozori su **Avalonia kontrole** (`WindowFrame` u `WindowHost`-u), ne sistemski prozori. Avalonia `Window` na uređaju ne postoji (`ISingleViewApplicationLifetime`).
- Aplikacije su **moduli u istom procesu** (View + ViewModel): Terminal, Mreža, Kontejneri, Kubernetes, Sistem, Podešavanja.
- Tuđe GUI aplikacije rade samo preko našeg Wayland kompozitora (korak 5, od 2026-11-28 u izradi; vidi `docs/KORAK-5.md`).
- **Terminal** je glavna aplikacija za našu publiku (DevOps). Treba mu VT emulator + PTY; otvoreno je da li biblioteka ili svoj.

## Slojevi (odozdo naviše)

1. **Pozadina** (`Views/WallpaperView`): animirana petlja scenarija "Čuvar oblaka": magla, oklopljeni medved, oči, oklop i crvene munje sa sevanjem. Video je napravljen Fluxom i LTXV-om (opis i seed u `assets/wallpaper-bear-prompt.txt`), pretvoren u 165 JPEG sličica (`Assets/wallpaper/f000.jpg` ...) uz glatki spoj kraja i početka, a `WallpaperView` ih smenjuje 12 puta u sekundi (sličice ostaju sažete u memoriji, dekodira se samo ona koja se crta). `UniformToFill` je razvlači preko cele površine, a blagi tamni sloj (token `WallpaperDimBrush`) drži prozore čitljivim. Promenljiva okruženja `CLOUDANDBEAR_WALLPAPER=static` isključuje animaciju i prikazuje statičnog medveda (`Assets/wallpaper-bear.jpg`), a `CLOUDANDBEAR_WALLPAPER_FRAME=N` zaustavlja na sličici N (za snimke i proveru). Na DRM-u crtamo bez grafičke kartice, pa stalno osvežavanje cele pozadine opterećuje procesor: u VM-u (2 jezgra, 1280x800, 2026-11-27) desktop sa animacijom troši oko 30 % jednog jezgra, a sa statičnom slikom 0 %. Zato **na bateriji animacija stoji** (vidi se statična slika, a po priključenju punjača nastavlja od iste sličice): `ISystemService.OnBattery()` čita `/sys/class/power_supply/BAT*/status` (`Discharging`; baterije miša i tastature se ne računaju), desktop to proverava na 5 sekundi, a isključuje se prekidačem "Pauziraj na bateriji" u Podešavanjima. U pregledu na PC-u `CLOUDANDBEAR_ON_BATTERY=1` glumi laptop na bateriji. Ako laptop ipak zapne, isključi animaciju u Podešavanjima (ili postavi `static` u servisu). Na laptopu nije probano. Vektorska verzija ostaje kao rezerva u `Views/WallpaperVectorView` (ne koristi se).
2. **Prozori** (`WindowHost`): z-redosled, fokus, pomeranje, promena veličine, minimizuj / maksimizuj / zatvori
3. **Traka** (po uzoru na Windows 11, vidi odeljak [Traka](#traka)): Start i aplikacije na sredini, sistemska oblast i sat desno. Oblačići su iznad dugmadi (uz kursor bi progutali prvi klik). **Zvuk** ide preko PipeWire-a (`wpctl` i `pw-dump`, `PipeWireAudioService`), a kad on ne radi preko ALSA-e (`amixer`, `AlsaAudioService`: prva kartica sa kontrolom Master, pa PCM, Speaker, Headphone, jačina po uhu). Klizač je u brzim podešavanjima (strelice po 5 %, utišavanje, Escape zatvara), sa izborom izlaza kad ih ima više; tasteri za glasnije, tiše i utišaj rade uvek, i na zaključanom ekranu (korak 5 %, kratko obaveštenje); brze promene klizača se spajaju; promena iz `alsamixer`-a se vidi za 10 sekundi; bez kartice ikona je bleda i piše zašto. **Ikona mreže** pokazuje stanje (`NetworkStatus` iz `nmcli device status`, za Wi-Fi i jačina iz spiska mreža bez novog skeniranja): utikač za žičnu vezu (ima prednost), Wi-Fi lukovi po signalu (67 % i više ceo znak, 34 % srednji, ispod slab), žuto precrtano bez veze, žuto i kad NetworkManager javi "bez interneta" (local only / site only), a samo bledo dok se povezuje ili kad se stanje ne zna (nema nmcli-ja ili NetworkManager ne vodi nijedan adapter, na primer kad žičnu vezu vodi `/etc/network/interfaces`). Oblačić pri zadržavanju kaže ime veze i signal. Osvežava se na 10 sekundi i odmah posle povezivanja ili prekida iz aplikacije Mreža. Provereno headless i u VM-u na Debianu 13 (žična veza, prekid i ponovno povezivanje preko pravog `nmcli`-ja); Wi-Fi na pravom hardveru nije probran.
4. **Preklopi**: pokretač (na sredini iznad trake; pretraga, naše aplikacije i instalirani Debianovi programi, spisak skroluje; red za napajanje: Zaključaj, Restartuj i Isključi sa potvrdom), brza podešavanja, obaveštenja sa kalendarom, meni aplikacije, obaveštenje (toast iznad trake, nestaje posle 6 s ili na klik), prebacivač prozora (Alt+Tab)
5. **Zaključani ekran**: preko svega; prozori i traka se sakrivaju (sadržaj se ne čita kroz zaključan ekran), a pozadina ostaje. Vidi odeljak Zaključani ekran.
6. **Kursor miša** (Avalonia ga na uređaju ne crta; crta ga `DesktopView`)

## Raspored u stilu ML4W (2026-12-02)

Od 2026-12-02 glavni ekran nema traku preko cele širine, nego tri **plutajuće pilule** (uzor ML4W OS, vidi `docs/DIZAJN-ML4W.md`):

- **Statusna pilula gore** na sredini (`PanelView` u režimu `Status`): izabrano okruženje (ikona i naziv), skrivene ikone, raspored tastature, mreža, zvuk i baterija (brza podešavanja) i sat sa datumom. Visina 44, zaobljenje 14, 16 od gornje ivice.
- **Dok okruženja levo** (`DockView`): vidi odeljak ispod. Širina 72, zaobljenje 16, 16 od leve ivice.
- **Dok programa dole** na sredini (`PanelView` u režimu `Dock`): Start, zakačeni i otvoreni programi, kao ranije u traci (isto ponašanje: klik, srednji klik, desni meni, crtice). Visina 60, zaobljenje 16, 16 od donje ivice.
- **Radna površina prozora** je ono što ostaje između njih: na 1280×720 je to `(96, 68, 1168, 568)` (levo 16 + 72 + 8, gore 16 + 44 + 8, dole 8 + 60 + 16, desno 16). Maksimizovan prozor, novi prozori i spoljni programi poštuju je. `DesktopView.UpdateLayoutMetrics` je meri (`Workspace`) i javlja `DesktopViewModel.SetWorkArea`.
- **Iznad pilula** (`Overlay`): pokretač stoji odmah iznad doka programa, a brza podešavanja, kalendar, skrivene ikone, diskovi i obaveštenja otvaraju se ispod statusne pilule; meniji dugmadi stoje iznad doka. Preko celog ekrana (video) sve tri pilule se skrivaju.
- **Bočna traka** (`QuickSettingsView`, otvara se dugmetom mreža-zvuk-baterija u statusnoj pilulici ili Ctrl+Alt+A): fioka od 420 px uz desnu ivicu, između statusne pilule i doka programa, neprozirna (providna bi pokazivala prozore ispod, a blur nemamo). Gore naslov "Cloud & Bear" sa datumom, red sa četiri dugmeta (Tema, Boja i Prečice još ne rade i prigušena su; Snimak zatvara traku i otvara biranje dela ekrana), red sa tri koja rade (Podešavanja, Sistem, Zaključaj), pa pločice (Wi-Fi, Bluetooth, Ne uznemiravaj, Animacija, Zaključaj) i sekcije sa akcentnom crtom i strelicom: **Zvuk** (klizač, izlazi) i **Svetlina** (klizač, filter plave svetlosti: još ne radi) otvoreni, **Izgled** (pozadina, providnost, zamućenje, providna ivica) i **Sistem** (igrački režim, ispis sistema) skupljeni i označeni "uskoro". Podnožje (baterija, zupčanik) je uvek vidljivo, a sadržaj između skroluje.
- **Birač pozadine** (`WallpaperPickerView`, Ctrl+Alt+W ili "Izaberi" u sekciji Izgled bočne trake): fioka od 420 px sa leve strane, desno od doka okruženja, mreža sličica u dve kolone (176×99, zaobljenje 10): izabrana ima akcentni okvir i kvačicu, lebdenje svetliji okvir; klik odmah primenjuje i pamti izbor (`DesktopSettings.Wallpaper`, `null` = medved). Ponuda (`WallpaperCatalog`): **Medved** (animacija iz sličica, ili statična kad je animacija isključena), četiri pozadine koje pravimo sami u kodu (**Noć**, **Zora**, **Magla**, **Ugalj**: preliv boja našeg izgleda sa sjajem, `WallpaperImages.Generate`, 960×540) i slike iz foldera `/usr/share/backgrounds/cloudandbear` i `~/Pictures/Wallpapers` (jpg, png, webp, bmp; najviše 60; sličice se čitaju u pozadini). Izabrana pozadina koja nije medved je uvek statična; slika koja se ne čita ili je obrisana znači medveda. Staklo pilula prati novu pozadinu odmah, a drugi monitor dobija istu. Nema još: nasumična pozadina, automatska promena, efekti, izbor preko celog ekrana (karusel), prava pozadina iz paketa.
- **Meni napajanja** (Ctrl+Alt+P ili dugme napajanja na desnom kraju statusne pilule): uska zaobljena pilula (zaobljenje 40, dugmad 50 px, uzor ML4W) uz desnu ivicu, vertikalno na sredini, sa pet dugmadi: **Zaključaj**, **Mirovanje** (zaključa pa uspava), **Odjava** (izlaz u konzolu, kao Ctrl+Alt+Q), **Restartuj** i **Isključi**. Restart, isključivanje i odjava traže potvrdu: dugmad se zamene pitanjem sa "Da" i "Ne" (isto pitanje kao u pokretaču, sa upozorenjem o nesačuvanim izmenama); zatvaranje menija (Escape, klik van) poništava pitanje. Pokretač zasad zadržava svoj red napajanja. Tooltip dugmadi statusne pilule stoji ispod nje, ne uz kursor.
- **Drugi monitor** zasad zadržava staru traku preko cele širine (`PanelMode.Full`, visina 48); pilule su samo na glavnom ekranu.
- **Staklo** (`Glass.cs`: `GlassSource`, `GlassLayer`): pozadina pilula (statusna, dok programa, dok okruženja) je zamućen isečak pozadine ispod njih, sa providnom bojom preko (`GlassTintBrush`, oko 60 %) i ivicom od 1 px. Pravi blur po kadru ne radimo (DRM crta softverski); umesto toga `GlassSource` svaku sliku pozadine (`WallpaperView.Shown`, i svaku sličicu animacije) jednom smanji 16 puta (sa istim tamnim slojem kao pozadina), a svaka pilula crta svoj isečak te male slike uvećan glatkim filterom. To može jer ispod pilula nikad nema prozora. Bočna traka i meni napajanja su zasad neprozirni (preko prozora); traka drugog monitora je puna boja.
- **Provereno** (2026-12-02): headless (854 provere, geometrija prilagođena pilulama, dva ekrana, uzak ekran) i snimci `snapshots/dok-*.png` (`dotnet run --project tools/CloudAndBear.Snapshot -- snapshots 1280x800 1920x1080 --dok`: po okruženje, pokretač, brza podešavanja, kalendar). **Na laptopu** (ISO iz workflow-a ISO, instalirano, 2026-12-02): Marko javlja da sve radi i da se desktop diže; pojedinosti (mirovanje, procesor sa animiranom pozadinom, meni napajanja, birač pozadine) nisu posebno zabeležene. U VM-u nije probano.

## Traka (do 2026-12-02, sada dok programa dole)

Po uzoru na Windows 11 (2026-11-29), u bojama našeg izgleda. Ponašanje dugmadi i dalje važi za dok programa; mesta (sredina, sat desno) važe samo na drugom monitoru.

- **Sredina:** Start (pokretač), pa zakačene i otvorene aplikacije. Dugme je samo ikona, naslov je u oblačiću. Crtica ispod ikone: siva znači otvorena (šira kad ima više prozora), duža narandžasta aktivna.
  - Klik pokreće zakačenu, umanjuje i vraća jedini prozor, a kad ih ima više nudi izbor (sa zatvaranjem).
  - Srednji klik otvara još jedan prozor, a desni meni: novi prozor, "Zakači na traku" / "Otkači sa trake", zatvaranje. Iz pokretača se kači desnim klikom.
  - Zakačeni se pamte u podešavanjima (`PinnedApps`); podrazumevano Fajlovi, Firefox ESR (kad je instaliran), Terminal, Uređivač teksta i Podešavanja.
  - Prozor spoljnog programa ide pod dugme tog programa i dobija njegovu PNG ikonu (`app_id` prozora se traži u `.desktop` fajlovima).
  - Kad ne staju, sredina se pomera ulevo i skroluje točkićem.
- **Desno:** `^` skrivene ikone (USB diskovi, Bluetooth), raspored tastature, jedno dugme za mrežu, zvuk i bateriju (brza podešavanja, Ctrl+Alt+A) i sat sa datumom (obaveštenja i kalendar, Ctrl+Alt+N), uz koji stoji broj neviđenih obaveštenja.
- **Brza podešavanja:** pločice Wi-Fi (uključuje i isključuje radio preko `nmcli`; bez Wi-Fi adaptera je "Mreža" i otvara aplikaciju), Bluetooth, Ne uznemiravaj i Zaključaj; strelica uz pločicu otvara aplikaciju. Ispod su svetlina, jačina i izlaz zvuka, a na dnu baterija (otvara Sistem) i Podešavanja.
- **Obaveštenja i kalendar:** poslednjih 50, uklanjanje jednog ili svih. "Ne uznemiravaj" sakriva ona koja niko nije tražio (disk, kraj fokusa); odgovori na radnju se i dalje vide, a poruke o jačini i svetlini se ne pamte. Kalendar počinje ponedeljkom, meseci se listaju, današnji dan je označen. **Fokus** (5 do 120 minuta) odbrojava i dok traje uključuje "Ne uznemiravaj".
- Klik na traku ne uzima tastaturu aktivnom prozoru; Escape ili klik van zatvara ono što je otvoreno iznad nje.
- **Drugi ekran:** kad je radna površina proširena, i monitor ima traku: Start, aplikacije i sat (bez ikona i brzih podešavanja, kao u Windows-u). Obe pokazuju sve prozore. Pokretač, kalendar, meniji i poruke stoje na ekranu na kom se poslednji put kliknulo, a tamo se otvaraju i novi prozori.
- **Ceo ekran:** spoljni program koji ga zatraži (video u Firefoxu) prekriva ceo ekran na kom je, bez okvira i preko trake. Traka tog ekrana se vraća kad se otvori pokretač (Alt+F1) ili nešto iznad nje, i kad drugi prozor na njemu dođe napred; Alt+Dole vraća prozor. Rad na drugom ekranu video ne dira. Naše aplikacije nemaju ceo ekran.
- **Nije urađeno** (ima ga Windows): vremenska prognoza levo (traži spoljni servis), upravljanje muzikom i videom u brzim podešavanjima, obaveštenja i skrivene ikone drugih programa (traže D-Bus), drugi redosled prevlačenjem, sličice prozora.
- **Provereno** (2026-11-29): headless, i u VM-u (paket `+202611290801`) sa Firefoxom ESR: zakačen Firefox sa svojom ikonom, prozori pod njim, izbor između dva prozora, meni, brza podešavanja (žična veza), kalendar, Ctrl+Alt+A i Ctrl+Alt+N, kucanje posle zatvaranja. **Na laptopu** nova traka radi (potvrđeno ručno, 2026-11-29); Wi-Fi pločica, Bluetooth, baterija i svetlina nisu posebno potvrđeni.

## Dok i okruženja (samo izgled, 2026-12-02)

Uz levu ivicu glavnog ekrana, kao plutajuća pilula vertikalno na sredini između statusne pilule i doka programa: četiri okruženja (**DevOps**, **Cloud** za Cloud i Platform, **Network**, **Security**) i ispod njih programi izabranog okruženja. Radna površina prozora počinje desno od njega (`DockViewModel.Width` = 72, vidi i raspored iznad). Preko celog ekrana (video) dok se skriva kao i ostale pilule.

- **Okruženje** (`DockEnvironmentViewModel`): ikona (`Icons.EnvDevOps`, `EnvCloud`, `EnvNetwork`), naziv ispod, broj otvorenih prozora u uglu (vidi se tek kad je veći od nule; kod izabranog u akcentu). Izabrano ima svetliju pločicu, liniju akcenta levo i ikonu u akcentu.
- **Programi** (`DockAppViewModel`, samo ikona, naziv u oblačiću desno): DevOps Terminal, Kontejneri, Servisi, Uređivač teksta, Fajlovi; Cloud Kubernetes, Kontejneri, Terminal, Firefox, Uređivač teksta; Network Mreža, Terminal, Sistem, Servisi; Security Terminal, Servisi, Mreža, Kontejneri, Sistem, Podešavanja (u njima je kartica "Bezbednost"; `lynis` ispis dolazi sa slojem 4 iz `docs/SIGURNOST.md`). Neinstalirani se preskaču. Klik otvara program.
- **Izgled po okruženju** (2026-12-04, probna verzija): DevOps ostaje narandžast sa izabranom pozadinom; Cloud je plav (`#38BDF8`, pozadina `oblak`), Network tirkizan (`#2DD4BF`, `mreza`), Security ljubičast (`#A78BFA`, `stit`). Boja se menja u resursima pogleda (`DesktopView.ApplyAccent`), pozadine okruženja su prelivi iz koda i nisu u biraču. Raspored prozora po okruženju postoji samo kao predlog na snimcima (`tools/CloudAndBear.Snapshot --dok`); aplikacija prozore ne ređa. Na uređaju još nije.
- **Još nije:** razdvajanje prozora po okruženju (svi prozori su i dalje zajednički, a broj uz okruženje je za sada samo prikaz), prebacivanje tasterima, pamćenje izbora, kačenje i otkačivanje programa, dok na drugom monitoru, kartica u Podešavanjima.
- **Snimci:** `dotnet run --project tools/CloudAndBear.Snapshot -- snapshots 1280x800 --dok` pravi `snapshots/dok-devops-*.png`, `dok-cloud-*.png`, `dok-network-*.png` i `dok-security-*.png`.
- **Provereno** (2026-12-02): 17 headless provera (raspored, četiri dugmeta, izbor, programi po okruženju, broj prozora, otvaranje programa) i snimci; postojeće provere radne površine su prilagođene doku. Na uređaju još nije.

## Desni klik

Kao u Windows-u (2026-11-29): meni se otvara od miša nadole i udesno, a uz ivicu na drugu stranu; Escape ili klik pored ga zatvara, a drugi desni klik ga seli.

- **Prazan desktop:** Otvori Terminal, Fajlovi, zaustavljanje ili pokretanje animacije pozadine, Podešavanja i Zaključaj.
- **Fajlovi, na stavci** (ona postaje izabrana): Otvori, Iseci, Kopiraj, Preimenuj, U korpu, Obriši trajno. U korpi: Vrati, Obriši trajno, Isprazni korpu.
- **Fajlovi, prazan prostor:** Nova fascikla, Nalepi, skriveni fajlovi. Stavka koja sada ne može je siva.
- Spoljni programi (Chrome, Firefox) crtaju svoje menije.
- **Nije urađeno:** meni u uređivaču teksta i Terminalu, ikone na desktopu (pa ni "novo" i "sortiraj"). Isti meni otvaraju i taster "meni" i Shift+F10 (u Fajlovima za izabrani red, bez prozora meni desktopa).
- **Provereno** (2026-11-29): headless, i u VM-u (paket `+202611291432`, probni miš): meni desktopa i njegovo otvaranje u uglu, Fajlovi iz menija, meni fajla, kopiranje, meni praznog prostora i nova fascikla sa unosom imena. **Na laptopu još nije.**

## Izgled "Čuvar oblaka" (2026-11-22)

Tokeni u `Theme/Tokens.axaml` izvedeni iz pozadine i loga: tamnoplava noć (`Background #0A1420`, `Surface #0E1B2A`, `SurfaceRaised #15263A`, `Border #25405E`), **narandžasti akcenat** iz loga (`#FF7A1A`, malo svetliji od logoa #FF6A0E zbog tamne podloge), tekst `#E8EEF4` / prigušen `#8DA2B7`. Značenje boja: narandžasta = aktivno ili glavno (linija na naslovu aktivnog prozora, linija ispod aktivnog zadatka, glavno dugme, izabrana stavka u pokretaču, kursor terminala, okvir fokusa); plava (`Selection #2D4C70`) = izbor u listama; crvena (boja munje) samo upozorenje i opasnost; zelena ispravno; žuta oprez. Obično dugme i polje za unos su u bojama teme (Fluent resursi `ButtonBackground*`, `TextControlBackground*` u tokenima), okvir fokusa (`SystemControlFocusVisualPrimaryBrush`) je narandžast. Bez senki i prozirnosti prozora: DRM crta softverski, a pozadina se stalno menja.

## Ulaz

- Tastatura (korak 4 vodiča): Alt+F1 pokretač, Alt+Tab / Alt+Shift+Tab prozori, Alt+F4 zatvori, Alt+Gore / Alt+Dole maksimizuj / vrati / minimizuj, Alt+Shift+strelice pomeri, Alt+Ctrl+strelice veličina. Za pregled na Windowsu postoje Alt+F6 i Alt+W (Windows hvata Alt+Tab i Alt+F4). Ctrl+Alt+L zaključava ekran, Ctrl+Alt+A otvara brza podešavanja, Ctrl+Alt+N obaveštenja i kalendar, Ctrl+Alt+Q izlazi u konzolu (radi i zaključano). Print Screen bira deo ekrana za snimak (`SnipOverlay`, kao u Windowsu i Ubuntuu): ekran se zamrzne i zatamni (meniji ostaju na slici), mišem se prevlači pravougaonik, puštanje dugmeta čuva isečak, a Escape ili desni klik odustaju; Shift+Print Screen snima ceo ekran odmah. Slika (sa spoljnim programima, bez pokazivača miša) ide u `~/Pictures/Snimci/Snimak GGGG-MM-DD ČČ-MM-SS.png` i kao `image/png` u međuspremnik spoljnih programa (Ctrl+V u Firefoxu), a obaveštenje kaže gde je. Dok je ekran zaključan ne radi, a zaključavanje prekida biranje. Headless provereno 2026-12-19. Na uređaju (paket `+202612190541`, 2026-12-19): biranje pravi ispravan isečak (964×437, bez zatamnjenja i pokazivača) i lepi se u Firefox sa Ctrl+V; Shift+Print Screen u toj verziji nije proban (u `+202612190522` je snimak celog ekrana nastao). Super prečice (uzor ML4W): Super+Enter Terminal, Super+B Firefox, Super+E Fajlovi, Super+Q zatvori, Super+F ceo ekran, Super+M maksimizuj, Super+T slaganje, Super+Tab sledeći prozor, Super+strelice fokus po smeru, Super+Shift+strelice veličina, Super+W karusel, Super+Ctrl+W birač pozadine, Super+Ctrl+Enter pokretač, Super+Ctrl+S brza podešavanja, Super+Ctrl+C kalendar, Super+Ctrl+P napajanje, Super+Ctrl+L zaključaj, Super+1 do 6 okruženje u doku (vidi `docs/DIZAJN-ML4W.md`). Aktivan prozor uvek drži tastaturu: klik na traku ili na dugme prozora je ne uzima (`KeyboardStays`), a tasterom Tab se do dugmadi i dalje stiže. Traka sa ikonama i tastatura posle dugmadi provereni su headless i u VM-u sa Firefoxom ESR (2026-11-29, paket `+202611290726`); na laptopu još nisu.
- **Osnove kao u drugim distribucijama (2026-12-19):**
  - **Obaveštenja programa:** desktop je servis `org.freedesktop.Notifications` na sesijskoj D-Bus magistrali (`Services/DBusNotificationServer`, biblioteka Tmds.DBus.Protocol), pa poruke programa (preuzimanje u pregledaču, pošta, `notify-send`) postaju obaveštenja desktopa: "Program: naslov — tekst", bez oznaka, najviše 240 znakova, ostaju u spisku iznad sata i poštuju "Ne uznemiravaj". Samo tekst: bez dugmadi i slika. Paket zato traži `libnotify4`. Provereno na uređaju probnim programom (`Probe.Linux --notifications`) i `busctl`-om; u samom desktopu na uređaju još nije.
  - **Tasteri za muziku:** pusti ili pauziraj, sledeća, prethodna i stani idu programu koji pušta, preko MPRIS-a (`Services/MprisMediaPlayers`); ako nijedan ne pušta, prvom prijavljenom, a ako ga nema piše "Nijedan program ne pušta muziku.". Rade i zaključano. Provereno na uređaju sa dva lažna plejera (radnju dobija onaj koji pušta).
  - **Spisak prečica:** prozor "Prečice" (`ShortcutsViewModel`, `ShortcutsView`) otvaraju dugme u bočnoj traci i Super+Ctrl+K. Provera traži da svaki red spiska postoji u `DesktopShortcuts`.
  - **Filter plave svetlosti:** prekidač u bočnoj traci (Izgled) pali topao providan sloj preko cele slike (`NightLightLayer`, oko 16 % narandžaste), pamti se u podešavanjima, a snimak ekrana ga nema. To je sloj boje, ne promena gama krive: crna postaje blago smeđa.
  - **Pregledač:** paket preporučuje `firefox-esr` (ranije ga ništa nije povlačilo, pa uređaj instaliran iz paketa nije imao pregledač); PDF, video i muzika se otvaraju u njemu.
  - **I dalje ne postoji:** grafička kartica za programe (`linux-dmabuf`), svetla tema (odluka od 2026-11-22), štampa i skeniranje (CUPS nije instaliran), prevlačenje između programa, slika iz programa u međuspremnik desktopa, deljenje ekrana, kalkulator.
- Miš i touchpad: prevlačenje naslovne trake, promena veličine sa ivica. Sve mora da radi i **bez miša**; fokus uvek vidljiv.

## Odluke koje čekaju

1. ~~Traka~~ **odlučeno 2026-11-20: dole** (varijanta A): pokretač levo, otvoreni prozori u sredini, sistemska oblast i sat desno.
2. ~~Ton izgleda~~ odlučeno 2026-11-22: tamna tema "Čuvar oblaka" (vidi gore). Svetla tema ne postoji.
3. ~~Zaključani ekran i prijava~~ odlučeno 2026-11-22: zaključani ekran sa lozinkom naloga (vidi odeljak niže); prava prijava više korisnika nije deo ovoga.
4. ~~Terminal: biblioteka ili svoj emulator~~ odlučeno: svoj (vidi odeljak Terminal).

## Aplikacije i servisi

Aplikacija = ViewModel + View + servis. Servis je interfejs u `Services/` sa dve izvedbe: **Linux** (čita `/proc`, `/sys`, zove `nmcli` i `systemctl`) i **Fake** (izmišljeni podaci za pregled na Windowsu). `DesktopServices.Create()` bira: na Linuxu prave, drugde lažne. Zato se izgled dizajnira na PC-u bez Debiana, a na uređaju se ništa ne menja u pogledima.

| Aplikacija | Servis | Stanje |
|---|---|---|
| Sistem | `ISystemService` | gotovo: procesor, memorija, zauzeće diskova, baterija, podaci o računaru, restart / isključi / izađi u konzolu sa potvrdom |
| Servisi | `IUnitService` | gotovo: spisak servisa sa filterom (neuspeli prvi), dnevnik servisa od pokretanja, pokretanje, zaustavljanje, restart, uključivanje pri pokretanju (traži lozinku); servisi bez kojih desktop ne radi se ne gase |
| Mreža | `INetworkService` | gotovo: adapteri, Wi-Fi spisak, povezivanje sa lozinkom, prekid veze |
| Terminal | `ITerminalService` | gotovo: svoj emulator (xterm podskup), ljuska na pseudo-terminalu, izbor mišem, istorija, kopiranje i lepljenje |
| Kontejneri | `IContainerService` | gotovo: Docker spisak (stanje u boji), start / stop / restart, brisanje sa potvrdom, poslednje linije ispisa |
| Kubernetes | `IKubeService` | gotovo, samo čitanje: konteksti, čvorovi, podovi svih namespace-ova (stanje u boji), greška klastera se prikazuje |
| Podešavanja | `ISettingsService`, `IKeyboardLayoutService` | gotovo: animirana ili statična pozadina (i pauza na bateriji), rasporedi tastature (svi iz xkeyboard-config-a, najviše 4), automatsko zaključavanje (nikad, 5, 10, 15, 30 min), napajanje (crn ekran, mirovanje na bateriji i na struji, poklopac laptopa, taster za napajanje), ekran (razmera 100 do 300 %, rezolucija i osvežavanje ekrana računara i spoljnog monitora; oba vidi `docs/DEVICE.md`), pristupačnost (veličina teksta i kursora), brzina dvoklika, nalozi i SSH (uz svaki nalog prekidač "Docker (root)": grupa se ne daje sama, vidi `docs/SIGURNOST.md`), **bezbednost** (semafor zaštite, samo čitanje: zaštitni zid, AppArmor, zakrpe, šifrovanje diska, SSH, Secure Boot, jezgro, grupa `docker`; `ISecurityService`, `LinuxSecurityService` čita `systemctl`, `/sys`, `/proc`, `/etc`, `findmnt` i `lsblk` bez posebnih prava, "Proveri ponovo", uz žuto i crveno stoji naredba koju treba ukucati u Terminalu), zaključan pri pokretanju, "Zaključaj sada", datum i vreme (`ITimeService`: zona, vreme preko mreže; oblik sata i datuma) |
| Uređivač teksta | `TextFiles`, `Editing/TextBuffer` | gotovo: vidi odeljak Uređivač teksta |
| Slike | `ImageFiles` | gotovo: PNG, JPEG, GIF (prva sličica), BMP, WebP; listanje fascikle, uvećanje, pomeranje mišem, okretanje (samo prikaz), orijentacija fotografija iz EXIF-a |
| Zaključani ekran | `IAuthService` | gotovo: lozinka naloga preko PAM-a (Linux) ili izmišljena "bear" (PC) |
| Prvo pokretanje | `IAccountService`, `ISettingsService` | gotovo: dobrodošlica, tastatura, lozinka naloga (`pkexec` + skripta), kraj |

Linux izvedbe Sistema i Mreže su prenete iz starog `gui/` (koji je radio na laptopu i u VM-u), ali u ovom projektu još nisu pokrenute na Debianu; to se proverava kad bude `CloudAndBear.Device`. Terminal je proveren na pravom Linuxu (vidi niže). Kontejneri i Kubernetes su preneti iz istog starog koda i provereni bez Debiana: `DockerEngineService` protiv lažnog Docker Engine API-ja na unix soketu (isti HTTP kod kao pravi: okviri ispisa, 304, 404/409 sa porukom Dockera, nema soketa), `KubectlService` protiv lažnog kubectl-a sa JSON-om kakav kubectl vraća (CrashLoopBackOff, Terminating, Completed, SchedulingDisabled...) i protiv pravog `kubectl.exe` (konteksti iz kubeconfig-a, poruka kad klaster ne odgovara). Nije proveren protiv pravog Docker-a i klastera.

## Zaključani ekran

Ctrl+Alt+L, "Zaključaj" u pokretaču i u brzim podešavanjima, "Zaključaj sada" u Podešavanjima, automatski posle mirovanja ili pri pokretanju (Podešavanja). Ekran: veliki sat, datum, kartica sa nalogom, poljem za lozinku (oko za prikaz lozinke), porukom o grešci i oznakom rasporeda tastature (klik menja, kao Alt+Shift). Pozadina ostaje, a prozori i traka se sakrivaju; dok je zaključano ne rade prečice desktopa (osim Ctrl+Alt+Q), a Tab ostaje na kartici.

- **Ko se prijavljuje:** nalog pod kojim radi desktop (na uređaju `cloudandbear`). Nema više korisnika: desktop je jedan proces jednog naloga, pa ovo je zaključavanje, ne prijava sa izborom korisnika.
- **Provera lozinke:** `PamAuthService` preko `libpam` (servis `cloudandbear-lock`, `deploy/cloudandbear-lock.pam`). Radi bez root prava jer `pam_unix` za sopstveni nalog zove `unix_chkpwd`. Servis ne sme da dobije `NoNewPrivileges`.
- **Bez izlaza nema zaključavanja:** zaključava se samo ako nalog ima lozinku (`passwd -S` kaže P). Inače obaveštenje kaže "postavi je komandom passwd". Servisni nalog je u `cloudandbear.sysusers` bez lozinke, pa se zaključavanje uključuje tek kad se lozinka postavi: u ekranu prvog pokretanja (vidi niže) ili rukom (`sudo passwd cloudandbear`).
- **Provereno:** 17 headless provera (zaključavanje, prečice dok je zaključano, pogrešna i tačna lozinka, nalog bez lozinke), a `PamAuthService` na pravom Linuxu (Ubuntu u WSL-u): nalog sa lozinkom, pokrenut bez root prava, prihvata tačnu a odbija pogrešnu i praznu, nalog bez lozinke se ne zaključava. U VM-u (Debian 13, 2026-11-27): Ctrl+Alt+L, pogrešna i tačna lozinka, Alt+F1 blokiran, i "zaključan pri pokretanju". **Nije probano** na laptopu.
- **Ograničenja:** nema odloženog pokušaja na strani desktopa (PAM sam usporava pogrešne pokušaje); lozinka kratko živi kao .NET string u memoriji; ako neko ima root na konzoli, Ctrl+Alt+Q i dalje izlazi iz desktopa (zaključavanje štiti od prolaznika, ne od vlasnika računara).

## Prvo pokretanje

Prikazuje se jednom: dok ne postoji `/var/lib/cloudandbear/settings.json` (u pregledu na PC-u samo uz `CLOUDANDBEAR_FIRSTRUN=1`; obriši fajl da se prikaže ponovo). Preko celog ekrana, kao zaključani ekran (prozori i traka se sakrivaju, prečice ne rade osim Ctrl+Alt+Q). Koraci: dobrodošlica, raspored tastature (spisak sa probnim poljem za č ć š đ ž, primenjuje se odmah), lozinka naloga (samo ako je nalog nema; bar 6 znakova, "Preskoči" je dozvoljeno), kraj (saveti, "Otvori mrežu", "Počni"). Pri kraju se upisuje fajl sa podešavanjima. Ima prednost nad "zaključan pri pokretanju".

- **Kako se postavlja lozinka bez root prava:** desktop zove `pkexec /usr/lib/cloudandbear/set-password` (`LinuxAccountService`), lozinka ide preko standardnog ulaza. Polkit pravilo (`org.cloudandbear.setpassword` u `cloudandbear-desktop.rules`) dozvoljava to samo nalogu `cloudandbear`, a skripta (`deploy/cloudandbear-set-password`, root, 755) proverava pozivaoca (`PKEXEC_UID`), odbija kad nalog već ima lozinku (kod 3) i kad je lozinka prekratka (kod 4). Zato ovo ne može da posluži za promenu postojeće lozinke (to je `passwd`, sa starom lozinkom).
- **Ako ne uspe** (nema `pkexec`, polkit odbije): ekran pokazuje poruku sa komandom `sudo passwd cloudandbear` (izlaz u konzolu Ctrl+Alt+Q), a "Preskoči" ostavlja nalog bez lozinke i zaključavanje isključeno.
- **Provereno:** 27 headless provera (koraci, prečice blokirane, provera lozinke, greška servisa, fajl se upisuje, nova lozinka važi na zaključanom ekranu, preskakanje, nalog koji već ima lozinku), a skripta i `LinuxAccountService` na pravom Linuxu (Ubuntu u WSL-u, nalog `cloudandbear` napravljen pa obrisan): pozivalac bez `PKEXEC_UID` ili root se odbija, prekratka lozinka, ispravna lozinka postaje P i PAM je prihvata kao običan korisnik, druga lozinka se odbija, dvotačka i razmak u lozinci rade. U VM-u (Debian 13, 2026-11-27) je ceo tok prošao preko tastature: koraci, srpska slova na SR-US, a `pkexec` sa polkit pravilom je postavio lozinku. Kad nalog već ima lozinku (posle `purge` pa instalacije), ima 3 koraka, a dobrodošlica pominje samo tastaturu (ispravljeno posle te probe). Na laptopu nije probano.

## Podešavanja

Pamte se u `/var/lib/cloudandbear/settings.json` (`SettingsService`, JSON; pokvaren ili nepostojeći fajl daje podrazumevana podešavanja; bez fajla, u pregledu na PC-u, ne pamti se ništa). Svaka promena se odmah primenjuje: `WallpaperView.Animated` prati `DesktopViewModel.AnimatedWallpaper` (uključeno u podešavanju i, ako je `PauseWallpaperOnBattery`, ne radi se na bateriji; stari fajl bez tog polja dobija pauzu uključenu), a automatsko zaključavanje meri mirovanje po unosu miša i tastature (`NotifyActivity`, `CheckIdle` jednom u sekundi; posle neuspelog pokušaja odbrojavanje kreće ispočetka). Raspored tastature se pamti posebno (`layout`). `CLOUDANDBEAR_WALLPAPER=static` u servisu ima prednost nad podešavanjem.

**Datum i vreme** nisu u fajlu desktopa nego u sistemu: `timedatectl` (`LinuxTimeService`). Zona se bira samo sa spiska `list-timezones` i odmah važi i za sat u traci; polkit pravilo to dozvoljava bez lozinke. Ručno podešavanje sata nije urađeno (vreme stiže preko mreže).

## Terminal

Odluka (2026-11-21): **svoj emulator**, bez biblioteke. Razlog: nema spoljnih zavisnosti, radi isto na PC-u i na DRM uređaju, a ceo skup sekvenci koji DevOps alati koriste je mali i proverljiv.

- `Terminal/TerminalEmulator.cs` čita bajtove (UTF-8, ESC, CSI, OSC) i menja `TerminalScreen` (mreža ćelija, kursor, oblast skrolovanja, alternativni ekran, istorija 3000 redova). Podržano: boje 16/256/prave, podebljano, kurziv, podvučeno, obrnuto, zatamnjeno, precrtano, DEC grafika, široki znaci, tabulatori, ubaci/briši red i znak, pomeranje kursora, DEC režimi (kursor, strelice, bracketed paste, alt ekran 47/1047/1049), naslov (OSC 0/2), odgovori na upite (pozicija kursora, vrsta terminala).
- `Terminal/PtyTerminalService.cs` (Linux): pseudo-terminal preko `posix_openpt`; ljuska se pokreće sa `sh -c 'exec setsid -c ...'` pa dobija kontrolni terminal (kontrola poslova, Ctrl+C). Zatvaranje prozora ubija ljusku i njene programe.
- `Terminal/FakeTerminalService.cs` (Windows pregled): mala izmišljena ljuska sa komandama `help ls colors unicode kubectl get pods ...`.
- `Views/TerminalControl.cs` crta ćelije; okviri i blokovi (U+2500–U+259F, osim dvostrukih linija) se crtaju linijama da se spajaju bez rupa.
- **Miš za programe (2026-11-22):** kad program zatraži praćenje miša (htop, k9s, vim, mc, nano, `less --mouse`), klikovi, prevlačenje i točkić idu njemu: režimi 1000 (klikovi), 1002 (i prevlačenje), 1003 (i pomeranje), oblici SGR 1006, urxvt 1015 i stari X10 (do kolone 223); Ctrl, Alt i Shift se javljaju. **Shift zaobilazi program** i bira tekst kao u xterm-u (Shift+prevlačenje, Shift+srednji klik lepi). Nekoliko uključenih režima važi kao najjači, a isključen jedan ne gasi ostale. Dok program prati miša kursor je strelica. Javljanje fokusa (1004) radi (`ESC [ I` i `ESC [ O`). Na alternativnom ekranu bez praćenja miša (less, man) točkić šalje strelice (3 po podeoku), a na običnom ekranu skroluje istoriju. `MouseEncoder` je čista logika u `Terminal/`.
- Prečice terminala: Ctrl+Shift+C kopira, Ctrl+Shift+V i Shift+Insert lepe, srednji klik lepi poslednji izbor, Shift+PageUp/PageDown i točkić skroluju istoriju. Prečice desktopa (`DesktopShortcuts`) terminal ne guta.

**Proveren** na Linuxu (Ubuntu 26.04 u WSL-u): bash, prompt u boji, `ls --color`, UTF-8, promena veličine (SIGWINCH), `jobs`, Ctrl+C, upit pozicije kursora, `less`, `vim`, `top` (alt ekran, povratak glavnog ekrana), `exit`, ubijanje programa pri zatvaranju, a od 2026-11-22 i miš (vidi niže). **Nije urađeno:** ponovno prelamanje redova pri promeni širine, OSC 8 (linkovi) i OSC 52, ligature. **Na Debianu** treba font: paket `cloudandbear-desktop` mora imati zavisnost `fonts-dejavu-core` (terminal traži "Cascadia Mono, DejaVu Sans Mono, Consolas"); na slici nema drugog GUI-ja, pa se font ne podrazumeva.

## Uređivač teksta

Odluka (2026-11-28): **svoj uređivač** (`Views/TextEditorControl`), ne Avalonia `TextBox`: on posle svakog slova meri ceo tekst (izmereno oko 60 ms po slovu na 2000 redova, 150 ms na 5000), a naš crta samo vidljive redove (oko 18 ms po slovu sa crtanjem na 40000 redova na PC-u).

- `Editing/TextBuffer.cs`: redovi, kursor, izbor, poništavanje (po rečima), uvlačenje (razmaci ili tabulator prema fajlu), pretraga i zamena. Bez crtanja, pa se proverava nasumičnim radnjama.
- Fajlovi (`Services/TextFiles.cs`): UTF-8, do 5 MB; kraj reda (LF ili CRLF) i BOM se čuvaju. Upis ide prvo u pomoćni fajl pa u sam fajl, pa vlasnik, dozvole i veze ostaju. Ako je fajl na disku u međuvremenu promenjen, pita se pre prepisivanja. Binarni i tuđi zapisi se ne otvaraju.
- Prečice: Ctrl+S, Ctrl+Shift+S, Ctrl+N, Ctrl+O, Ctrl+F (i Ctrl+H), F3 i Shift+F3, Ctrl+Z, Ctrl+Y, Ctrl+A/C/X/V, Tab i Shift+Tab, Ctrl+strelice po rečima. Međuspremnik deli sa terminalom.
- **Nesačuvane izmene:** zatvaranje prozora pita (Sačuvaj, Odbaci, Odustani), naslov ima tačku, a restart i isključenje to pominju u potvrdi. Ctrl+Alt+Q, nadogradnja desktopa i nestanak struje ih gube (nema automatskog čuvanja).
- **Nije urađeno:** bojenje sintakse, prelamanje dugih redova, više dokumenata u jednom prozoru, sistemski fajlovi (za njih `sudo nano` u Terminalu).

Otvaranje: dvoklik ili Enter u Fajlovima otvara sliku u Slikama, a ostalo u uređivaču; poznate vrste koje desktop ne ume (PDF, arhive, video...) dobijaju poruku. Već otvoren fajl samo dolazi u prvi plan.

## Redosled izgradnje (predlog)

1. ~~Okvir: `WindowHost` + `WindowFrame` sa lažnim sadržajem~~ (gotovo, vodič koraci 1).
2. ~~Traka + pokretač + tastatura~~ (gotovo, koraci 2–4).
3. ~~Sistem i Mreža~~ (gotovo, servisi Linux + Fake).
4. ~~Terminal~~ (gotovo).
5. ~~Kontejneri i Kubernetes~~ (gotovo).
6. ~~`CloudAndBear.Device`: DRM domaćin (ulaz, kursor, servisi) i provera na Debianu u VM-u~~ (gotovo, vidi `docs/DEVICE.md`).
7. ~~Izgled "Čuvar oblaka", zaključani ekran, Podešavanja, napajanje u pokretaču, obaveštenja, baterija u traci~~ (gotovo 2026-11-22; provereno headless, PAM u WSL-u i u VM-u na Debianu 13; na laptopu pokrenuto 2026-11-28).
8. ~~Ekran prvog pokretanja (tastatura, lozinka naloga)~~ (gotovo 2026-11-22; `pkexec` i polkit provereni u VM-u 2026-11-27).
9. ~~Provere u repozitorijum~~ (gotovo 2026-11-22: `tests/`, `run-checks.ps1`, 380 provera: Desktop 244, Terminal 57, Services 36, Device 43, plus probe na Linuxu).
10. ~~Paket `.deb`~~ (gotovo 2026-11-22: `package/`, vidi `docs/DEVICE.md`; pravi `apt install` proveren u kontejneru `debian:trixie`; instalacija, servis, ponovna instalacija i `purge` provereni u VM-u 2026-11-27; na laptopu nadogradnja preko apt-a 2026-11-28).
11. ~~Miš za programe u terminalu~~ (gotovo 2026-11-22; provereno headless i sa pravim `less --mouse`, `vim` i `nano -m` na pseudo-terminalu u WSL-u; `htop` proveren u VM-u 2026-11-27 pravim mišem: klik na karticu, točkić i klik na F10; `k9s` nije).
12. ~~Zvuk~~ (gotovo 2026-11-27; provereno headless i u VM-u na virtuelnoj AC97 kartici: tasteri, klizač mišem, utišavanje; na laptopu sa SOF karticom `sofhdadsp` zvuk se čuje, potvrđeno 2026-11-28).
13. Sledeće je "Plan: osnovna upotreba" ispod. Posle toga: više korisnika.

## Plan: osnovna upotreba (dogovoreno 2026-11-28)

Cilj: sve što je potrebno da se Debian sa ovim desktopom koristi svakodnevno. Svu grafiku desktopa pišemo sami. Redom, svaki korak se isporučuje paketom (workflow **Paket**, pa `apt upgrade`):

1. **Hardver laptopa:** ~~svetlina, USB diskovi, Bluetooth~~ (gotovo 2026-11-28; svetlina, USB disk, Bluetooth i zvuk preko Bluetooth slušalica potvrđeni na laptopu), po želji štampanje.
2. ~~**Programi preko apt-a:** nadogradnja i instalacija iz desktopa; terminal kao korisnik sa `sudo`~~ (gotovo 2026-11-28: aplikacija Programi i Terminal (sudo), provereni u VM-u; Programi i na laptopu). Od 2026-11-29 i **Instaler** za programe sa strane (`.deb` fajl, AppImage i arhive `.tar.gz` i `.zip`), vidi `docs/DEVICE.md`.
3. ~~**Sistem i fajlovi:** desktop kao korisnik računara, aplikacija Fajlovi, servisi i dnevnici, diskovi, datum i vreme.~~ (gotovo 2026-11-28, provereno u VM-u i na laptopu). Particionisanje i formatiranje diskova nije deo ovog koraka.
4. ~~**Naši grafički programi:** uređivač teksta, prikaz slika.~~ (gotovo 2026-11-28, provereno u VM-u i na laptopu)
5. **Debianovi grafički programi** (pregledač i drugi): desktop postaje Wayland kompozitor (prima prozore tuđih programa). Plan u `docs/KORAK-5.md`; faze 1 (terminal `foot`), 2 (Firefox ESR) i 3 (zvuk i sesija) prošle u VM-u 2026-11-28, a Firefox i zvuk i na laptopu. Skrol i video 1080p su tamo glatki, pa grafička kartica (faza 4) za sada nije potrebna.

**Pozadina (2026-12-04, zamenjuje ranije opise animacije, generisanih i planinskih pozadina):** animacija je uklonjena. U paketu je jedna slika (`Assets/wallpaper-bear.jpg`, kadar 143 ranije animacije, uvećan na 1920×1280), ista u svim okruženjima; birač i karusel nude nju i slike iz foldera (`/usr/share/backgrounds/cloudandbear`, `~/Pictures/Wallpapers`). Uklonjeni su prekidači "Animirana pozadina" i "Pauziraj na bateriji" i pločica "Animacija".
