# Plan: šta preuzimamo iz drugih distribucija za svakodnevnu upotrebu

Radni spisak. Marko pregleda druge sisteme (RHEL 10, zatim Fedora) i bira šta hoće u Cloud & Bear-u; ovde se beleži šta je
viđeno, šta je predloženo i šta je odlučeno. Sistemski deo RHEL-a (paketi, zaštita, `cloudandbear-tools`) je u
`docs/RHEL-POREDJENJE.md`; ovaj dokument je o **desktopu i svakodnevnoj upotrebi**. Stanje C&B-a je u `docs/DESKTOP.md`.

Uzori se koriste za raspored i ponašanje, u izgledu C&B-a, ne kao kopija tuđeg sistema.

## Stanje (2026-12-19)

- Marko je 2026-12-19 rekao da se radi sve iz plana, redom. Urađeno: (1) sat i ikone stanja u traci dole, meniji izlaze odozdo;
  (2) zaključan ekran se gasi posle 1 min; (3) profil napajanja (`IPowerProfileService`, `tuned-adm`, polkit
  `com.redhat.tuned.switch_profile`) u Podešavanjima i brzim podešavanjima, **na uređaju još neprovereno**; (4) snimak ekrana: izbor ostaje sa osam ručki i trakom Kopiraj / Sačuvaj / Otkaži (deo 1 iz
  odeljka "Snimak ekrana kao u Fedori"; alati za crtanje, izbor režima i snimanje videa ostaju). (5) podrazumevani programi po okruženju u
  doku: zamene (prva instalirana) i alati za terminal (`k9s`, `mtr`); Git, distrobox, CI/CD, Terraform, oscap i Cockpit još
  nemaju svoje dugme (traže folder, kutiju ili adresu), `firewall-config` namerno ne (firewalld je isključen). (6) Kalkulator
  i računanje u pretrazi pokretača (`Editing/Calc`). (7) Programi: kartice Istraži / Instalirano / Ažuriranja, vreme poslednje
  provere i dnevna tiha provera sa obaveštenjem (vidi `docs/DEVICE.md`); firmver, instalacija pri gašenju i baner ostaju.
  (8) Grupe u pokretaču (dugmad Sve / Razvoj / Sistem / Alati / Internet... ispod pretrage, instalirani programi po `Categories`
  iz `.desktop` fajla) i istorija međuspremnika na Super+V (poslednjih 20 tekstova, samo u memoriji, briše se pri zaključavanju).
  Nije urađeno: sopstveni folderi koje korisnik pravi prevlačenjem, slike u istoriji međuspremnika.
  (9) USB uz zaključan ekran: `usb-lock` + udev pravilo (novi USB interfejsi osim tastature, miša i razdelnika čekaju otključavanje);
  štampa: `cups` i `avahi-daemon` u `cloudandbear-tools`, odeljak Štampači u Podešavanjima (spisak, podrazumevani, probna strana);
  portali: `xdg-desktop-portal` + `-gtk` i `cloudandbear-portals.conf` (izbor fajla, izgled). **Sve iz (7)-(9) je provereno samo headless,
  na uređaju još ne.** Nije urađeno: sopstveni portal za snimak i deljenje ekrana (traži PipeWire tok iz kompozitora), dodavanje
  štampača sa drajverom iz Podešavanja (ide kroz CUPS na `localhost:631`), skeniranje, isključivanje USB blokade u Podešavanjima.
  (10) Dopune istog dana: firmver (`fwupdmgr get-updates --json`) u kartici Ažuriranja; slike (snimci ekrana) u istoriji
  međuspremnika, najviše 5; crtanje po izboru snimka (olovka, strelica, okvir, Ctrl+Z) koje ulazi u sliku; sopstvene grupe u
  pokretaču (desni klik na program: "U grupu ...", grupa Omiljeno, pamti se u `LauncherGroups`); portal za snimak ekrana
  (`org.freedesktop.impl.portal.Screenshot`, `cloudandbear.portal`). Headless provereno, na uređaju ne.
  Deljenje ekrana uživo (ScreenCast) je u međuvremenu urađeno (stavka 13). Automatsko zaključavanje i strana Napajanje su već postojali (plan je to pogrešno
  naveo kao da fale); **pre svake sledeće stavke proveriti u kodu i `docs/DESKTOP.md` šta već postoji**.
- **(11) Drugi monitor na istoj grafičkoj kartici (u radu, 2026-12-19).** Zahtev: desktop da vidi drugi monitor i da se, kao u
  Windows-u (Win+P), bira Proširi / Dupliraj / Samo glavni / Samo drugi. Nalaz na uređaju (PC: Ryzen 5 5500 bez
  ugrađene grafike, GTX 1650 na `nouveau`, `card0` sa priključcima `DVI-D-1` i `HDMI-A-1`): `MonitorTracker` traži spoljni
  monitor samo na kartici koja **nije** glavna (rešenje pisano za laptop), pa se monitor na drugom priključku iste kartice
  nikad ne uključi. Uz to matična ploča nema sliku na svojim izlazima (procesor nema grafiku): oba monitora moraju u
  karticu. Urađeno u kodu (headless provereno, **na uređaju još ne**): `MonitorTracker` uzima i drugi priključak glavne
  kartice (priključak ekrana računara se utvrđuje kod jezgra), `ExternalScreen` tada radi kroz otvoren fajl glavne kartice
  na slobodnom CRTC-u (bez potvrda prikaza, jer ih čita Avalonia); izbor Proširi / Dupliraj / Samo glavni ekran je u
  Podešavanjima i na Super+P (`MonitorOff` u podešavanjima). Nije urađeno: "Samo drugi ekran" (ekran računara se ne može
  ugasiti dok desktop radi) i raspored gore/dole.
- **(12) Sitnice iz spiska "ostaje" (2026-12-19, headless provereno):** `firefox-esr` je obavezna zavisnost paketa desktopa (uređaj ne
  instalira preporuke); USB blokada uz zaključan ekran se isključuje u Podešavanjima (`UsbBlockWhenLocked`, podrazumevano uključeno);
  snimak ekrana: dugme "Ceo ekran" i Ctrl+A šire izbor na ceo ekran. NVIDIA drajver: postoji `deploy/cloudandbear-nvidia.sh`, pokušaj
  na uređaju nije uspeo (ključ za Secure Boot nije upisan), vraćen `nouveau` (vidi `docs/DEVICE.md`).
- **(13) Deljenje ekrana uživo (2026-12-19).** `PipeWireCast` (Device) otvara tok `Video/Source` u PipeWire-u (BGRx, veličina ekrana
  računara, do 30 slika/s, slika se čita iz grafike kao za spoljni monitor) samo dok deljenje traje; `ScreenCastPortal` (Ui) je pozadinska
  strana `org.freedesktop.impl.portal.ScreenCast` na istoj vezi kao portal za snimak (CreateSession, SelectSources, Start, sesija sa
  Close/Closed); desktop pita korisnika ("X traži da deli ceo ekran": Odbij / Dozvoli), dok traje stoji oznaka "Ekran se deli" sa
  dugmetom Prekini, zaključavanje prekida. `cloudandbear.portal` i `cloudandbear-portals.conf` sada prijavljuju ScreenCast.
  Na uređaju 2026-12-19 (`0.2.0+202612191853`): portal je prijavljen i CreateSession / SelectSources / Close odgovaraju; nađeno da
  xdg-desktop-portal pri pokretanju desktopa krene pre nego što smo na magistrali i prijavi `AvailableSourceTypes=0`, pa ga desktop
  sada sam pokreće iznova čim preuzme ime (`DBusScreenshotPortal`).
  **Provereno na uređaju samo dopola:** proba `CloudAndBear.Device --cast-probe` je napravila čvor i `pw-cli` mu je pročitao format;
  da li program (Chrome) stvarno dobija sliku i da li portal prolazi kroz xdg-desktop-portal **nije probano**. Deli se uvek ceo ekran
  računara (bez izbora prozora ili drugog monitora), bez zvuka.
- (14) **Zatamnjenje pre gašenja ekrana i boja naglaska** (2026-12-20): ekran potamni 10 s pre gašenja zbog mirovanja
  (`IsScreenDimmed`, sloj `ScreenDimCover`; unos ga vraća i stiže do programa). Boja naglaska se bira u Podešavanjima
  (kartica "Izgled i pristupačnost", `AccentCatalog`, polje `Accent` u podešavanjima); okruženja Cloud, Network i
  Security zadržavaju svoju boju. Deljenje ekrana je potvrđeno na uređaju u Chrome-u (verzija `…1904`).
- (15) **GPU ubrzanje za programe** (`linux-dmabuf`, 2026-12-20): kompozitor nudi `zwp_linux_dmabuf_v1` verzije 4
  (opis formata kroz "feedback": ARGB/XRGB/ABGR/XBGR, modifikator "nije naveden" i linearan, uređaj = čvor za crtanje
  iste kartice). Slika programa se ne kopira: `GpuBuffer` nosi dmabuf, a `GpuDrawOperation` ga na niti crtanja uvozi
  kao EGL sliku i teksturu i crta Skijom (`src/CloudAndBear.Ui/Views/GpuSurfaceDraw.cs`). Bafer se programu vraća tek
  kad je sledeća slika prikazana. Snimak ekrana tada čita gotovu sliku ekrana (`FrameGrabber`), jer se takvi prozori ne
  mogu nacrtati u bitmapu. Prekidač "GPU ubrzanje programa" u Podešavanjima (važi za programe pokrenute posle);
  prva greška pri uvozu ga sama gasi i javlja. Na uređaju (GTX 1650, nouveau, `NV167`) probano pre paketa: protokol
  pravom `libwayland-client` (`tests/CloudAndBear.Probe.Wayland`, 176 provera) i uvoz gbm bafera kao teksture kroz EGL.
  **Nije probano:** crtanje kroz Skiju u samom desktopu, Chrome i Firefox, snimak ekrana sa takvim prozorom.
  Video formati sa više ravni (NV12) se ne nude.
- (16) **Zvuk: pojačanje i kartica u Podešavanjima** (2026-12-20): prekidač "Pojačanje preko 100 %" (`AudioBoost`) pomera
  kraj klizača i tastera za jačinu na 150 % (`wpctl set-volume -l 1.5`); isključivanje vraća jačinu na 100 %. Kartica
  "Zvuk" u Podešavanjima: izbor izlaza, izbor mikrofona, jačina i isključivanje mikrofona (`@DEFAULT_AUDIO_SOURCE@`).
  Na uređaju nije probano.
- (15a) **Ispravka GPU ubrzanja** (2026-12-20): Chrome se na uređaju rušio pri pokretanju ("bafer se ne može napraviti")
  jer pravi bafer bez izbora rasporeda memorije i javlja raspored drajvera (nouveau `0x300000000606014`), a mi smo
  primali samo "bez rasporeda" i linearni. Sada se prima svaki raspored za podržane formate, a odbijen bafer se upisuje u dnevnik.
- (17) **Kamera** (2026-12-20): program "Kamera" (grupa Alati) – živa slika preko V4L2 (`LinuxCameraService`: mmap, YUYV i
  MJPEG), "Slikaj" (i razmak) čuva PNG u `Pictures/Kamera`, podešavanja: izbor kamere i veličine slike, ogledalo, i sve
  što drajver nudi (svetlina, kontrast, zasićenje, ekspozicija, pojačanje, okretanje...), "Vrati podrazumevano".
  Kameru čita jedan program u jednom trenutku: zatvaranje prozora je oslobađa za pregledač, a zauzeta kamera se javlja
  sa razlogom. Čitanje je probano na uređaju (`CloudAndBear.Probe.Wayland --camera`): PlayStation Eye, 640×480 i
  320×240, oko 30 slika u sekundi, podešavanja se menjaju. Sam prozor na uređaju i kamera u Chrome/Firefox (čitaju
  `/dev/video0` direktno; nalog ima pristup) nisu probani. PlayStation Eye daje najviše 640×480 (veća rezolucija traži drugu
  kameru; MJPEG kamere do 1280 px rade istim kodom), a njena kontrola "Oštrina" sliku zamućuje: najoštrija je na 0.
  Softverska obrada u programu (`CameraImage`, 2026-12-20): smanjenje šuma (usrednjavanje mirnih delova kroz vreme,
  pokret se prepoznaje po okolini 3×3), izoštravanje 0..100 sa pragom za šum, fotografija uvećana do 2K (2560 px,
  bikubno). Pamte se u podešavanjima (`CameraSharpen`, `CameraDenoise`, `CameraPhotoWidth`). Probano na pravim slikama
  sa uređaja (obrada žive slike oko 5 ms, 2K fotografija oko 1 s). Ne važi u pregledaču: za to bi trebala virtuelna
  kamera (v4l2loopback). Podešavanja tipa "meni" (npr. frekvencija mreže) se ne nude.
- (18) **Izgled programa po uzoru na KDE (Fedora)** (2026-12-20, po Markovim snimcima Podešavanja, Fajlova i Uređivača):
  Podešavanja imaju bočnu traku sa pretragom i 14 strana sa ikonama i pokazuju jednu stranu odjednom sa naslovom
  (`SettingsView.OnePage`; pretraga traži i po tekstu strane); Fajlovi imaju bočnu traku "Mesta" sa ikonama do ivice
  prozora, polje sa putanjom i ravne alatke sa ikonom; Uređivač ima ravnu traku alatki sa ikonama. Novi stilovi:
  `Button.tool` (ikona iz `Tag`), `ListBox.side`, `Border.sidebar`, `Border.toolbar`, `Border.pathbar`. Boje i staklo
  ostaju C&B. Iste ravne alatke sa ikonama imaju i Bluetooth, Kontejneri, Kubernetes, Mreža, Servisi, Sistem, Slike i
  Softver. Meni programa (pokretač) je po uzoru na KDE meni: grupe sa ikonama u levoj koloni, programi desno, širina 600.
  U zaglavlju menija je ime korisnika, a grupa Omiljeno se vidi kao mreža velikih ikona (`IsLauncherGrid`). Fajlovi
  imaju dugme Ikone/Spisak: mreža velikih ikona, pamti se (`FilesIconView`). Instaler i Kamera imaju iste ravne alatke;
  Kalkulator ostaje tastatura sa dugmadima (tako je i u uzoru). Viđeno na snimcima provera, na uređaju ne.
- **(19) Ostatak plana (2026-12-20), headless provereno, na uređaju ne:**
  - Ažuriranja pri gašenju: prekidač u Podešavanjima (Napajanje), pomoćnik `cloudandbear-offline-update` sa polkit
    pravilom; pre gašenja ili restarta se instalira ono što čeka, uz ekran sa porukom.
  - Štampači: dodavanje nađenog štampača sa izborom drajvera (`lpinfo`, `lpadmin`), uklanjanje, skeniranje (`scanimage`)
    u `Pictures/Skenirano`.
  - Snimak prozora (Alt+Print Screen) i video snimak ekrana (Ctrl+Shift+Print Screen, `ffmpeg`, `Videos/Snimci`).
  - Prozori po okruženju: prozor se vidi samo u okruženju u kom je otvoren, Super+Shift+1…4 ga premešta, program otvoren
    drugde vodi u svoje okruženje; isključuje se u Podešavanjima (`WindowsPerEnvironment`).
  - Monitor iznad ili ispod ekrana računara (`MonitorVertical`, `ScreenArrangement.Stacked`).
  - Pokretač: grupe koje korisnik sam pravi (desni klik, "U novu grupu…", ime). Prevlačenje mišem nije rađeno.
  - Desni klik u Uređivaču (iseci, kopiraj, nalepi, izaberi sve, poništi, ponovi) i u Terminalu (kopiraj, nalepi).
  - Ikone na desktopu: sadržaj foldera `Desktop`, dvoklik otvara; sakrivaju se iz menija desktopa.
  - Uređivač: bojenje sintakse po nastavku fajla (`Editing/Syntax.cs`, red po red) i prelom dugih redova (dugme Prelom,
    pamti se). Više dokumenata već postoji kao više prozora (dugme Novo).
  - Brza podešavanja: šta se pušta i dugmad prethodno / pusti-pauziraj / sledeće (MPRIS).
  - Vreme u kalendaru za mesto iz Podešavanja (Open-Meteo; isključeno dok se mesto ne upiše).
  - Bezbednost: program koji preko portala traži snimak celog ekrana prvo čeka dozvolu korisnika; provera da kompozitor
    ne nudi nijedan protokol za čitanje ekrana.
  - Čitač ekrana (Super+Alt+S ili Podešavanja): izgovara kontrolu pod tastaturom, aktivni prozor i obaveštenja
    (`espeak-ng`). Nije zamena za Orca/AT-SPI: programi drugih proizvođača se ne čitaju.
  - Sef: šifrovana fascikla `~/Sef` preko `gocryptfs` (Podešavanja, Bezbednost).
- (20) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**):
  - Pregled svih prozora (Super+O ili meni desktopa): kartice sa umanjenom slikom prozora, klik bira, × zatvara.
  - Ploča za snimak ekrana (Super+Print Screen): Izbor / Ekran / Prozor, prekidač za video, veliko dugme.
  - PDF čitač (`PdfViewModel`, `IPdfService`): strane crta `pdftoppm` iz `poppler-utils`, listanje, uvećanje (strana se pri
    većem uvećanju crta u većoj rezoluciji). Bez `poppler-utils` PDF i dalje otvara pregledač.
  - Prazno stanje (`Views/EmptyState`): ikona, naslov i objašnjenje u Fajlovima (prazna fascikla, prazna korpa), pregledu
    prozora, obaveštenjima, Kameri i PDF čitaču.
  - Grupe u meniju: desni klik na sopstvenu grupu nudi "Preimenuj grupu" i "Obriši grupu". Velika zaobljena ploča iz
    uzora nije rađena jer meni grupe drži u levoj koloni (KDE izgled).
  - Flatpak kao četvrta kartica u Programima (`IFlatpakService`): pretraga na Flathub-u, instalacija i uklanjanje za
    korisnika (`--user`); Flathub se dodaje pri prvoj instalaciji. Paket `flatpak` je u Recommends.
  - Programi: naslovna strana kartice Istraži (baner i tri preporuke: Firefox, LibreOffice, GIMP).
  - Pretraga u meniju nalazi i strane Podešavanja (otvara ih pravo na strani) i fajlove iz ličnog foldera (do tri nivoa,
    bez skrivenih, najviše šest).
  - Slaganje prozora na širokom ekranu (bar 2:1) sa tri i više prozora: 25/50/25, prvi prozor u sredini.
  - Terminal: kartice (Ctrl+Shift+T nova, Ctrl+Shift+W zatvori, Ctrl+Page Up/Down susedna; desni klik "Nova kartica").
  - Provereno da već postoji: razmak među pločicama, boja naglaska, zatamnjenje pre gašenja ekrana, račun u pretrazi.
- (21) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**):
  - Uređivač: komentari preko više redova (`/* … */`, `<!-- … -->`); stanje po redovima se računa jednom po izmeni.
  - Meni: program se mišem prevlači na grupu u levoj koloni (na "Sve" se vraća u svoju grupu).
  - Meni: izabrana grupa je zaobljena ploča sa nazivom i ikonama; sopstvena grupa ima olovku za naziv.
  - Programi: baner se smenjuje (četiri strane, strelice, tačkice, klik traži preporučeno) i šest kategorija.
  - Dozvole programa (strana u Podešavanjima): ko je tražio deljenje ili snimak ekrana, sa zabranom po programu.
    Pamti se samo zabrana; dozvola se namerno ne pamti (program van peska se predstavlja sam).
  - "Samo drugi ekran": ista slika ide na monitor, a ekran računara se boji u crno tek kad monitor zaista prikazuje sliku
    (`ScreenOutput.PanelBlack`, `ExternalMonitor.IsPresenting`). Izlazi grafičke kartice se ne diraju, pa ekran računara
    ostaje uključen sa crnom slikom (ne gasi se). Bira se samo u Podešavanjima; Super+P ga preskače.
  - Telefon (strana u Podešavanjima): KDE Connect preko `kdeconnect-cli` – uređaji, uparivanje, ping, zvono, slanje
    fajla. Paket `kdeconnect` se instalira ručno (povlači mnogo Qt/KDE paketa); zaštitni zid mora da pusti 1714–1764.
- **Već je postojalo (plan je pogrešno navodio da fali):** slike u istoriji međuspremnika, obaveštenja drugih programa
  (`DBusNotificationServer`), tasteri za muziku, blokada USB uređaja dok je ekran zaključan, deljenje ekrana uživo.
- (22) Urađeno 2026-12-20 (provere prolaze na PC-u, sa pravim klijentom preko lokalne veze; **na uređaju još nije
  probano**): udaljeni desktop – naš VNC server (`Services/Remote/VncServer.cs`, RFB 3.3–3.8, sirova slika, samo
  promenjene pločice od 64 tačke, miš, točkić i tastatura kroz isti ulaz kao uređaji računara).
  - Bezbednost: podrazumevano isključen; ne može da se uključi bez lozinke (6–8 znakova, fajl `vnc-password` sa pravima
    samo za vlasnika, nije u podešavanjima); sluša samo na `127.0.0.1` (pristup kroz SSH tunel
    `ssh -L 5900:localhost:5900 …`), a na mreži tek uz "Dozvoli sa cele mreže"; jedan klijent; pet pogrešnih lozinki
    zaključava prijem na minut; povezivanje, odlazak i pogrešna lozinka se javljaju obaveštenjem, a dok veza traje na
    ekranu stoji oznaka sa dugmetom "Prekini".
  - Poznata ograničenja: VNC saobraćaj i provera lozinke (DES) nisu jaki – zato je tunel podrazumevan; tasteri se
    prevode po američkom rasporedu (slova sa kvačicama sa klijenta se ne prenose); međuspremnik se ne deli; nema
    sažimanja slike (na mreži sporije od `wayvnc`); promena rezolucije prekida vezu (klijent se povezuje iznova);
    zaključan ekran se vidi i može da se otključa sa klijenta.
- (23) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**): centar programa po uzoru na
  Discover (`snapshots/fedora45/21-prodavnica.png`). Kartica Istraži ima levu kolonu (Početna, Sve aplikacije, 11
  kategorija sa brojem programa) i desno spisak programa sa ikonom, imenom, opisom i dugmetom Instaliraj/Ukloni;
  sortiranje po imenu ili "instalirani prvo"; tekst u pretrazi sužava kategoriju dok se kuca, "Traži" pretražuje sve
  pakete. Dugme u redu ide istim putem kao i ranije (proba, potvrda, lozinka u terminalu).
  - Podaci: AppStream (DEP-11) koje `apt update` preuzima kad je instaliran paket `appstream` (dodat u Recommends);
    čitamo ih sami (`Services/IAppCatalog.cs`), bez biblioteke. Bez podataka stoji uputstvo i dugme "Nađi appstream".
  - Nije urađeno u odnosu na Discover: ocene i recenzije (traže spoljni servis), snimci ekrana programa, fontovi,
    drajveri i dodaci kao kategorije, Flatpak programi u istom spisku (ostaju na kartici Flatpak).
  - Na uređaju proveriti: gde `appstream` ostavlja ikone (tražimo u `/var/lib/swcatalog/icons` i srodnim folderima)
    i koliko traje čitanje celog kataloga.
- (24) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**): programi koji ne umeju Wayland.
  Povod: LibreOffice se na uređaju nije otvarao (`X11 error: Can't open display`, falio je `libreoffice-gtk3`).
  - Desktop prati tek pokrenut program: ako se ugasi za manje od 8 s sa greškom, jednom ga pokreće kao X11 program
    (`/usr/lib/cloudandbear/x11-run`: sopstveni Xwayland prozor, ključ pristupa u fajlu samo za korisnika,
    `matchbox-window-manager` širi prozor programa), a ako ni to ne ide, javlja obaveštenjem šta fali.
  - Programi upozoravaju kad instaliranom programu fali paket za prikaz: `libreoffice-gtk3`, `qt6-wayland`,
    `qtwayland5`, sa dugmetom "Nađi paket".
  - U Recommends dodati `xwayland`, `xauth`, `matchbox-window-manager`, `libdecor-0-plugin-1-gtk`.
  - Ograničenja: svaki X11 program je u svom Xwayland prozoru (nije "rootless", prozori programa nisu zasebni prozori
    desktopa); međuspremnik se sa X11 programima ne deli; ne zna se da li naš kompozitor daje Xwayland-u sve što traži,
    to se vidi tek na uređaju.
- (25) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**), redom po spisku preostalog:
  - Snimak ekrana: uz olovku, strelicu i okvir sada i marker, elipsa, tekst (klik pa kucanje; Enter ili Escape završavaju)
    i zamućenje (mozaik); traka je u dva reda. Dugme "Izvuci tekst" čita izbor (`tesseract`, paket `tesseract-ocr` u
    Recommends; jezici `srp_latn`, `srp`, `eng` koji su instalirani) i kopira tekst.
  - Centar programa: kategorija Fontovi (iz AppStream vrste `font`), van spiska "Sve aplikacije".
  - Super+Shift+N: aktivni prozor na drugi ekran (isti položaj u odnosu na ekran) i nazad.
  - Novi program "Zauzeće diska" (grupa Sistem): stavke foldera sa veličinama, najveće prve, klik ulazi u folder.
  - Provereno da već postoji (plan je bio zastareo): zatamnjenje pre gašenja ekrana, boja naglaska u Podešavanjima,
    isključivanje USB blokade, `linux-dmabuf` za programe.
- (26) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**), iz starih planova (`DESKTOP.md`):
  - Uređivač teksta sa karticama (`EditorTabsViewModel`): više dokumenata u jednom prozoru; fajl iz Fajlova ili sa
    "Otvori" dolazi kao nova kartica u već otvoren Uređivač; Ctrl+N ili Ctrl+T nova, Ctrl+W zatvara, Ctrl+Page Up/Down
    susedna; zatvaranje kartice ili prozora pita redom za svaki nesačuvan dokument.
  - Traka: prevlačenje dugmeta programa menja redosled zakačenih (pamti se); kratak pomeraj ostaje klik.
  - Okruženja: izabrano okruženje se pamti preko gašenja; programi u doku se kače i otkače po okruženju (desni klik u
    pokretaču i u doku), uz povratak na podrazumevane.
- (27) Urađeno 2026-12-20 (provere prolaze na PC-u; **na uređaju još nije probano**): više korisnika.
  - "Drugi korisnik" na zaključanom ekranu i u meniju napajanja: spisak ostalih naloga, uz upozorenje da se programi
    dosadašnjeg korisnika zatvaraju (i koji mu je rad nesačuvan).
  - `/usr/lib/cloudandbear/switch-user IME` (pkexec, `org.cloudandbear.switchuser`: bez lozinke samo za onoga ko sedi za
    računarom): upisuje `/etc/cloudandbear/desktop-user`, ostavlja oznaku `/run/cloudandbear/locked-start` i ponovo
    pokreće servis desktopa. Desktop pokrenut prelaskom kreće zaključan bez obzira na podešavanja (i ispred prvog
    pokretanja), pa se bez lozinke novog naloga ne ulazi; nalog bez lozinke se odbija.
  - Ograničenje: jedna sesija. Prelazak gasi programe prethodnog korisnika; dve sesije u isto vreme nisu podržane.
  - Proba u VM `cab-secureboot-test` (2026-12-20, paket `+202612201038`): meni napajanja, zaključavanje, spisak
    naloga i sam prelazak rade (polkit pušta, `desktop-user`, oznaka i generator su upisani), ali se desktop posle toga
    nije podigao: `systemctl restart` ga ostavlja ugašenog (OnSuccess= vraća prijavu na tty1, novi proces dobija SIGHUP).
    Ispravljeno: stop, pauza, start iz posebne jedinice (`systemd-run`). **Provereno u istoj VM** paketom
    `+202612201103`: marokos → neko (desktop se podigao kao neko, zaključan, sa "Drugi korisnik") → nazad na marokos
    (zaključan). Lozinke nisu unošene, pa otključavanje novog naloga i prvo pokretanje za njega nisu probani.
  - Ista proba: `systemd-sysctl` je pao pri nadogradnji jer se `kernel.kexec_load_disabled` sa 1 ne vraća na 0 do
    restarta; u fajlu je sada sa crticom (greška upisa se zanemaruje).
  - Na uređaju proveriti: da polkit pušta radnju iz sesije desktopa, da se servis digne pod novim nalogom i da
    posle restarta računara ostane poslednji izabrani nalog.
  - Sitnica sa Markovog snimka: prozor Sistem na računaru bez baterije umesto "nema baterije" pokazuje koliko radi.
- (28) Urađeno 2026-12-20: međuspremnik i prevlačenje za tuđe programe.
  - Slika (PNG) kopirana u programu ulazi u istoriju međuspremnika desktopa (Super+V).
  - Prevlačenje sadržaja između programa i unutar jednog (wl_data_device: start_drag, enter/motion/leave/drop, radnje
    kopiraj/premesti, target/action/dnd_drop_performed/dnd_finished, prekid): `CloudAndBear.Wayland/Drag.cs`. Dok
    prevlačenje traje, UI šalje miš prozoru ispod pokazivača, a ne onom u kom je dugme pritisnuto.
  - **Provereno na uređaju** probnim programom (`tests/CloudAndBear.Probe.Wayland`, 190 provera, od toga 14 novih) i
    na PC-u proverama desktopa. Sa pravim programima (Firefox, Chrome, LibreOffice) još nije probano.
  - Ograničenja: ikona koja prati pokazivač tokom prevlačenja se ne crta; naš program Fajlovi još nije ni izvor ni
    odredište prevlačenja za tuđe programe (fajl se u pregledač i dalje bira dijalogom).
- (29) Urađeno 2026-12-20: fajl iz naših Fajlova se prevlači na prozor tuđeg programa (npr. u pregledač).
  - Red u Fajlovima se posle pomeraja od 12 tačaka prevlači; oznaka sa imenom prati pokazivač; puštanje nad prozorom
    programa spušta fajl (`text/uri-list`, i putanja kao običan tekst), puštanje bilo gde drugde prekida.
  - Kompozitor: izvor prevlačenja je sada program ili desktop (`IDragSource`, `DesktopDragSource`).
  - Provereno probnim programom u VM (196 provera, 6 novih) i proverama desktopa na PC-u. Sa pravim pregledačem još
    nije probano.
- (30) Proba u VM `cab-secureboot-test` 2026-12-20 (paket `+202612201151`), mišem i tastaturom spolja (VirtualBox
  API), sa snimcima ekrana. **Radi:** Uređivač sa karticama (dva fajla iz Fajlova = dve kartice); redosled ikona u
  traci prevlačenjem; alati za snimak (marker, elipsa, tekst, zamućenje; crtež je u sačuvanoj slici); Programi sa
  katalogom (2.085 programa, prave ikone, dugme u redu pokazuje plan instalacije); Zauzeće diska; prevlačenje fajla
  iz Fajlova u pravi Firefox (otvorio ga je u novoj kartici, stiglo "Program je preuzeo"); premeštanje kartica
  unutar Firefoxa (protokol: target, action, dnd_finished).
  - Nađeno: prvo čitanje kataloga u VM traje nekoliko sekundi bez ikakve poruke (dodato "Čitam katalog programa…");
    Fajlovi ne primete izmenu foldera spolja (obrisani fajlovi ostaju na spisku do ponovnog ulaska u folder);
    jednom se biranje snimka zatvorilo samo ("Snimak ekrana je kopiran") dok su klikovi stizali bez pauze, a u
    ponovljenoj probi sa pauzama nije: uzrok nije nađen.
  - Nije probano: "Izvuci tekst" (nema `tesseract-ocr`), dok po okruženju i Super+Shift+N (jedan ekran, dok je u
    ovom izgledu sakriven), prevlačenje između dva različita programa.
- (31) Urađeno 2026-12-25 (provere prolaze na PC-u; **na uređaju i u VM još nije probano**): Fajlovi prate izmene
  foldera koji pokazuju (`IFileService.Watch`, `FileSystemWatcher`, na Linuxu inotify): fajl koji drugi program napravi,
  obriše ili preimenuje vidi se za oko 150 ms, bez ponovnog ulaska u folder. Čitanje na 3 sekunde ostaje kao rezerva
  (folder koji ne može da se prati, mrežni disk).
  - Nalaz iz (30) **nije bio greška**: proba u VM 2026-12-25 sa starim paketom (`+202612201151`), Fajlovi otvoreni,
    `touch` i `rm` iz SSH-a: i nov i obrisan fajl se vide posle nekoliko sekundi (čitanje na 3 sekunde radi i na
    Linuxu; snimci `snapshots/vm/files-*.png`). U (30) je snimak verovatno napravljen pre isteka te 3 sekunde.
    Praćenje foldera to kašnjenje uklanja. VM `cab-secureboot-test` pri pokretanju traži lozinku diska (kuca je Marko),
    a `sudo` u njemu traži lozinku, pa nov paket instalira on (lozinku kuca u prozoru "Programi: nadogradnja").
    **Praćenje provereno u VM** (paket `+202612252000`): fajl napravljen iz SSH-a pojavio se u spisku za manje od
    0,6 s, tri puta zaredom (`snapshots/vm/brzo-*.png`). Provere desktopa (`CloudAndBear.Checks.Desktop`) su za PC:
    na Linuxu uzimaju prave servise sistema i prekidaju se na početku, pa ih u VM ne treba pokretati.
- (32) Urađeno 2026-12-25: fajl koji program prevlači (npr. iz pregledača ili drugog upravnika fajlova) spušta se na
  naš prozor Fajlovi i kopira u folder koji on pokazuje. Provere prolaze na PC-u; kompozitor je proveren u VM
  probnim programom protiv prave `libwayland-client` (`tests/CloudAndBear.Probe.Wayland`, 204 provere, 8 novih:
  odredište i radnja izvoru, leave prozoru programa, čitanje spiska, `dnd_finished`, prekid bez fajlova).
  Proba sa Firefoxom u VM (paket `+202612252000`): veza ka fajlu prevučena iz Firefoxovog spiska foldera **nije
  primljena**, jer Firefox vezu ne nudi kao `text/uri-list` nego kao `_NETSCAPE_URL` i `text/x-moz-url` (vrste
  pročitane probnim prozorom: `CloudAndBear.Probe.Wayland --drag-types /run/user/1000/wayland-cab`). Popravljeno:
  desktop čita adresu i iz `_NETSCAPE_URL` (`Seat.FileType`), probni program u VM 207 provera. **Provereno mišem u VM** (paket `+202612252044`):
  veza ka fajlu iz Firefoxa spuštena u Fajlove se kopira, i na prazno ("Spusti u: marokos") i na red foldera ("Kopirano u
  Arhiva: iz-firefoxa.txt."). Chrome i upravnici fajlova (Nautilus, Dolphin) nisu probani.
  - Kompozitor (`CloudAndBear.Wayland/Drag.cs`): desktop je odredište (`DragOverDesktop`, `DropOnDesktop`). Izvor
    dobija `target(text/uri-list)` i radnju (kopiranje; premeštanje samo kad izvor kopiranje ne dozvoljava), pri
    puštanju `dnd_drop_performed`, desktop čita spisak adresa kroz cev (najviše 1 MB, 5 s), pa `dnd_finished`.
  - UI: dok je pokazivač nad Fajlovima, nijedan prozor programa nije odredište, a oznaka uz pokazivač kaže
    "Spusti u: folder" (`DesktopView.FileDrag.cs`, `FilesViewModel.ReceiveAsync`). Korpa i folder koji se ne čita ne
    primaju; fajl spušten u folder u kom već jeste ostaje gde je; adrese sa mreže se preskaču (`FileUriList`).
  - Nije urađeno: ikone na radnoj površini kao odredište, sadržaj koji nije fajl (slika ili tekst prevučen iz
    pregledača).
- (33) Urađeno 2026-12-25 (provere prolaze na PC-u; u VM mišem: Ctrl+klik bira dva reda, paket `+202612252044`; na uređaju ne): više izabranih redova u
  Fajlovima. Ctrl ili Shift uz klik i Ctrl+A; kopiraj, iseci, u korpu, obriši trajno i vrati iz korpe važe za sve
  izabrane (brisanje pita jednom, "2 stavke"); preimenovanje i otvaranje su za jedan red; meni na desni klik se
  prilagođava; izbor ostaje i kad se spisak iscrta iznova. Prevlačenje reda iz izbora nosi sve izabrane fajlove
  programu (oznaka "ime i još N").
- (34) Urađeno 2026-12-25 (provere prolaze na PC-u; u VM mišem: dva izabrana reda prevučena na folder, "Premešteno u Arhiva: 2 stavke."; na uređaju ne): prevlačenje unutar Fajlova i
  folder kao odredište.
  - Red (ili više izabranih) prevučen na red foldera u spisku, na mesto u bočnoj traci ili u drugi prozor Fajlova se
    tu **premešta**; uz Ctrl se kopira. Oznaka uz pokazivač kaže šta će biti ("Premesti u Documents: ime").
    U folder u kom već jeste, u samog sebe i u svoj podfolder se ne prevlači (`FilesViewModel.CanDropInto`).
  - Isto odredište važi i za fajlove iz programa: spušteni na red foldera idu u taj folder ("Spusti u: Downloads").
  - Korpa u bočnoj traci nije odredište (u korpu ide taster Delete ili meni).
  - Pažnja pri probi: puštanje reda nad susednim folderom ga premešta bez pitanja (kao u GNOME Fajlovima); poruka u
    dnu prozora kaže gde je otišao, a povratak je prevlačenjem nazad. Ako Marku zasmeta, dodati pitanje ili poništavanje.
- (35) Nađeno probom u VM 2026-12-25 i popravljeno: **klik miša na uređaju nije nosio Ctrl, Shift, Alt ni Super**
  (miš čita libinput, tastaturu čitamo sami, pa događaj miša nije znao šta je pritisnuto). Zato Ctrl+klik u Fajlovima
  nije dodavao red u izbor, iako provere na PC-u prolaze (tamo modifikatore daje sistem). Sada `PointerInput` uzima
  pritisnute modifikatore od tastature (`KeyTranslator.Modifiers`) za klik, pomeranje i točkić. Važi za ceo desktop
  (Shift+klik u spiskovima, Ctrl pri prevlačenju, Ctrl+točkić). Provere uređaja 152; potvrđeno mišem u VM (`+202612252044`, Ctrl+klik); Shift+klik i Ctrl pri prevlačenju nisu probani.
- (36) Usput potvrđeno u VM 2026-12-25: dnevna tiha provera ažuriranja i obaveštenje ("Nadogradnji koje čekaju: 4"),
  kartica Ažuriranja u Programima i "Nadogradi sve" sa pomoćnikom (`apt-run`, traži lozinku administratora, paket
  nadograđen sa `+202612201151` na `+202612252000`, desktop se sam ponovo podigao), Super+E, Super+B (Firefox),
  slaganje prozora na Super+T, prevlačenje veze unutar Firefoxa (na traku kartica).
- (37) Nađeno u VM 2026-12-25 i popravljeno (provere na PC-u; u VM još nije ponovljeno): u uskom prozoru Programa
  (pola ekrana pri slaganju) tekst na kartici Ažuriranja se lomio slovo po slovo, jer su ga dugmad "Proveri" i
  "Nadogradi sve" stiskala. Tekst sada ima ceo red, dugmad i vreme poslednje provere su ispod i prelamaju se; kolone
  spiska paketa su srazmerne širini (ranije 260 tačaka za ime).
  Potvrđeno u VM (paket `+202612252101`): u prozoru od četvrtine ekrana tekst i dugmad su čitljivi.
- (38) Markova primedba 2026-12-25 ("pogledaj na šta liči terminal") i popravka: pozdravna tabla u Terminalu
  (fastfetch) je široka oko 95 kolona, a Terminal u pola ekrana ima oko 70, pa su se redovi prelamali i kvarili crtež.
  Sada se tabla prilagođava širini (`PtyTerminalService.FetchThenShell`): od 86 kolona crtež i tabla, od 58 samo tabla,
  ispod toga ništa. Red procesora je samo ime (bez takta i zauzeća), a red "sistem" piše ime i verziju iz
  `/etc/os-release` (ranije "CloudAndBear (Debian 0.1 (trixie))", gde je 0.1 naša verzija, ne Debianova).
  Potvrđeno u VM (paket `+202612252135`): Terminal preko celog ekrana ima crtež i tablu, nov Terminal u četvrtini ekrana
  samo tablu, bez prelamanja. Terminal otvoren širok pa sužen slaganjem i dalje seče redove zdesna (nema ponovnog
  prelamanja pri promeni širine, staro ograničenje).
- (39) Urađeno 2026-12-25 po Markovoj odluci ("hoću"): dok okruženja i na drugom monitoru (vidi `docs/DESKTOP.md`,
  "Dok i okruženja"). Provere na PC-u prolaze; **na uređaju sa dva monitora nije probano** (VM ima jedan ekran).
  Usput je učvršćena provera čitača ekrana, koja je povremeno padala zbog časovnika desktopa (izgovarao je i prozor).
- (40) 2026-12-25, dopune posle probe u VM (paket `+202612252135`): tamo su mišem potvrđeni i **Shift+klik** (opseg od
  tri reda) i **Ctrl pri prevlačenju** ("Kopiraj u Arhiva: fajl-2.txt i još 2", originali ostaju). Urađeno posle toga
  (provere na PC-u; u VM još nije ponovljeno):
  - dok se prevlači više izabranih redova svi ostaju označeni (ranije je označen ostajao samo red pod mišem); običan klik
    na red iz izbora ga svodi na taj red tek kad se dugme pusti;
  - korpa u bočnoj traci je odredište: red prevučen na nju ide u korpu ("U korpu: ime"); fajlovi iz programa ne;
  - Programi, kartica Ažuriranja: ime paketa i verzije su u dva reda (u uskom prozoru se seklo "cloudandb…"), a tekst
    i dugme za firmver su jedno ispod drugog.
  - Terminal otvoren širok pa sužen i dalje seče redove zdesna. Ostavljeno: ponovno prelamanje starog ispisa nema ni
    xterm, a nov ispis ljuska sama prilagođava novoj širini.
- (41) Nađeno probom u VM 2026-12-25 i popravljeno (provere na PC-u; potvrđeno u VM 2026-12-26: "mreza",
  "podesavanja", "sistem" otvaraju programe): **pretraga nije
  nalazila ništa bez kvačica**: "Mreza" i "Podesavanja" u pokretaču nisu davali ništa, a na američkom rasporedu
  (podrazumevanom) se drugačije ne može kucati. `Services/TextSearch` poredi bez velikih slova i kvačica ("đ" i kao
  "dj" i kao "d") i koristi se u pokretaču, pretrazi fajlova i strana Podešavanja u meniju, pretrazi strana u
  Podešavanjima, spisku rasporeda tastature i katalogu Programa. Slova se svode sopstvenom tabelom, jer je u projektu
  isključena kulturna podrška (`InvariantGlobalization`), pa sistemsko rastavljanje slova ne radi.
- (42) Nađeno probom u VM 2026-12-25 i popravljeno (provere na PC-u; potvrđeno u VM 2026-12-26 sa pet prozora): slaganje prozora
  (Super+T) je sa pet prozora pravilo polja od 315 × 180, u kojima su Podešavanja i Sistem isečeni. Sada se ostatak
  deli samo dok obe polovine imaju bar 420 × 240 (`MinTileWidth`, `MinTileHeight`); preostali prozori dele poslednje
  polje, jedan preko drugog. Podešavanja i Sistem u uskom prozoru: vidi (43).
- (43) Urađeno 2026-12-26 (provere na PC-u; u VM, paket `+202612260950`: Podešavanja u prozoru od 634 tačke imaju traku
  od ikona i čitljivu stranu; kontrole ispod natpisa i Sistem u jednoj koloni nisu viđeni, jer slaganje više ne pravi
  tako uska polja): uzak prozor u Podešavanjima i Sistemu.
  Podešavanja (`SettingsView.ApplyWidth`): ispod 760 tačaka bočna traka pokazuje samo ikone strana (56 umesto 230, bez
  pretrage, naslov u oblačiću), a kad strani ostane manje od 520, kontrola silazi ispod svog natpisa (60 redova
  "natpis + kontrola"). Sistem (`SystemView.ApplyWidth`): ispod 520 kartice opterećenja idu u jednu kolonu, brojevi se
  prelamaju, dugmad napajanja se prelamaju u nov red.
- (44) Urađeno 2026-12-26 (provere na PC-u; potvrđeno u VM: "4 °C" za Beograd): temperatura u donjoj traci (`WeatherChip`, levo od
  rasporeda tastature), kad je u Podešavanjima upisano mesto. Ceo opis je u oblačiću i u kalendaru, koji klik otvara.
  Prognoza sama je postojala od ranije (Open-Meteo, kalendar).
- (45) Urađeno 2026-12-26 (provere na PC-u; u VM nije probano): snimak ekrana programa u centru programa. Katalog
  (DEP-11) već nosi adrese slika; parser uzima srednju sliku prvog snimka (`AppCatalogParser.ScreenshotUrl`, samo https i
  samo iz foldera kataloga), a `HttpAppScreenshots` je preuzima sa `appstream.debian.org` kad se program izabere i čuva u
  `~/.cache/cloudandbear/screenshots` (najviše 4 MB). Server pri tome saznaje koja je slika tražena; ništa se ne
  preuzima dok se program ne izabere. Slika stoji uz opis izabranog programa.
  Proba u VM (paket `+202612260950`): **nije radilo**, adresa iz kataloga stabilnog Debiana daje 404, jer server slike
  drži pod novijom oznakom verzije nego što katalog pominje. Dodato: kad adrese nema, sa istog servera se čita spisak
  foldera programa, uzima oznaka koja postoji i iz nje ista slika (`HttpAppScreenshots.NewerAsync`). **Potvrđeno u VM**
  (paket `+202612261022`): za 0 A.D. se uz opis vidi snimak, slika je u kešu. Posle toga je slika premeštena desno od
  opisa (ispod opisa je karticu toliko povisila da je spisku ostajao jedan red); potvrđeno u VM (paket `+202612261040`):
  slika je desno, spisak pokazuje četiri reda.
- **I dalje ostaje:**
  - Orca i AT-SPI;
    particionisanje diskova; SELinux i prelazak na `firewalld` (traže
    Marka uz uređaj i `sudo`).
  - RDP server (VNC je urađen, stavka 22): ceo protokol sa TLS-om i NLA proverom je veliki zaseban posao.
  - Pravo gašenje ekrana računara u načinu "Samo drugi ekran" (sada je crna slika): traži izmenu KMS-a na uređaju uz
    Marka pored ekrana (rizik crnog ekrana bez povratka).
  - Dozvole za kameru i mikrofon: obični programi čitaju `/dev/video*` i zvuk direktno, pa desktop zabranu ne može da
    sprovede; ima smisla tek za Flatpak programe.
  - Centar programa: ocene (spoljni servis), Flatpak u istom spisku.
- Sledeće: proba stavke (31) (Fajlovi i izmena foldera spolja), pa proba stavki (19) i (20) na uređaju (pomoćnik za ažuriranja, `lpadmin`, `scanimage`, `ffmpeg`, `espeak-ng`,
  `gocryptfs`, monitor iznad/ispod, `pdftoppm`, `flatpak`, umanjene slike prozora spoljnih programa u pregledu,
  "Samo drugi ekran", `kdeconnect-cli`) i (22): VNC klijent kroz SSH tunel (slika, miš, tastatura, brzina).

## RHEL 10.3, pregled desktopa (2026-12-19)

VM `rhe10` u VirtualBox-u na Markovom drugom računaru, mreža Bridged, `192.168.1.43`, korisnik `marokos`, SSH ključem
`~/.ssh/cloudandbear` (bez `sudo`-a). GNOME 49 na Waylandu, 1.269 paketa, Workstation izbor programa.

| Oblast | Kako je u RHEL-u | Stanje u C&B-u | Predlog |
|---|---|---|---|
| Zaključavanje | posle 5 min mirovanja, lozinka odmah (`idle-delay 300`, `lock-delay 0`) | **ima**: automatsko zaključavanje (nikad, 5, 10, 15, 30 min; podrazumevano 10) u Podešavanjima | ništa; u prvoj verziji plana je pogrešno pisalo "ručno" |
| Napajanje | profili štednja/balans/performanse preko `tuned-ppd`; dugme za gašenje uspavljuje | `tuned` instaliran (profil `balanced`), bez prekidača u desktopu | prekidač profila u brzim podešavanjima |
| Portali | `xdg-desktop-portal` + `-gnome`/`-gtk`: izbor fajla, snimak i deljenje ekrana za programe | **ima** svoj portal (izbor fajla, snimak, deljenje ekrana) | — |
| Štampa | `cups` + `avahi`, štampači se sami nađu na mreži | **ima** strana "Štampači" (dodavanje, uklanjanje, skeniranje) | proba na uređaju |
| Ažuriranja | GNOME Software: paketi, Flatpak i firmver (`fwupd`) uz obaveštenje | `apt` i `fwupdmgr` u terminalu | panel "Ažuriranja" |
| USB | novi USB uređaji se blokiraju dok je ekran zaključan (`UsbProtection`) | `usbguard` instaliran, isključen | isto pravilo, vezano za naš zaključani ekran |
| Osnovni programi | kalkulator, PDF čitač (Papers), slike (Loupe), pregled diska (Baobab), sistemski monitor, kamera, znakovi, satovi | **ima** PDF čitač (uz `poppler-utils`), slike, kamera, sistemski monitor; račun u pretrazi menija | pregled diska, znakovi, satovi po želji |
| Podešavanja | paneli: ekrani, zvuk, Bluetooth, Wi-Fi, štampači, region, korisnici, datum, miš, tastatura, privatnost, deljenje, nalozi, pretraga, obaveštenja, podrazumevani programi | deo postoji | proći spisak i označiti šta fali |
| Snimanje ekrana spolja | GNOME ga odbija ako ga ne pokrene korisnik ("Screenshot is not allowed") | **urađeno**: kompozitor ne nudi čitanje ekrana, a portal za snimak celog ekrana pita korisnika | proveriti da naš kompozitor ne daje snimak drugim programima |
| Pristupačnost | Orca, AT-SPI | **ima** sopstveni čitač ekrana za naše programe (`espeak-ng`); AT-SPI nema | Orca/AT-SPI kasnije |
| Izgled | font Red Hat Text/Mono, boja naglaska se bira, dugme samo za zatvaranje na prozoru | — | boja naglaska kao podešavanje (po želji) |

Ne kopirati: dizanje traje 47 s (`kdump` sam 27 s); zid je u zoni `public` sa Cockpit-om otvorenim ka mreži.

Nije pročitano (traži `sudo`): podešavanja SSH servera, pravila `firewalld`-a.

Snimci ekrana: `snapshots/rhel10/` (van gita). Pravi ih Marko Print Screen-om u VM-u, preuzimaju se iz
`~/Pictures/Screenshots`. Za sada postoji samo jedan mali isečak.

## RHEL 10, Markovi uzori sa slika (2026-12-19)

Marko je poslao 18 snimaka GNOME-a "kako bi nešto moglo da izgleda" (`snapshots/rhel10/01`–`18`). Šta se na njima vidi:

| Uzor (slika) | Šta ima | Stanje u C&B-u | Predlog |
|---|---|---|---|
| Prodavnica programa (03–07) | tri kartice gore: Istraži, Instalirano, Ažuriranja; pretraga; veliki baner koji se smenjuje; mreža kartica programa (ikona, naziv, opis u dva reda, kvačica ako je instaliran); "Ostale kategorije" na dnu | **ima** program "Programi": tri kartice + Flatpak, baner koji se smenjuje, tri preporuke i šest kategorija | — |
| Instalirano (08–11) | spisak po grupama (Programi, Web programi, Sistemski, Dodaci): ikona, naziv, veličina, dugme "Ukloni"; sistemski bez dugmeta | **ima** (ručno instalirani paketi sa veličinom i "Ukloni"; zaštićeni bez dugmeta); bez podele na grupe | — |
| Ažuriranja (12, 01) | strana "Ažurno, poslednja provera pre 12 min" sa dugmetom za osvežavanje; ažuriranja se instaliraju pri gašenju, na crnom ekranu sa trakom napretka i "Ne gasite računar" | `apt full-upgrade` u terminalu | strana Ažuriranja; instalacija pri gašenju kao kasniji korak (traži `systemd` offline-update) |
| Pregled programa (13) | pretraga gore, sličice radnih površina, mreža programa sa **folderima** (Alati, Sistem), dok sa omiljenim i dugmetom mreže na dnu | pokretač postoji, bez foldera | folderi u pokretaču, sličice radnih površina iznad |
| Folder programa (15, 16) | klik otvara veliku zaobljenu ploču sa nazivom i ikonama; olovka menja naziv | **ima**: izabrana grupa je zaobljena ploča sa nazivom i ikonama, olovka menja naziv sopstvene grupe | — |
| Prazno stanje (14) | velika siva ikona, naslov "Kamera nije pronađena", red objašnjenja | **ima** (`EmptyState`: Fajlovi, pregled prozora, obaveštenja, Kamera, PDF) | ostali programi kad dobiju prazne spiskove |
| Terminal (17) | zaobljen prozor, nova kartica levo, pregled kartica i meni desno, naslov na sredini, boje u izlazu | naš terminal postoji | uporediti zaglavlje i kartice |
| Snimak ekrana (18) | ploča na dnu: Izbor / Ekran / Prozor, prekidač foto–video, veliko okruglo dugme za snimanje, prekidač "prikaži pokazivač"; izbor sa ručkama | vidi odeljak "Snimak ekrana kao u Fedori" | jednostavnija varijanta iste stvari; uzeti izbor Izbor/Ekran/Prozor i "prikaži pokazivač" |

## Fedora 45, pregled desktopa (2026-12-19)

VM `fedora` u VirtualBox-u na istom Markovom računaru, `192.168.1.44`, korisnik `marokos`, isti SSH ključ (bez `sudo`-a).
Workstation izdanje sa dodatim **KDE Plasma 6.8** (sesija Plasma na Waylandu, prijava preko GDM-a; GNOME 51 je takođe
instaliran). 2.806 paketa, dizanje 29 s, Btrfs, swap u `zram`-u, kernel 7.3.

Snimci: `snapshots/fedora45/` (23 komada, van gita): desktop, meni programa, pregled prozora, KRunner, 13 strana
podešavanja, Dolphin, sistemski monitor, podaci o sistemu, Discover, dobrodošlica, kalkulator. Na Fedori snimanje radi i
spolja: `spectacle -b -n -f -o fajl.png` iz SSH-a sa `WAYLAND_DISPLAY` i `DBUS_SESSION_BUS_ADDRESS` korisnikove sesije
(programi se otvaraju jedan po jedan, slikaju i zatvaraju).

| Oblast | Kako je u Fedori (Plasma) | Stanje u C&B-u | Predlog |
|---|---|---|---|
| Donja traka | celom širinom; levo meni i zakačeni programi, **desno ikone stanja (mreža, zvuk, osvetljenje, ekran, međuspremnik, obaveštenja), sat sa datumom i dugme "prikaži desktop"** | traka celom širinom, dugmad na sredini, desno prazno; sat i stanje su u gornjoj pilulici | preseliti sat i ikone stanja desno u traku (već otvorena stavka) |
| Meni programa | omiljeni + kategorije levo, pretraga gore, dole Sleep / Restart / Shut Down / Session, ime korisnika | Start postoji | uporediti: kategorije i dugmad napajanja u meniju |
| Brzo pokretanje | KRunner: pretraga programa, fajlova, podešavanja, računanje, komande | pretraga programa | računanje i podešavanja u pretrazi |
| Napajanje | posebno za mirovanje, zatamnjenje (5 min), gašenje ekrana (10 min; 1 min kad je zaključano), dugme za gašenje, profil | **ima** stranu Napajanje (crn ekran, mirovanje na bateriji i struji, poklopac, taster); zaključan ekran se od 2026-12-19 gasi posle 1 min | ostaje: zatamnjenje pre gašenja i profil napajanja |
| Ažuriranja | Discover: broj ažuriranja u bočnoj traci (677), ikonica u traci, strana "Updates" u podešavanjima; izvori: paketi, Flatpak (Fedora + Flathub), firmver | `apt` u terminalu | panel "Ažuriranja" sa brojem u traci |
| Dozvole programa | strana "Application Permissions" (šta koji program sme: snimak ekrana, lokacija...) | **ima** (deljenje i snimak ekrana; pamti se samo zabrana) | kamera i mikrofon kasnije |
| Telefon | KDE Connect (obaveštenja, fajlovi, međuspremnik sa telefonom; port 1716) | **ima** strana "Telefon" preko `kdeconnect-cli` (paket se instalira ručno) | proba na uređaju |
| Udaljeni desktop | `krdp` (RDP server) i `krfb` (VNC), strana u podešavanjima | naš VNC server, strana "Udaljeni desktop" (22); RDP nema | proba na uređaju |
| Sef | Plasma Vault (šifrovan folder iz trake) | **ima** (`gocryptfs`, Podešavanja → Bezbednost) | — |
| Međuspremnik | istorija međuspremnika u traci (Klipper) | **ima** (tekst i slike) | — |
| Raspored prozora | pločice 25/50/25 sa razmakom 4, pregled svih prozora | slaganje postoji | uporediti raspored pločica |
| Programi | Dolphin, Konsole, Kate, Okular, Gwenview, Ark, KCalc, Filelight, Spectacle, Elisa, sistemski monitor, podaci o sistemu, upravnik particija, skener, LibreOffice | deo postoji | kalkulator, arhive, pregled zauzeća diska |
| Sistem | `systemd-oomd`, `zram`, `tuned-ppd`, `firewalld` (zona FedoraWorkstation), SELinux enforcing, `fwupd`, `toolbox` | isto kroz `cloudandbear-tools` | ništa novo |
| Podešavanja | 83 strane; grupe: izgled, radni prostor, bezbednost i privatnost, jezik i vreme, sistem, hardver, mreža | deo postoji | spisak grupa kao uzor za raspored naših Podešavanja |

Ne kopirati: 2.806 paketa i mnogo pozadinskih servisa (Akonadi, Baloo, `abrt`, `packagekit` nosi 14 s dizanja); otvoreni
portovi 1716 (KDE Connect), 5355 i 27500 prema mreži.

## Podrazumevani programi po okruženju (Markov zahtev, 2026-12-19)

**Zahtev:** svako okruženje (DevOps, Cloud, Network, Security) treba da ima svoje podrazumevane programe, one koji odgovaraju
tom poslu, a ne isti skup u svima.

**Sada** (`DockViewModel`, spisak je upisan u kod): okruženja već imaju različite programe u doku levo, ali to su uglavnom isti
naši ugrađeni programi u drugom redosledu:

| Okruženje | Programi u doku sada |
|---|---|
| DevOps | Terminal, Kontejneri, Servisi, Uređivač teksta, Fajlovi |
| Cloud | Kubernetes, Kontejneri, Terminal, Firefox, Uređivač teksta |
| Network | Mreža, Terminal, Sistem, Servisi |
| Security | Terminal, Servisi, Mreža, Kontejneri, Sistem, Podešavanja |

Uz to još nije urađeno (vidi `docs/DESKTOP.md`, "Dok i okruženja"): razdvajanje prozora po okruženju, kačenje i otkačivanje
programa po okruženju, pamćenje izbora.

**Skup po okruženju** (Marko je 2026-12-19 prihvatio nacrt "za sada"; može da se menja; alati su iz RHEL-a, Fedore i našeg
`cloudandbear-tools`):

| Okruženje | Programi i alati |
|---|---|
| DevOps | Terminal, uređivač koda, Git, Kontejneri (Docker/Podman), Servisi, kutije sa alatima (`distrobox`), CI/CD pregled, Fajlovi |
| Cloud | Kubernetes (`kubectl`, `helm`, `k9s`), Kontejneri, pregledač sa konzolama oblaka, Terraform/OpenTofu, Terminal |
| Network | Mreža (veze, Wi-Fi, VPN), zaštitni zid, alati za dijagnostiku (ping, trasa, DNS, portovi, snimanje saobraćaja), udaljeni pristup (SSH/RDP), Terminal |
| Security | kartica Bezbednost (SELinux, zid, USB), provera usklađenosti (`oscap`), dnevnik i audit, ključevi i lozinke, šifrovan sef, Cockpit |

**Pretpostavke za izradu** (Claudeov predlog, Marko ih nije posebno potvrdio):
- "Podrazumevani" znači zakačene programe u doku tog okruženja; prečice i tipovi fajlova ostaju isti u svim okruženjima.
- Fajlovi, Podešavanja i pregledač su dostupni svuda (Start i donja traka), a dok okruženja nosi samo ono što je za taj posao.
- Program koji nije instaliran se u doku ne prikazuje (kao sada); alati koji fale stižu paketom `cloudandbear-tools`, ne pri
  prvom otvaranju okruženja.

## Snimak ekrana kao u Fedori (Markov uzor, 2026-12-19)

Uzor: Spectacle u Plasmi, slika `snapshots/fedora45/24-snimak-ekrana-isecanje.png`. Marko hoće da naše isecanje radi tako.

**Sada u C&B-u:** Print Screen otvara isecanje dela ekrana (prevlačenjem), Shift+Print Screen snima ceo ekran; snimak ide u
`~/Pictures/Snimci` i u međuspremnik. Posle prevlačenja se odmah snima, bez dorade.

**Šta uzor ima, a mi nemamo:**
- Izabrani pravougaonik ostaje na ekranu i **može da se popravi**: osam ručki na uglovima i stranicama, pomeranje celog okvira;
  ostatak ekrana je zatamnjen.
- **Veličina izbora** ispisana uz okvir (`1.200×476`).
- **Traka radnji ispod okvira:** Prihvati, Otkaži, Sačuvaj, Sačuvaj kao, Kopiraj, Izvuci tekst (OCR), Izvezi.
- **Traka alata iznad okvira** za crtanje po snimku pre čuvanja: poništi/ponovi, izbor, olovka, marker, linija, strelica,
  pravougaonik, elipsa, zamućenje/pikselizacija, tekst, redni brojevi.
- **Traka na dnu ekrana dok traje snimanje** (slika `25-snimak-ekrana-ceo-prikaz.webp`): "Novi snimak" (izbor: deo ekrana, ceo
  ekran, prozor), "Novo snimanje" (video snimak ekrana) i "Opcije"; stoji na sredini naše donje trake, a ostatak ekrana je zatamnjen.

**Predlog redosleda:** (1) okvir sa ručkama, veličina i traka radnji (Kopiraj, Sačuvaj, Otkaži; Enter prihvata, Esc otkazuje);
(2) alati za crtanje: strelica, pravougaonik, olovka, tekst, zamućenje; (3) traka na dnu sa izborom načina (deo, ceo ekran, prozor) i opcijama; (4) video snimak ekrana i izvlačenje teksta, ako bude
potrebe (video traži kodiranje, tekst OCR paket).

## Ranije otvoreno (iz rada na osnovama, 2026-12-19)

- ~~Sat, mreža i zvuk u donjoj traci~~: urađeno 2026-12-19 (stanje, napajanje i sat su desno u traci dole, meniji izlaze odozdo).
- ~~`firefox-esr` kao obavezna zavisnost~~: urađeno 2026-12-19.
- GPU ubrzanje za programe (`linux-dmabuf`), prevlačenje između programa, slika iz programa u međuspremnik desktopa.
- Snimci ekrana privremeno u folder "linux screenshots" na uređaju (čeka da uređaj bude dostupan).
