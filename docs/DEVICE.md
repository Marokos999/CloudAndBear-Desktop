# CloudAndBear.Device: desktop na Debianu (DRM)

`src/CloudAndBear.Device` je domaćin koji pokreće isti desktop (`CloudAndBear.Ui`) na pravom ekranu Debiana, bez X11 i Waylanda: Avalonia crta preko DRM/KMS, a ulaz čitamo sami.

| Fajl | Šta radi |
|---|---|
| `Program.cs` | bira grafičku karticu na kojoj je ekran (laptop ima dve), pokreće Avaloniju na DRM-u, daje servisima zajednički raspored tastature |
| `CardWait.cs` | pre otvaranja ekrana čeka do 5 s da grafička kartica bude slobodna |
| `ScreenOutput.cs`, `ExternalMonitor.cs`, `ExternalScreen.cs` | monitor na drugoj grafičkoj kartici: prošireni desktop ili preslikavanje (vidi `docs/MONITOR.md`) |
| `KeyboardInputBackend.cs` | čita tastature iz `/dev/input` (hot-plug na sekundu), gasi tastere virtuelnog terminala iza desktopa (`K_OFF`), vraća ih pri izlasku |
| `KeyTranslator.cs` | čista logika: evdev kod → Key, tekst, modifikatori, Caps Lock, AltGr, rasporedi, Alt+Shift (proverena običnim testom) |
| `PointerInput.cs` | miš i touchpad preko libinput-a (hot-plug na sekundu, tap-to-click, točkić i skrol sa dva prsta; dugmad miša: levo, desno, srednje, nazad i napred, `MouseButtons.cs`) |

Kursor miša crta `DesktopView` (Avalonia ga na DRM-u ne crta). Rasporedi tastature (US, SR, SR-US) su u `CloudAndBear.Ui/Input`; izbor se pamti u fajlu `layout`, a podešavanja (pozadina, automatsko zaključavanje) u `settings.json`, oba u folderu stanja (vidi niže).

## Pod kojim nalogom radi desktop

Od 2026-11-28 (Markova odluka) desktop radi kao **korisnik računara**: njegovi fajlovi, njegov Terminal sa `sudo`, zaključani ekran traži njegovu lozinku.

- Nalog bira `cloudandbear-desktop-generator` (`/usr/lib/systemd/system-generators`, pri dizanju i `daemon-reload`): ime iz `/etc/cloudandbear/desktop-user`, inače prvi (po uid-u) običan korisnik iz grupe `sudo`. Piše dodatak servisu: `User=`, kućni folder i dodatne grupe (video, input, render, audio, bluetooth, netdev, systemd-journal), bez menjanja članstva korisnika. **Grupu `docker` servis ne daje sam** (praktično je root): imaju je samo nalozi koje je admin stavio u nju (Podešavanja, Nalozi i SSH, dugme "Uključi Docker" preko `pkexec user-admin docker IME on|off`; važi od sledeće prijave). Izuzetak je živi sistem (`boot=live`). Provereno: systemd uz `SupplementaryGroups=` zadržava i grupe korisnika iz `/etc/group` (WSL, systemd 259). Rezultat: `systemctl cat cloudandbear-desktop`.
- Bez takvog korisnika (živi sistem pri dizanju) ostaje sistemski nalog `cloudandbear` (stanje u `/var/lib/cloudandbear`). U `desktop-user` se upiše `cloudandbear` da se to zadrži.
- Stanje korisnika je u `~/.config/cloudandbear`. Prvi put se prenose podešavanja i raspored ranijeg sistemskog naloga, uz **"zaključan pri pokretanju"** (može se isključiti u Podešavanjima); i nov korisnik je podrazumevano zaključan, i zaključa se posle prvog pokretanja.
- polkit pravilo daje korisniku iz grupe `sudo`, samo iz lokalne aktivne sesije, isto što i ranije nalogu (restart, isključenje, mreža, prenosivi diskovi, osvežavanje spiska paketa, vremenska zona i vreme preko mreže). Stavka **Terminal (sudo)** u pokretaču se tada ne prikazuje, jer običan Terminal ima `sudo`.
- Proverava se bez uređaja sa `sh tests/linux/probe-generator.sh`. Provereno u VM-u (2026-11-28, korisnik `live`): desktop radi kao korisnik sa dodatnim grupama, prenos stanja i zaključani ekran sa njegovom lozinkom, terminal (`whoami`, grupe, `docker`, `nmcli`), osvežavanje spiska paketa bez lozinke i Fajlovi u `/home`. **Na laptopu još nije.**

## Miš, dodirna tabla i tastatura

Od 2026-11-29 se sve podešava u Podešavanjima i važi odmah, za svaki priključen uređaj (`PointerConfig.cs`, `Ui/Services/InputSettings.cs`; pamti se u `settings.json`).

- **Miš:** brzina i ubrzanje pokazivača, zamenjeni tasteri, brzina i smer točkića, i "Desni klik" koji uz desni taster dodeljuje i dugme "nazad", "napred" ili srednje (kad je desni taster pokvaren).
- **Dodirna tabla:** uključena ili ne (i "isključi dok je priključen miš"), brzina, dodir kao klik (jedan, dva, tri prsta: levi, desni, srednji), dodir pa prevlačenje, desni klik **pritiskom sa dva prsta** (podrazumevano, kao u Windows-u) ili u donjem desnom uglu, brzina i smer skrolovanja, mirovanje dok se kuca.
- **Tastatura:** raspored, odlaganje i brzina ponavljanja (jezgro za desktop, `wl_keyboard.repeat_info` za programe), Num Lock pri pokretanju. Rade numerički deo (sa Num Lock-om i bez njega, uz Shift pomera; na SR rasporedu je tačka zarez), lampice za Num Lock i Caps Lock, taster "meni" i Shift+F10 (meni u Fajlovima i na desktopu), PrintScreen (uzima ga desktop za snimak ekrana, programi ga ne dobijaju), Pause, Scroll Lock, F13-F24 i tasteri za pregledač (programi ih dobijaju) i tasteri za muziku (pusti ili pauziraj, sledeća, prethodna, stani: desktop ih šalje programu koji pušta, preko MPRIS-a na D-Bus-u, i kad je ekran zaključan; programi ih više ne dobijaju kao tastere). Num Lock i Caps Lock programi dobijaju onako kako ih vodi uređaj.
- **Provera miša i tastature** (u Podešavanjima): ispisuje poslednje dugme, točkić ili taster koji je stigao; ono što se tu ne vidi ne stiže do desktopa.
- Dnevnik (`journalctl -b | grep "Unos:"`) beleži svaki miš i dodirnu tablu i svako dugme koje prvi put stigne.
- **Nema:** drugi rasporedi osim US, SR i SR-US, brzina dvoklika, pokreti sa više prstiju, ekrani na dodir.
- **Provereno** (2026-11-29): provere uređaja, ljuske i protokola (`wl_keyboard.repeat_info`, Num Lock i Caps Lock), i u VM-u (paket `+202611291503`): numerički deo u Terminalu sa Num Lock-om i bez njega i njegova lampica, ponavljanje 500 ms i 30 u sekundi na tastaturi, virtuelna dodirna tabla (dodir i pritisak sa dva prsta otvaraju meni), "desni klik" na dugmetu nazad, zamenjeni tasteri i taster "meni". **Na laptopu** (isti paket) po javljanju sve radi osim desnog tastera spoljnog miša; lampice i tasteri za muziku nisu posebno potvrđeni.
- **Miš sa mrtvim desnim tasterom** (ARESON, `25a7:2410`, snimljeno na laptopu 2026-11-29): levi, srednji i bočni taster šalju zapise, a desni ne šalje ništa ni na jedan od tri HID interfejsa (`/dev/hidraw*`), iako miš prijavljuje pet tastera. Klik ne stiže do jezgra, pa je kvar u mišu; zaobilazi se preko "Desni klik" na bočnom dugmetu ("I dugme napred"), što na laptopu radi.

## Napajanje

Kartica "Napajanje" u Podešavanjima (`PowerSettings`, `settings.json`; odluke donosi `DesktopViewModel.Power.cs`, jednom u sekundi preko `CheckIdle`):

- **Ekran postaje crn** posle 1 do 30 minuta bez miša i tastature (podrazumevano 10): crn sloj preko svega i spušteno pozadinsko svetlo na najmanji stepen usluge (5 %). Svetlina pre toga se pamti u `screen-off-brightness` pored `settings.json`, pa se posle pada desktopa vraća pri sledećem pokretanju (`ScreenBlanker`). Prvi unos budi ekran, a taster se ne ukucava u program ispod. Nije pravi DPMS (monitor bez pozadinskog svetla ostaje upaljen, crn), jer bi Avalonijin DRM izlaz pri isključenom CRTC-u mogao da pukne; to se radi tek kad se proveri na laptopu.
- **Mirovanje (suspend)** posle zadatog vremena, zasebno na bateriji (podrazumevano 30 minuta) i na struji (nikad): prvo zaključa ekran (ako nalog ima lozinku), sačeka 400 ms da se zaključan ekran nacrta, pa `systemctl suspend`. Greška se prikazuje kao obaveštenje. Dugme "Mirovanje" u pokretaču radi isto.
- **Šta zaustavlja mirovanje:** program koji traži da ekran ostane upaljen (Wayland `zwp_idle_inhibit_manager_v1`, kao video u pregledaču) i program preko celog ekrana. Tada se ne gasi ekran, ne zaključava se i ne uspavljuje računar.
- **Poklopac laptopa** (`PowerInput`, `EV_SW`/`SW_LID` iz `/dev/input`): mirovanje, samo zaključavanje ili ništa; uz spoljni monitor (proširen desktop) samo zaključava, jer je laptop u dok stanici. **Taster za napajanje**: pita da li da isključi računar (podrazumevano), uspavljuje ili ne radi ništa; **taster za mirovanje** (`KEY_SLEEP`, `KEY_SUSPEND`) uvek uspavljuje. Na zaključanom ekranu taster napajanja ne otvara pitanje.
- **logind ne obrađuje ništa od toga dok desktop radi:** `PowerInput` drži blokirajući inhibitor (`systemd-inhibit --what=handle-lid-switch:handle-power-key:handle-suspend-key:handle-hibernate-key ... cat`; pušta se kad desktop padne, jer mu se zatvara cev). Ako se inhibitor ne dobije, događaji se ne prosleđuju i poklopac i tastere vodi logind (inače bi se uspavljivalo dvaput). Polkit pravila (`cloudandbear-desktop.rules`) dozvoljavaju mirovanje i ta četiri inhibitora.
- **Budenje iz mirovanja** koje je pokrenuo neko drugi (`systemctl suspend` iz Terminala): `DetectResume` poredi vreme od pokretanja računara (`/proc/uptime`, računa mirovanje) sa monotonim; razlika veća od 10 s znači budenje, pa se ekran zaključava. Sat računara se ne gleda, jer ga mreža pomera.
- **Nema:** pravi DPMS, zatamnjivanje pre gašenja, profil napajanja (`power-profiles-daemon`), dizanje računara na poklopac, zatvoren poklopac uz ogledalo (kopiran monitor se ne prepoznaje kao dok stanica).
- **Provereno** (2026-12-02): 41 headless provera (podešavanja, kartica, crn ekran i svetlina, idle-inhibit i ceo ekran, mirovanje na struji i bateriji, poklopac, tasteri, budenje, `ScreenBlanker`), 10 provera `PowerInput` i proba protokola `zwp_idle_inhibit_manager_v1` prema pravom `libwayland-client`. U VM-u (paket `+202612021334`): logind inhibitor se drži dok desktop radi, ekran postaje crn posle 1 minuta i miš ga vraća, virtuelni poklopac (uinput `SW_LID`) zaključava, a sa mirovanjem prvo zaključa pa traži suspend (sa maskiranim `suspend.target` greška se prikazuje), ACPI taster napajanja pita "Isključiti računar?" umesto da logind isključi VM (a na zaključanom ekranu ne radi ništa), dugme "Mirovanje" u pokretaču. **Na laptopu** (Acer Nitro, paket `+202612021445`, ručno, 2026-12-02): Marko je prošao spisak (dugme "Mirovanje", poklopac, taster napajanja, crn ekran, buđenje) i javio da sve prolazi; pojedinosti nisu zabeležene. **Nije proveren:** video u pregledaču sa `idle-inhibit`. Posle `systemctl restart cloudandbear-desktop` u VM-u (živa slika sa automatskom prijavom na tty1) servis je ostao zakočen dok se konzola ne zaustavi, pa se tamo koristi `stop`, pa `start`; to nije novo.

## Ekran

Kartica "Ekran" u Podešavanjima (`DisplaySettings`, `settings.json`) i red "Rezolucija monitora" u kartici "Spoljni monitor":

- **Razmera** 100 do 300 % u koracima od 25, **važi odmah** za ceo desktop i oba ekrana (jedna zajednička površina, pa jedna razmera). `Program.ApplyScale` menja `ScreenOutput.Scaling`, javlja Avaloniji novu razmeru i veličinu, preračunava raspored ekrana i miša i javlja programima. `--scale=` u komandi ima prednost nad podešavanjem. Spoljni programi dobijaju razmeru kao `wl_output.scale` (zaokružena naviše: 150 % je 2) i crtaju sliku većom; `wl_surface.set_buffer_scale` se prima, pa im je površina u merama desktopa (slika od 400 tačaka sa razmerom 2 je površina od 200), a kursor se prikazuje u istim merama. Program koji ne poznaje razmeru crta 1x i desktop ga razvlači (nije oštar).
- **Rezolucija i osvežavanje ekrana računara:** spisak načina iz DRM-a (`DisplayModes`, `DisplayService`; preporučeni prvi, pa ostali od najveće rezolucije), izbor se odmah pamti, ali **važi tek posle ponovnog pokretanja desktopa** (Avalonijin DRM izlaz se ne može preusmeriti dok radi). `PanelOutput` ga pravi u izabranom načinu: kad se redosled načina poklapa sa libdrm-om, izlaz dobija tačan način (i osvežavanje), inače samo rezoluciju (`VideoMode`); ako ni to ne uspe, radi preporučeni kao pre. Dugme "Primeni (ponovo pokreni desktop)" pita (uz nesačuvane izmene), pa izlazi sa kodom 75: systemd ga posle dve sekunde ponovo pokreće (`Restart=on-failure`), a otvoreni prozori se zatvaraju.
- **Rezolucija i osvežavanje spoljnog monitora:** važi odmah (`ExternalScreen` se otvara iznova, slika kratko trepne), samo uz proširenu radnu površinu; uz istu sliku rezolucija je kao na računaru.
- **Nema:** razmera po ekranu, rotacija, noćno svetlo, preporučena razmera prema veličini ekrana, promena načina ekrana računara bez ponovnog pokretanja.
- **Provereno** (2026-12-02): 20 headless provera (podešavanja i granice razmere, kartica, izbor načina, pitanje pre ponovnog pokretanja, razmera do spoljnih programa), 16 provera izbora načina rada (`DisplayModes`) i proba protokola prema pravom `libwayland-client` (`wl_output.scale`, `buffer_scale` 2 i neparne slike). U VM-u (paket `+202612021358`): spisak načina iz DRM-a, razmera 150 % menja ceo desktop odmah i klik pogađa pravo mesto, izbor 1600 × 900 i "Primeni" ponovo pokreću desktop (izlaz 75, servis ide sam, konzola se ne vraća) u novoj rezoluciji (`Ekran Virtual-1: 1600 × 900, 60 Hz.` u dnevniku), pa povratak na preporučeni. **Na laptopu** (paket `+202612021445`, ručno, 2026-12-02): razmera, rezolucija i osvežavanje panela i spoljni monitor prošli su po spisku ("sve prošao"). **Nije zabeleženo:** koji su načini ponuđeni (144 i 60 Hz), da li je spoljni monitor bio priključen i oštrina pregledača na razmeri većoj od 100 %. Avalonijin spisak načina i libdrm-ov moraju imati isti redosled; ako nemaju, dnevnik kaže "osvežavanje se ne može izabrati" i bira se samo rezolucija.

## Rasporedi tastature i formati

Kartica "Tastatura" (spisak uključenih rasporeda) i "Datum i vreme" (sat i datum) u Podešavanjima:

- **Svi rasporedi xkeyboard-config-a** (`LayoutCatalog` čita `/usr/share/X11/xkb/rules/evdev.lst`, paket `xkb-data`): pretraga po nazivu ili oznaci ("nemački", `de`), pa izbor dodaje raspored. Najviše **4 uključena** (xkb, pa i Wayland, imaju najviše četiri grupe); podrazumevano su US, SR i SR-US, a mogu se ukloniti. Alt+Shift kruži kroz uključene.
- **Kako rade:** `XkbTables` pita `libxkbcommon` za slova svakog tastera na četiri nivoa (bez Shift-a, Shift, AltGr, Shift+AltGr), pa naši programi dobijaju ista slova kao i ručne tabele (`KeyboardLayout.FromXkb`). Spoljni programi dobijaju XKB raspored sa po jednom grupom za svaki uključeni (`Keymap.Source`), i **u hodu**: kad se spisak promeni, `Compositor.SetLayouts` ponovo sastavlja raspored i šalje novi `wl_keyboard.keymap` svima. Oznaka u traci je kratka ("DE"). Spisak se pamti u fajlu `layout` (prva linija izabrani, druga uključeni; stariji fajl sa jednom linijom znači podrazumevane).
- **Mrtvi tasteri** (´ ` ^ ~ ¨ na mnogim rasporedima): programi ih spajaju sa sledećim slovom, a naši programi upisuju sam znak (nema spajanja). Rasporedi bez mrtvih tastera (`de(nodeadkeys)`) rade isto svuda. Taster pored levog Shift-a (86) na drugom, trećem i četvrtom rasporedu u programima može da pokaže slovo prvog rasporeda kad ga drugi ne definiše (ponašanje xkb-a).
- **Sat i datum:** 24 ili 12 sati i oblik datuma (2.12.2026., 02/12/2026, 2026-12-02, 12/2/2026) za sat i datum u traci (`FormatSettings`).
- **Nema:** jezik desktopa (tekst je na srpskom), sistemski raspored za konzolu (`localectl`), prelazak sa jednog rasporeda na drugi po programu, više od 4 rasporeda.
- **Provereno** (2026-12-02): headless provere (katalog, pamćenje i granice, kartica, sat i datum) i proba prema pravom xkbcommon-u u WSL-u (nemački, francuski, ruski, srpska latinica, mrtvi tasteri; grupe u keymap-u daju ista slova kao desktop; spisak se menja u hodu i stiže do pokrenutog klijenta). U VM-u (paket `+202612021426`): katalog iz pravog `xkb-data` (nemački, 14 varijanti), dodavanje `de(nodeadkeys)` iz kartice, Alt+Shift tri puta daje "DE" u traci, a u Terminalu fizičko Y daje `z`, Shift+2 `"` i AltGr+Q `@`; izbor ostaje posle ponovnog pokretanja desktopa; 12 sati i ISO datum u traci. **Na laptopu** (paket `+202612021445`, ručno, 2026-12-02): nemački raspored sa Alt+Shift, pravi Firefox ili Chrome na novom rasporedu i 12/24 sata sa oblikom datuma prošli su ("sve prošlo"); koji je pregledač probao nije zabeleženo.

## Pristupačnost i dvoklik

- **Veličina teksta** (uobičajena, 110, 125, 150 %) i **veličina kursora** (uobičajen, 150, 200, 300 %) u kartici "Pristupačnost": važe odmah. Tekst menja veličine slova iz `Tokens.axaml` (`AccessibilityTheme`, resursi aplikacije imaju prednost nad temom; sat na zaključanom ekranu ostaje), a ceo ekran uvećava "Razmera" iznad. Kursor desktopa i kursor spoljnih programa se množe istim procentom.
- **Brzina dvoklika** (200 do 1000 ms, podrazumevano 500) u kartici "Miš": `TapSettings` je `IPlatformSettings` koji Avaloniji daje vreme dvoklika iz podešavanja svaki put kad ga pita.
- **Nema:** lepljivi tasteri, visok kontrast, čitač ekrana.
- **Provereno** (2026-12-02): headless provere (vrednosti, kartica, slova 150 %, kursor dvostruko veći, povratak) i `TapSettings`. U VM-u: tekst na 150 % (ništa se ne seče u Podešavanjima i traci), kursor 300 %, i dvoklik: sa 200 ms spor dvoklik (450 ms) u Terminalu ne bira reč, a brz (bez pauze) bira. **Na laptopu** (paket `+202612021445`, ručno, 2026-12-02): tekst 150 %, kursor 300 % i klizač dvoklika prošli ("sve tri prošle").

## Nalozi i SSH

Kartica "Nalozi i SSH" u Podešavanjima: spisak naloga (uid od 1000, iz `/etc/passwd`; administrator je u grupi `sudo`), dodavanje naloga i uključivanje ili isključivanje SSH servera. Spisak i stanje (`systemctl cat/is-active/is-enabled ssh.service`) se čitaju bez posebnih prava, a **izmene idu u prozor terminala preko `pkexec`**, gde se kuca lozinka administratora (isto kao u Programima i Servisima; polkit akcija `org.cloudandbear.users` uvek traži `auth_admin`, bez izuzetka u pravilima).

- **Novi nalog** (`/usr/lib/cloudandbear/user-admin add IME admin|user`): ime je mala slova bez kvačica, cifre, `_` i `-` (najviše 31 znak, kao u Debianu), proverava se u desktopu i opet u skripti; pravi nalog sa home folderom, daje mu zvuk, grafiku, tastaturu, Bluetooth i mrežu (grupe koje postoje) i `sudo` ako je administrator, pa traži lozinku (`passwd`, tri pokušaja). Bez terminala lozinka dolazi sa standardnog ulaza (provera).
- **Docker pristup** (`user-admin docker IME on|off`, 2026-12-02): dugme uz svaki nalog kad grupa `docker` postoji (paket `docker.io`); `adduser` ili `deluser` iz grupe. Radi samo za naloge od uid-a 1000 (ne za root), idempotentno, a poruka kaže da je Docker praktično root i da važi od sledeće prijave. Uključen Docker se vidi u opisu naloga ("Docker (root)"). Proba na pravom Linuxu: `tests/linux/probe-user-admin.sh` (WSL, 33 provere).
- **SSH** (`user-admin ssh on|off`): `systemctl enable --now` ili `disable --now ssh.service`. Bez paketa `openssh-server` dugme je isključeno i kartica to kaže. Kad SSH radi, kartica pokazuje kako se prijavljuje (`ssh nalog@ime-racunara`).
- **Nema:** uklanjanje naloga, promena lozinke postojećeg naloga (komanda `passwd`), prijava drugog korisnika na desktopu (desktop je jedan proces jednog naloga).
- **Provereno** (2026-12-02): headless provere (ime, spisak iz `passwd`/`group`, naredbe, kartica, SSH stanja), proba skripte `tests/linux/probe-user-admin.sh` (odbija loša imena, postojeći nalog, prekratku lozinku; pravi nalog sa grupama i lozinkom i briše ga) i proba paketa. U VM-u: kartica pokazuje nalog i SSH ("radi i pokreće se sa računarom", `ssh live@cloudandbear`), "Dodaj nalog" otvara terminal, lozinka se kuca u njemu, nalog nastaje sa grupama audio, video, plugdev, input, render, netdev, bluetooth, a spisak u kartici se osveži čim se proces završi. Uključivanje i isključivanje SSH-a se u VM-u nije probalo (SSH je jedini put do VM-a); `pkexec` u živom sistemu ne traži lozinku (live-config pravilo), pa se njen unos nije video. **Na laptopu** (paket `+202612021445`, ručno, 2026-12-02): probni nalog je nastao i pojavio se u spisku ("sve tri prošle"); da li je SSH uključivan i isključivan nije zabeleženo.

## Spoljni programi (Wayland)

Protokoli koje nudimo: `wl_compositor`, `wl_subcompositor`, `wl_shm`, `wl_output`, `wl_seat`, `wl_data_device_manager`, `xdg_wm_base`, `wp_viewporter`, `xdg_activation_v1` i `zwp_idle_inhibit_manager_v1` (ekran ostaje upaljen dok program pušta video). Desktop je i Wayland server (`src/CloudAndBear.Wayland`, biblioteka NWayland.Server): utičnica `wayland-cab` u `XDG_RUNTIME_DIR`, a `WAYLAND_DISPLAY` nasleđuje sve što desktop pokrene, pa program radi i iz našeg Terminala. Prozor programa je i naš prozor (ivice, traka, Alt+Tab), a naslovnu traku sa dugmadima crta sam program; prečice desktopa program ne dobija, a dok je ekran zaključan ne dobija ništa. Plan i stanje po fazama: `docs/KORAK-5.md` (Firefox ESR radi od faze 2).

- **Pokretač** prikazuje instalirane programe iz `.desktop` fajlova (`~/.local/share/applications`, `/usr/share/applications` i ostali iz `XDG_DATA_DIRS`), sa PNG ikonom; spisak se čita pri svakom otvaranju. Programi za terminal se otvaraju u našem Terminalu, a grafički svaki u svojoj korisničkoj systemd jedinici (`cab-app-…`, treba `dbus-user-session`).
- **Radi:** meniji i oblačići (i preko ivice prozora; ostaju na ekranu), kursor programa, međuspremnik za tekst zajednički sa uređivačem i terminalom (do 10 MB), točkić i dva prsta, programovo uvećanje, umanjivanje i prevlačenje prozora, i ceo ekran (video, igre: bez okvira i preko trake, na ekranu na kom je prozor).
- **Dugmad miša:** desktop prenosi levo, desno, srednje i bočna "nazad" i "napred" (kao dugmad `BTN_SIDE`/`BTN_BACK` i `BTN_EXTRA`/`BTN_FORWARD` ili tastere `KEY_BACK`/`KEY_FORWARD`). Svako dugme koje prvi put stigne beleži se u dnevniku: `journalctl -b | grep "Unos:"` (slova se ne beleže). Ostala dugmad (na primer za prste ili makroe) se ne prenose. Provereno u VM-u (2026-11-29, paket `+202611291415`, probni miš i Chromium 156): nazad, napred i desni klik rade. **Na laptopu još nije** (tamo ni desni klik nije radio, a u VM-u se ta greška nije javila ni sa ranijim paketom).
- **Spoljni monitor:** programi vide i drugi ekran, a meniji ostaju na ekranu na kom se otvaraju (vidi `docs/MONITOR.md`).
- **Okvir programa:** tuđi programi sami crtaju naslovnu traku i dugmad (desktop ne nudi `xdg-decoration`), a od desktopa dobijaju tanku ivicu za promenu širine i visine; umanjivanje, uvećanje, zatvaranje i prevlačenje rade iz njihove trake. GTK-u (Firefox, Chrome) se kaže da pokaže sva tri dugmeta (`gtk-decoration-layout=:minimize,maximize,close` u `$XDG_RUNTIME_DIR/cloudandbear-xdg`, preko `XDG_CONFIG_DIRS`); korisnikov `~/.config/gtk-*/settings.ini` ima prednost. Program koji sam ne crta okvir (na primer `mpv`) ostaje bez dugmadi: zatvara se sa Alt+F4 ili iz menija na traci.
- Okvir programa je proveren u VM-u (2026-11-29, paket `+202611291350`) sa Chromium-om 156: samo njegova traka sa tri dugmeta, uvećanje i vraćanje, prevlačenje za traku sa karticama, promena širine i visine za ivicu, ceo ekran iz prvog klika, umanjivanje, vraćanje sa trake i zatvaranje. **Na laptopu** Google Chrome tako radi (potvrđeno ručno, 2026-11-29). Firefox i drugi programi posle ove izmene još nisu provereni.
- **Otvaranje fajlova i linkova:** `xdg-open` i programi (Firefox: "otvori preuzet fajl", "prikaži u fascikli") koriste `/usr/share/applications/cloudandbear-mimeapps.list`: tekst u naš uređivač, slike u Slike, folderi u Fajlove (preko `CloudAndBear.Device --open`, koji javi pokrenutom desktopu preko `$XDG_RUNTIME_DIR/cloudandbear-open.sock`), web adrese, HTML i PDF u Firefox ESR. Fajlovi vrste koje desktop ne otvara (PDF, video...) otvaraju program koji `xdg-mime` izabere. Korisnikov izbor u `~/.config/mimeapps.list` ima prednost. Program koji traži da dođe napred (`xdg-activation`) dolazi napred, osim na zaključanom ekranu.
- **Sesija:** desktop pri pokretanju učita nove korisničke jedinice, uveze `WAYLAND_DISPLAY` i ostalo u korisnički systemd i pokrene PipeWire.
- Grafička kartica za programe (`linux-dmabuf`, od 2026-12-20): programi šalju slike sa kartice, desktop ih crta kao teksture; isključuje se u Podešavanjima ("GPU ubrzanje programa"). Video formati sa više ravni se ne nude.
- **Još ne radi:** prevlačenje između programa, X11 programi (na primer Steam). Programima na Electronu se kaže da koriste Wayland (`ELECTRON_OZONE_PLATFORM_HINT`); sa pravim takvim programom nije probano.
- Restart ili nadogradnja desktopa zatvara spoljne programe.
- Tuđi program ne može da obori desktop: neispravan se odjavljuje, a njegova deljena memorija se čita kao fajl.
- Traženje grešaka (dodatak servisu): `CLOUDANDBEAR_WAYLAND_TRACE=1` ispisuje sve poruke, `CLOUDANDBEAR_WAYLAND_TIMING=1` broj slika u sekundi. Poruke desktopa su u dnevniku sesije, pa ih `journalctl -u` ne vidi: `journalctl -b | grep Wayland`.
- Provera servera na Linuxu (WSL ili VM): `dotnet publish tests/CloudAndBear.Probe.Wayland -r linux-x64 --self-contained -c Release -o publish-wayland`, pa `./publish-wayland/CloudAndBear.Probe.Wayland`.

## Opcije

`CloudAndBear.Device --card=/dev/dri/card1 --scale=1.5` (bez opcija: kartica sa priključenim ekranom, razmera 1.0).

## Prečice (uređaj i pregled)

Ctrl+Alt+L zaključava ekran (vidi niže), Ctrl+Alt+Q izlazi u konzolu (servis vraća prijavu na tty1, radi i zaključano), Alt+Shift menja raspored tastature (ili klik na oznaku u traci), ostalo je u `docs/DESKTOP.md`. Desni Alt je AltGr na srpskim rasporedima (treći nivo slova, bez Alt-a), a na US rasporedu običan Alt.

## Paketi na Debianu

Biblioteke koje DRM stek traži: `libgl1 libfontconfig1 libdrm2 libegl1 libgbm1 libinput10 libevdev2 libgl1-mesa-dri libegl-mesa0 libpam0g` (PAM za zaključani ekran), **font `fonts-dejavu-core`** (terminal i Kontejneri koriste monospace), `kbd` (`kbd_mode` pri izlasku), `polkitd`, `pkexec`, `systemd`, `alsa-utils` (zvuk), `udisks2` i `ntfs-3g` (prenosivi diskovi), `bluez` i `rfkill` (Bluetooth), `libxkbcommon0`, `xkb-data`, `libwayland-client0`, `dbus-user-session` i `libnotify4` (spoljni programi i njihova obaveštenja), `pipewire-audio` i `rtkit` (zvuk za programe, i Bluetooth slušalice), `alsa-ucm-conf` (profili zvučnih kartica na laptopima; bez njega PipeWire na SOF karticama daje samo "Stereo" izlaz), `libavcodec61` (AAC i H.264 u pregledaču), `xdg-utils`, `file`, `shared-mime-info` i `desktop-file-utils` (otvaranje fajlova i linkova). Po želji `network-manager` (Mreža), `docker.io` (Kontejneri), `kubectl` (Kubernetes), `firmware-sof-signed` (zvuk na novijim Intel laptopima; non-free-firmware). Sve ovo je u `Depends`/`Recommends` paketa `cloudandbear-desktop` (vidi niže). **Pazi:** slika CloudAndBear ima `APT::Install-Recommends "false"`, pa se `Recommends` ne instaliraju sami: ono bez čega desktop ne radi mora biti u `Depends`, a ostalo u spisku paketa slike.

**Zvuk:** desktop jačinu i izbor izlaza vodi preko PipeWire-a (`wpctl`, spisak izlaza `pw-dump`), pa klizač menja ono što čuju programi; kad PipeWire ne radi, koristi ALSA-u (`amixer`) kao ranije. U prozoru sa klizačima, kad ima više izlaza (zvučnici, slušalice, HDMI), bira se kružićem. Provereno u VM-u (2026-11-28): posle instalacije na čist sistem radi bez ručnih koraka, klizač, tasteri i izbor izlaza (druga, virtuelna kartica) rade, ton iz Firefoxa se vidi na izlazu. **Čujan zvuk, laptop i Bluetooth slušalice još nisu probani.**

Nalog `cloudandbear` je u grupi `audio`. Sveže instaliran `alsa-utils` na pokrenutom sistemu ostavlja karticu utišanu do ponovnog pokretanja, pa `postinst` pri prvoj instalaciji (ili nadogradnji sa verzije bez zvuka), kad nema sačuvanog stanja (`/var/lib/alsa/asound.state`), poziva `alsactl init`. Sačuvani nivoi se ne diraju.

**Svetlina (laptop):** desktop čita i upisuje `/sys/class/backlight/*/brightness` (bira uređaj redom firmware, platform, raw). Upis sme grupa `video` (udev pravilo `deploy/cloudandbear-backlight.rules`; `postinst` ga primeni odmah, bez restarta). U traci i prozoru sa klizačima postoji samo kad ekran ima podešavanje svetline; najniže je 5 %. Tasteri za svetlinu (evdev 224 i 225, na laptopu uređaj "Video Bus" ili tastatura) rade i na zaključanom ekranu. Vrednost posle restarta vraća `systemd-backlight`. Provereno headless i na izmišljenom `/sys` folderu (2026-11-28); **na laptopu još nije**.

**Fajlovi:** aplikacija radi sa pravim fajlovima korisnika (kretanje, nova fascikla, preimenovanje, kopiranje i premeštanje, korpa po pravilima freedesktop-a, trajno brisanje sa potvrdom). Tekst i slike otvara u svojim aplikacijama (vidi odeljak Uređivač teksta u `docs/DESKTOP.md`), a ostale vrste instaliranim programom (vidi Spoljni programi). Fajl sa drugog diska ne može u korpu, samo trajno da se obriše. U VM-u (2026-11-28) provereni prikaz kućnog foldera i premeštanje u korpu.

**Prenosivi diskovi:** `lsblk` daje spisak (USB, spoljni diskovi, kartice; disk sa kog radi sistem se ne prikazuje), a `udisksctl` montira u `/media/cloudandbear/IME` i bezbedno uklanja. Novi disk se montira sam i javlja obaveštenjem, ali ne dok je ekran zaključan. Dozvole daje polkit pravilo (samo prenosivi diskovi, ne unutrašnji). "Otvori" u traci otvara disk u aplikaciji Fajlovi. Šifrovani (LUKS) delovi se ne otvaraju. Provereno u VM-u (2026-11-28) sa virtuelnim USB diskom: FAT i NTFS particija se montiraju same, srpska slova u fajlovima, "Ukloni bezbedno" demontira i isključuje uređaj. **Na laptopu još nije.**

**Bluetooth:** aplikacija Bluetooth (uključivanje, traženje, uparivanje sa kodom ili PIN-om, povezivanje, zaboravljanje) i ikona u traci koriste `bluetoothctl`; uparivanje vodi razgovor sa programom na pseudo-terminalu. Nalog je u grupama `bluetooth` i `netdev` (odblokiranje `rfkill`-om). Provereno u VM-u (2026-11-28) sa pravim bluez-om 5.82 i virtuelnim adapterima (`modprobe hci_vhci`, `btvirt -l2` iz paketa `bluez-test-tools`): traženje, uparivanje sa potvrdom koda i pamćenje uređaja. **Na laptopu i sa pravim mišem ili tastaturom još nije.** Zvuk preko Bluetooth-a ide preko PipeWire-a (vidi Zvuk); sa pravim slušalicama nije probano.

**Deljenje ekrana (2026-12-19):** portal `ScreenCast` daje sam desktop, a slika ide kroz PipeWire tok `cloudandbear-screen` (vidi `docs/PLAN-UZORI.md`, stavka 13). Proba na uređaju: u Chrome-u otvoriti stranu koja traži deljenje ekrana (video poziv ili `getDisplayMedia` proba), na desktopu se pojavljuje pitanje, posle "Dozvoli" stoji oznaka "Ekran se deli". Ako ne radi: `journalctl --user -u xdg-desktop-portal -b`, dnevnik desktopa (redovi "Deljenje ekrana: ...") i `pw-cli ls Node | grep -A3 cloudandbear-screen`. Tok se može probati i bez desktopa: `/opt/cloudandbear-desktop/CloudAndBear.Device --cast-probe --seconds 20`.

**Drugi monitor na istoj kartici (2026-12-19):** uređaj je stoni računar (Ryzen 5 5500 bez ugrađene grafike, GTX 1650, `nouveau`, `card0`: `DVI-D-1` i `HDMI-A-1`). Do sada se monitor tražio samo na drugoj kartici. Sada: `PanelOutput` javlja priključak ekrana računara, `ExternalMonitor` ga pri pokretanju proverava (`Kms.ActiveConnectors`) i piše u dnevnik "Ekran računara je na priključku ..."; svaki drugi priključen priključak iste kartice je spoljni monitor i dobija slobodan CRTC kroz fajl glavne kartice. **Na uređaju 2026-12-19 (verzija `0.2.0+202612191746`):** sa monitorom uključenim pre paljenja računara jezgro prijavljuje oba priključka `connected`, `enabled`, `dpms=On` (DVI 2560x1080, HDMI 1920x1080) i sistem je miran; sliku na drugom monitoru treba još potvrditi okom. **Priključivanje HDMI monitora u radu ukočilo je `nouveau`** (radnik jezgra na 100%, `ttm` radnici blokirani, pomogao samo restart) još na staroj verziji, pre nego što je naš kod išta radio: monitor se uključuje pre paljenja. Vlasnički NVIDIA drajver bi to rešio, ali traži `non-free` izvor, `dkms` sa zaglavljima jezgra i, jer je Secure Boot uključen, upis ključa (MOK) pri pokretanju; nije urađeno. Za prelazak postoji `deploy/cloudandbear-nvidia.sh` (`install`, `status`, `remove`): dodaje `non-free`, instalira bez X servera `nvidia-kernel-dkms` (serija 550), `nvidia-driver-libs`, `libgles-nvidia2`, `libnvidia-allocator1`, `libnvidia-egl-gbm1` i zaglavlja jezgra, piše `/etc/modprobe.d/cloudandbear-nvidia.conf` (nouveau na crnu listu, `nvidia-drm modeset=1 fbdev=1`) i traži upis DKMS ključa (`mokutil --import /var/lib/dkms/mok.pub`). **Desktop sa ovim drajverom još nije proban**; povratak je `remove` preko SSH-a. Pokušaj 2026-12-19: paketi i DKMS modul su se instalirali, ali ključ (MOK) dva puta nije upisan na plavom ekranu pri pokretanju, pa je jezgro uz Secure Boot odbilo modul; pošto je `nouveau` bio na crnoj listi, nije bilo grafičkog uređaja i ostajala je samo konzola. Vraćeno sa `remove`; `nouveau` opet radi sa oba monitora. Izvor `non-free` je ostao uključen. Proba: drugi monitor u HDMI na **grafičkoj kartici** (izlazi matične ploče ne rade bez grafike u procesoru), `cat /sys/class/drm/card0-HDMI-A-1/status` mora da kaže `connected`; zatim Super+P menja Proširi / Dupliraj / Samo glavni ekran.

**USB uz zaključan ekran (2026-12-19, uzor UsbProtection u GNOME-u):** kad se ekran zaključa, desktop zove `pkexec /usr/lib/cloudandbear/usb-lock on` (polkit radnja `org.cloudandbear.usblock`, bez lozinke za nalog desktopa), što postavlja oznaku `/run/cloudandbear/usb-locked`; udev pravilo `91-cloudandbear-usb-lock.rules` tada novim USB interfejsima koji nisu HID (klasa 03) ni razdelnik (09) upisuje `authorized=0`. Otključavanje (`usb-lock off`) skida oznaku, vraća `authorized=1` i traži drajver (`drivers_probe`). Tastature i miševi se namerno ne blokiraju (posle mirovanja se uređaji ponekad ponovo prijave). Već priključeno se ne dira; desktop uz to i dalje ne montira diskove dok je zaključan. **Na uređaju još nije probano** (proba: zaključaj, uključi USB stik, `lsblk` preko SSH ne sme da ga pokaže; otključaj, stik se pojavi).

**Štampa (2026-12-19):** `cloudandbear-tools` traži `cups`, `cups-client`, `cups-filters`, `avahi-daemon`, `libnss-mdns`. Podešavanja, odeljak Štampači: `lpstat -e` (i štampači koje CUPS sam nađe na mreži), `lpstat -p` i `-d` za stanje i podrazumevani, `lpoptions -d` (podrazumevani za korisnika, bez lozinke), `lp -d IME /usr/share/cups/data/testprint`. **Na uređaju još nije probano**; proveriti da naš zaštitni zid pušta mDNS odgovore (UDP 5353), inače se mrežni štampači ne nalaze.

**Portali (2026-12-19):** `xdg-desktop-portal` + `xdg-desktop-portal-gtk`, a `/usr/share/xdg-desktop-portal/cloudandbear-portals.conf` bira `gtk` za desktop `CloudAndBear` (izbor fajla, otvaranje adresa, izgled); snimak ekrana daje sam desktop: `DBusScreenshotPortal` drži ime `org.freedesktop.impl.portal.desktop.cloudandbear`, a `/usr/share/xdg-desktop-portal/portals/cloudandbear.portal` ga prijavljuje za `Screenshot` (ceo ekran odmah; uz `interactive` se otvara biranje dela ekrana i čeka Sačuvaj). Deljenje ekrana (`ScreenCast`) je i dalje `none`. **Potvrđeno na uređaju 2026-12-19** (verzija `0.2.0+202612191705`): `busctl --user call org.freedesktop.portal.Desktop /org/freedesktop/portal/desktop org.freedesktop.portal.Screenshot Screenshot "sa{sv}" "" 0` pravi sliku u `Pictures/Snimci`. Portali čitaju podešavanje samo na startu i vezani su za Wayland vezu desktopa, pa ih `SessionSetup` pri svakom pokretanju desktopa restartuje (`systemctl --user try-restart`); bez toga `xdg-desktop-portal-gtk` posle restarta desktopa ostaje u stanju `failed` dok ga neko ne pozove.

**Firmver (2026-12-19):** kartica Ažuriranja u Programima čita `fwupdmgr get-updates --json`; dugme "Nadogradi firmver" otvara `fwupdmgr update` u terminalu. **Na uređaju još nije probano.**

**Programi, kartice (2026-12-19, uzor GNOME Software u RHEL-u):** Istraži (pretraga), Instalirano (ručno instalirani paketi iz `apt-mark showmanual` sa veličinom, bez zavisnosti; izbor daje opis i Ukloni, paketi sistema se ne uklanjaju) i Ažuriranja (naslov nosi broj, piše kad je spisak poslednji put preuzet: vreme izmene `/var/lib/apt/lists`). Desktop jednom dnevno sam preuzme spisak (`pkexec apt-run update` bez terminala, polkit ga dozvoljava bez lozinke) i obaveštenjem javi koliko nadogradnji čeka; ništa ne instalira sam. Headless provereno, **na uređaju još ne**. Nije urađeno: firmver (`fwupd`) u istoj kartici, instalacija pri gašenju, baner i kategorije na kartici Istraži, isključivanje dnevne provere u Podešavanjima.

**Programi (apt):** aplikacija pokazuje nadogradnje (`apt-get -s upgrade`), traži pakete (`apt-cache`), a pre instalacije ili uklanjanja ispisuje šta se dodaje i uklanja. Izmene idu preko `pkexec /usr/lib/cloudandbear/apt-run` u prozoru terminala, gde polkit (`pkttyagent`) traži **lozinku administratora** (korisnik iz grupe `sudo`; nalog `cloudandbear` to nije). Bez lozinke prolazi samo "Proveri" (`apt-get update`). `apt-run` (`deploy/cloudandbear-apt-run`) pokreće `apt-get` u zasebnoj systemd jedinici `cloudandbear-apt`, pa se radnja **nastavlja i kad se desktop ponovo pokrene** (to radi nadogradnja samog desktopa) ili se zatvori prozor; ispis je u `/var/log/cloudandbear-apt.log`. Prima samo tačno ime postojećeg paketa i ne uklanja pakete bez kojih sistem ne radi, ni kao zavisnost. Nadogradnja ne pita za izmenjene konfiguracione fajlove (zadržava tvoje).

**Instaler (`.deb`):** programi koji nisu u Debianu instaliraju se iz fajla preuzetog sa sajta proizvođača. Fajl se bira u aplikaciji Instaler (spisak iz `~/Downloads` i kućnog foldera) ili se otvara iz Fajlova i pregledača (`cloudandbear-installer.desktop`, preko `--open`). Pre instalacije piše ime, verzija, opis, šta se instalira i uklanja (`dpkg-deb -f`, `apt-get -s install`) i upozorenje, a ako ne može (druga arhitektura, nedostaje paket, uklonio bi deo sistema) piše zašto. Instalira se preko `pkexec apt-run install-file` u terminalu, uz lozinku administratora: skripta fajl čita **kao korisnik koji ga je izabrao**, instalira njegovu kopiju iz `/var/cache/cloudandbear/` (menja je samo root) i odbija pakete sistema. Posle instalacije nudi "Otvori" i "Zakači na traku". Skripte iz paketa rade kao root, pa se instalira samo iz izvora kojima se veruje. Provereno u VM-u (2026-11-29, paket `+202611290828`) sa malim probnim paketom: spisak, instalacija, kačenje na traku, otvaranje programa i `xdg-open` na fajl (lozinku živi sistem nije tražio). **Na laptopu** instaler radi (potvrđeno ručno, 2026-11-29); koji je program tako instaliran nije zabeleženo.

**Instaler za arhive i AppImage (`.tar.gz`, `.tar.xz`, `.tar.bz2`, `.tar.zst`, `.tar`, `.zip`, `.AppImage`):** isti prozor, ali bez lozinke, jer se sve instalira u korisnikov folder (`ArchiveInstaller`).

- Arhiva se prvo pročita: predlaže se naziv (iz `.desktop` fajla, gornjeg foldera ili imena arhive), program koji se pokreće (kad ih ima više, bira se) i PNG ikona. Izvorni kod i arhiva bez programa za Linux se prepoznaju i kaže se zašto ne mogu.
- Raspakuje se u `~/.local/opt/NAZIV` (ranija instalacija istog naziva se zamenjuje, a tuđ folder se ne dira), `cab-NAZIV.desktop` u `~/.local/share/applications` ga dodaje u pokretač, a "Komanda za Terminal" pravi i vezu u `~/.local/bin` (desktop tu fasciklu dodaje u `PATH`).
- Kod arhiva ništa ne može van tog foldera: imena sa `..` i apsolutne putanje se preskaču, a veze koje izlaze iz foldera se ne prave.
- `.zip` pravljen na Windowsu ne pamti prava izvršavanja, pa se programi i skripte prepoznaju po sadržaju. Zip zaštićen lozinkom se ne otvara.
- AppImage se ne pokreće pri instalaciji: njegov squashfs sadržaj čita `unsquashfs` (zavisnost `squashfs-tools`) i ceo se raspakuje u folder, a program se posle pokreće preko `AppRun` sa `APPDIR`, pa FUSE ne treba. Naziv, ikona i "Terminal" dolaze iz njegovog `.desktop` fajla; argumenti iz `Exec` (na primer `--no-sandbox`) se ne prenose. `AppRun` koji pokazuje van foldera se odbija. Nisu podržani stari AppImage tip 1 i oni sa DwarFS sadržajem. Program ne može sam da se ažurira: nova verzija se instalira ponovo. AppImage unutar arhive pokreće se sa `APPIMAGE_EXTRACT_AND_RUN=1`.
- Uklanja se iz Instalera ("Instalirano iz arhiva i AppImage fajlova"), i to samo ono što je on instalirao.
- Ovi programi imaju ista ograničenja kao ostali spoljni programi (bez X11, pa na primer JetBrains alati verovatno neće raditi).
- Provereno u VM-u (2026-11-29, paket `+202611290941`) sa dve male probne arhive (`.tar.gz` i `.tar.xz`, programi su skripte): spisak, instalacija, kačenje na traku, otvaranje u Terminalu, komanda iz `~/.local/bin` u Terminalu desktopa, uklanjanje i `xdg-open` na arhivu. **Na laptopu** instalacija iz arhive radi (potvrđeno ručno, 2026-11-29); koja je arhiva tako instalirana i da li je program grafički nije zabeleženo.
- `.zip` i AppImage provereni su u VM-u (2026-11-29, paketi `+202611291011` i `+202611291016`) sa malim probnim fajlovima (zip bez prava izvršavanja i AppImage napravljen u VM-u, programi su skripte): spisak, instalacija, kačenje na traku, otvaranje u Terminalu, komanda u Terminalu desktopa, `xdg-open` na oba i uklanjanje. **Na laptopu** instalacija radi (potvrđeno ručno, 2026-11-29); da li je to bio AppImage ili zip, kog proizvođača i da li je program grafički nije zabeleženo.

**Terminal (sudo):** postoji samo kad desktop radi kao sistemski nalog `cloudandbear`: pokreće `su -l` za prvog korisnika iz grupe `sudo`, pa je posle njegove lozinke to puna ljuska sa `sudo` (obična stavka Terminal tada nema `sudo`).

Provereno u VM-u (2026-11-28): "Proveri" bez lozinke, instalacija paketa iz aplikacije sa lozinkom administratora, nadogradnja desktopa pokrenuta iz njegovog terminala (desktop se ponovo pokrenuo, `apt` je završio, `dpkg --audit` čist) i Terminal (sudo). Odbijanja pomoćne skripte proverava `sudo bash tests/linux/probe-apt-run.sh` (bez izmena sistema). **Na laptopu još nije probano.**

**Servisi, diskovi i vreme:** aplikacija Servisi čita `systemctl` (JSON) i `journalctl -u` (zato grupa `systemd-journal`). Izmene idu u prozoru terminala preko `pkexec /usr/bin/systemctl`, jer `systemctl` bez toga daje samo 25 s da se ukuca lozinka. Sistem pokazuje zauzeće pravih diskova iz `/proc/self/mounts`. Datum i vreme u Podešavanjima idu preko `timedatectl`.

Provereno u VM-u (2026-11-28, korisnik `live`): spisak i dnevnik servisa, restart sa upitom za lozinku koji čeka duže od 45 s (sama lozinka tu nije ukucana, izvršavanje je prošlo dok je živi sistem dozvoljavao bez nje), kartica Diskovi, promena zone (sat u traci se pomerio) i vreme preko mreže bez lozinke. **Na laptopu još nije.**

**Pazi pri probi u živom sistemu:** `/usr/share/polkit-1/rules.d/sudo_on_live.rules` korisniku `live` dozvoljava sve bez lozinke. Da bi se videlo ponašanje instaliranog računara, taj fajl se u VM-u privremeno skloni; tako su proverena i naša pravila (`pkcheck`): mreža, restart, prenosivi diskovi, vreme i `apt update` prolaze, a servisi, instalacija paketa i unutrašnji diskovi traže lozinku.

**Uređivač teksta i Slike:** provereno u VM-u (2026-11-28): otvaranje iz Fajlova, kucanje i č ć š na SR rasporedu, Ctrl+S (dozvole fajla ostaju), pitanje o izmenama i "Odbaci", novi dokument pod imenom, izbor mišem, kopiranje iz uređivača u drugi uređivač i u terminal, dnevnik od 50000 redova (oko 30 ms procesora po slovu), fotografija od 24 MP (otvara se za oko 1,5 s procesorskog vremena) sa uvećanjem i prevlačenjem. **Na laptopu još nije.**

**Memorija:** servis i generator zadaju `MALLOC_ARENA_MAX=2`. Bez toga glibc posle velikih slika zadržava memoriju po nitima (u VM-u posle deset otvaranja oko 500 MB i raste), a sa tim se ustali oko 370 MB.

## Paket `cloudandbear-desktop` (.deb)

Pravi se iz `package/` (isti fajlovi iz `deploy/` koje koristi `install.sh`). Treba samo `dpkg-deb` (na Windowsu WSL):

```powershell
dotnet publish src/CloudAndBear.Device -c Release -r linux-x64 --self-contained -o publish
wsl -d Ubuntu --cd "D:\CloudAndBear Desktop" -- bash package/build-deb.sh          # izlaz: package/out/cloudandbear-desktop_0.2.0+DATUM_amd64.deb (oko 37 MB)
```

```bash
sudo apt install ./cloudandbear-desktop_*.deb ./cloudandbear-security_*.deb       # na uređaju: povuče i zavisnosti (desktop traži zaštitu)
bash package/build-repo.sh                                                         # (neobavezno) apt repozitorijum od paketa u package/out
```

- **Sadržaj:** program u `/opt/cloudandbear-desktop`, servis u `/usr/lib/systemd/system`, nalog u `/usr/lib/sysusers.d`, PAM (`cloudandbear-desktop`, `cloudandbear-lock`; conffile), polkit pravila i akcija u `/usr/share/polkit-1`, `/usr/lib/cloudandbear/set-password` (root, 755). Simboli `.pdb` se ne pakuju.
- **Ista imena kao raniji GUI:** paket menja raniji `cloudandbear-desktop` (0.1.x, servis `cloudandbear-gui`), pa verzija mora biti veća (zato 0.2.0+). `postinst` pri nadogradnji gasi raniji servis, briše njegovu vezu i pravilo i, ako je bio uključen, uključuje i pokreće novi. Ručne kopije iz `install.sh` (u `/etc`) se brišu da ne zasene paketne. Ne mešaj `install.sh` i paket na istom uređaju.
- **Skripte:** `postinst` uključuje servis samo pri prvoj instalaciji ili prenosu (ko ga je kasnije isključio, nadogradnja ga ne vraća), pokreće ga stop, pauza, start, a u chroot-u pri izgradnji slike (nema systemd) ne pokreće ništa. `purge` briše `/var/lib/cloudandbear` (podešavanja, raspored), pa se posle ponovne instalacije opet prikazuje ekran prvog pokretanja; nalog i njegova lozinka ostaju.
- **Provereno (2026-11-28):** `.\tests\linux\probe-package-docker.ps1` (Docker Desktop, kontejner `debian:trixie`, 58 provera, paket `0.2.0+202611271933`) radi pravi `apt install ./paket`: zavisnosti (među njima `alsa-utils`) se razrešavaju iz Debiana 13, nalog `cloudandbear` nastaje (grupe video, input, render, audio, docker; bez lozinke), fajlovi i prava su pravilni (`dpkg -V`), `systemd-analyze verify` nema primedbi na servis, nijedna biblioteka ne nedostaje, program bez ekrana ispiše poruku i izađe sa kodom 1, `set-password` radi sa pravim `chpasswd`, `remove` i `purge` rade, a nadogradnja sa lažnog ranijeg GUI-ja (isto ime paketa, 0.1.x) uklanja njegove fajlove, vezu i pravilo i prenosi uključenost. Uz to postoje 24 provere skripti u izolovanom okruženju (`bash tests/linux/probe-package.sh`, kao root u WSL-u ili VM-u; poslednji put 2026-11-22).
- **`lintian`:** greške su zbog samostalnog .NET programa u `/opt` (`dir-or-file-in-opt`, ugrađene biblioteke freetype, libjpeg, libpng, zlib u SkiaSharp, neočišćene `.so`) i neće se menjati; upozorenja su zbog `systemctl` u skriptama (umesto `deb-systemd-helper`).
- **Provereno u VM-u (2026-11-27) i na laptopu (2026-11-28):** vidi odeljke niže. Kad ekran ne može da se otvori (nema `/dev/dri`, nema dozvole, kartica ne postoji ili je drži drugi program), program ispiše kratku poruku na stderr (u dnevniku servisa) i izađe sa kodom 1; servis ga restartuje i posle tri pada vraća konzolu (`OnFailure=getty`). Greške posle pokretanja i dalje padaju, da se vide. Provereno na Linuxu (WSL) bez `/dev/dri` i sa nepostojećom karticom (2026-11-27) i u kontejneru pri proveri paketa (2026-11-28).

## Zaštita sistema (paket `cloudandbear-security`, 2026-12-02)

Osnovni sloj zaštite (plan u `docs/SIGURNOST.md`): poseban paket, `package/build-security-deb.sh`, fajlovi u `deploy/security/`. `cloudandbear-desktop` ga traži kao zavisnost, pa ga dobijaju i ISO i uređaji koji nadograđuju sa apt repozitorijuma (workflow **Paket** pravi oba paketa).

- **Zaštitni zid** (`cloudandbear-firewall.service`, pravila u `/etc/cloudandbear/firewall.nft`, nftables): dolazni saobraćaj se odbija osim petlje, već uspostavljenih veza, ping-a (uz ograničenje) i IPv6 susedstva, DHCP odgovora, **SSH-a samo sa kućne mreže** (vidi sledeću stavku; i tada samo sa adresa 10/8, 172.16/12, 192.168/16, 169.254/16, IPv6 fe80::/10 i fc00::/7) ili preko Tailscale-a (`tailscale0`), najviše 30 novih veza u minuti i saobraćaja sa mreža kontejnera (`docker0`, `br-*`, `podman*`, `cni-*`, `virbr*`, `veth*`). Odlazni saobraćaj se ne dira, a od prosleđivanja samo objavljeni portovi kontejnera (vidi niže). Pravila su u sopstvenoj tabeli `inet cloudandbear` (nema `flush ruleset`, pa Docker i Podman zadržavaju svoja), a Debianov `nftables.service` se pri prvoj instalaciji isključuje (njegov `flush ruleset` bi obrisao tuđa pravila). Odbijeni paketi idu u dnevnik jezgra (`journalctl -k | grep cloudandbear-zid`, najviše 5 u minuti). Izmena: urediti fajl pa `sudo systemctl reload cloudandbear-firewall`. Greška u pravilima ne zaključava računar (servis samo ne uspe, a dolazno ostaje otvoreno).
- **Kućna mreža** (2026-12-04): veza je kućna kad joj je zona u NetworkManager-u `home`. Označava se kvačicom "Kućna" u aplikaciji Mreža ili iz konzole (`nmcli connection modify "IME" connection.zone home`, pa `nmcli device reapply ADAPTER`). Adaptere takvih veza u skup `home_ifaces` upisuje `/usr/lib/cloudandbear/firewall-zone`; zovu ga NetworkManager (`/usr/lib/NetworkManager/dispatcher.d/50-cloudandbear-firewall`) i servis zida posle učitavanja pravila. VPN veza (`vpn`) se ne računa. Nova i javna mreža nije kućna, pa posle ove nadogradnje SSH sa mreže ne radi dok se mreža ne označi (već otvorene sesije ostaju). U VM-u treba označiti i mrežu virtuelne mašine, inače SSH preko prosleđenog porta ne prolazi. Bez NetworkManager-a SSH sa mreže ne prolazi.
- **SSH** (`/etc/ssh/sshd_config.d/10-cloudandbear.conf`): bez root prijave i praznih lozinki, najviše 3 pokušaja, 30 s za prijavu, bez X11, prekid neaktivne veze posle 10 minuta. Lozinke ostaju uključene dok se ne postavi ključ. Server koji već radi učitava podešavanja tek pošto prođe `sshd -t`.
- **Jezgro** (`/etc/sysctl.d/90-cloudandbear-hardening.conf`): zatvorene adrese i poruke jezgra za obične korisnike, bez neprivilegovanog eBPF-a, `ptrace_scope` 1, bez `kexec`, zaštita veza i fajlova u `/tmp`, bez preusmeravanja i izvornog usmeravanja, SYN kolačići, `rp_filter` blagi (2). Ne dira korisničke prostore imena (Chrome, Podman bez root-a) ni `ip_forward` (Docker, kind).
- **Zakrpe** (`/etc/apt/apt.conf.d/52cloudandbear-security`): `unattended-upgrades` sa Debianovom podrazumevanom listom (trixie i trixie-security), bez automatskog restarta; naš apt repozitorijum se ne diže sam.
- **AppArmor:** zavisnosti `apparmor`, `apparmor-utils`, `apparmor-profiles` (Debian 13 ga ima uključenog u jezgru). Profil za sam desktop ne postoji; pomoćne root skripte imaju probne profile (vidi niže).
- **Kartica "Bezbednost"** (Podešavanja, i u doku u okruženju Security): semafor sa osam provera, samo čitanje i bez posebnih prava (`LinuxSecurityService`): zid (`systemctl` za `cloudandbear-firewall`), AppArmor (`/sys/module/apparmor`), zakrpe (podešavanje, časovnik `apt-daily-upgrade` i starost `unattended-upgrades-stamp`), šifrovanje diska (`findmnt` i `lsblk`, na živom sistemu "nema šta da se šifruje"), SSH (lozinka ili ključ iz `sshd_config.d`, pa `sshd_config`), Secure Boot (`/sys/firmware/efi/efivars`), jezgro (četiri sysctl vrednosti) i grupa `docker`. Na uređaju treba da pokaže zeleno za zid, AppArmor, zakrpe, jezgro; žuto za šifrovanje diska, SSH (dok su lozinke uključene) i grupu `docker` ako je tu korisnik.
- **Provera na uređaju:**

```bash
sudo nft list table inet cloudandbear
sudo nft list set inet cloudandbear home_ifaces
nmcli -g connection.zone connection show "IME"
systemctl status cloudandbear-firewall
sudo aa-status
sudo sshd -T | grep -E 'permitrootlogin|maxauthtries|x11forwarding'
sysctl kernel.kptr_restrict kernel.yama.ptrace_scope
systemctl list-timers 'apt-daily*'
```

- **Provereno** (2026-12-02): paket se pravi (`dpkg-deb` u WSL-u: sadržaj, prava, zavisnosti), skripte prolaze `bash -n`. **Nije provereno:** `nft -c` i `apt install` u kontejneru (`probe-package-docker.ps1` je dopunjen sa 20 provera zaštite, Docker nije pokretan), pravila na pravom jezgru, SSH sa PC-a posle uključivanja zida, Docker i kind uz zid, Chrome i Podman uz sysctl. ISO build (`image/build.sh`) proverava `nft -c` i da su paketi i fajlovi u slici.
- **Laptop** (Acer Nitro, 2026-12-02, paket `0.2.0+202612022128`): ISO nema apt izvor za naš repozitorijum, pa se doda ručno: `deb [trusted=yes] https://marokos999.github.io/CloudAndBear-Desktop/ trixie main` u `/etc/apt/sources.list.d/cloudandbear.list`; nadogradnja ide sa `sudo apt full-upgrade` (običan `upgrade` ne instalira novu zavisnost `cloudandbear-security`, pa desktop ostane "kept back"). Posle restarta: sistem `running`, bez neuspelih servisa, zid i AppArmor `active`, pravila u tabeli `inet cloudandbear` kao u fajlu, SSH sa PC-a prolazi kroz zid (prijava ističe posle 30 s, `LoginGraceTime`), jezgro ojačano (`kptr_restrict` 2, `dmesg_restrict` 1, `ptrace_scope` 1). Kartica Bezbednost: zeleno zid, AppArmor, zakrpe i jezgro; žuto šifrovanje diska, SSH (lozinke) i grupa docker (`cloudandbear`, `marokos`); crveno Secure Boot (isključen u BIOS-u laptopa). Pre restarta AppArmor servis je bio `inactive` (instaliran posle dizanja). **Secure Boot se ne sme uključiti:** na laptopu je instaliran `shim-signed`, ali ne i `grub-efi-amd64-signed` (samo `grub-efi-amd64-unsigned`), pa shim pod Secure Boot-om ne bi pokrenuo GRUB. Uzrok: `grub-installer` na UEFI-ju instalira samo `grub-efi-amd64` i `shim-signed`, a `grub-efi-amd64-signed` je preporučen paket koji `--apt-recommends false` preskače. **Popravljeno u slici** (2026-12-02): `shim-signed` i `grub-efi-amd64-signed` su u `image/config-overlay/package-lists/cloudandbear.list.chroot`, a `image/build.sh` javlja da li su u slici. Ne zna se da li radi, dok se ISO ne izgradi i instalira (live-build 20250505 sam dodaje oba paketa u chroot samo za pravljenje ISO-a i posle ih uklanja). Laptop koji je već instaliran to ne dobija: tek posle nove instalacije proveri `dpkg --no-pager -l shim-signed grub-efi-amd64-signed`. Nije potvrđeno: Chrome i Kontejneri iza zida, dugme Docker u Nalozima, kind.
- **Objavljeni portovi kontejnera** (2026-12-04): `docker run -p` (preusmeravanje kroz `forward`) pušta se samo sa ovog računara, kontejnera i VM mreža, kućne mreže i Tailscale-a; na javnom Wi-Fi-ju ne. Odbijeno: `journalctl -k | grep cloudandbear-zid-port`. Za samo lokalni pristup i dalje `-p 127.0.0.1:8080:80`.
- **Nadzor** (2026-12-04): dnevnik ostaje posle restarta (`/var/log/journal`, najviše 500 MB), `auditd` beleži izmene naloga, `sudo`/`pkexec`, SSH, zid i izvore paketa (`sudo ausearch -k sudo`, `sudo aureport`), u sistemu su `lynis` (`sudo lynis audit system`) i `debsums` (`sudo debsums -s`).
- **Ostalo** (2026-12-04): dugme **Popravi** u kartici Bezbednost (zid, AppArmor, časovnik zakrpa, sysctl; lozinka u Terminalu), probni AppArmor profili za `set-password`, `user-admin` i `apt-run` (`/etc/apparmor.d/cloudandbear-helpers`, ništa ne brane), javni ključ repozitorijuma i u paketu (`/usr/share/keyrings/cloudandbear.asc`), sistemski nalog `cloudandbear` više nije u grupi `docker`.
- **Šifrovan disk:** u instalateru "Guided - use entire disk and set up encrypted LVM"; slika od 2026-12-04 ima `cryptsetup-initramfs`, bez koga se disk pri dizanju ne bi otključao.
- **Potpisan ISO:** uz sliku su `.sha256` i `.sha256.asc`. Provera (Git Bash, u folderu sa fajlovima, `K` je putanja do `cloudandbear.asc` iz repoa): `gpg --dearmor < "$K" > k.gpg && gpgv --keyring ./k.gpg cloudandbear-debian.iso.sha256.asc cloudandbear-debian.iso.sha256 && sha256sum -c cloudandbear-debian.iso.sha256`
- **Provereno** (2026-12-04): na laptopu posle nadogradnje rade zid i `auditd`, a objavljeni port 8080 je dostupan samo uz kvačicu **Kućna**. U VM-u sa Secure Boot-om: instalacija sa šifrovanim diskom (`sda3_crypt`, LVM) se diže, `apt update` prolazi bez `cdrom` izvora i sa potpisanim repozitorijumom. Potpis ISO-a je potvrđen javnim ključem iz repoa. Na laptopu radi i prijava samo ključem (`passwordauthentication no`). Provera `sudo bash probe-security.sh` (`tests/linux/`) na laptopu: sve u redu (paketi `202612041448`; disk nije šifrovan i Secure Boot je isključen, kao i pre). Dugme Popravi (uključivanje ugašenog zida) i `kind` iza zida rade na laptopu. **Nije provereno:** šta probni AppArmor profili beleže.

## Alati sistema (paket `cloudandbear-tools`, 2026-12-18)

Meta-paket iz poređenja sa RHEL-om i Fedorom (`docs/RHEL-POREDJENJE.md`), od `deploy/tools/` i `package/build-tools-deb.sh`. Traži ga `cloudandbear-desktop`, pa stiže nadogradnjom (`sudo apt update && sudo apt full-upgrade`, običan `upgrade` ne instalira novu zavisnost). Sadrži: `fwupd` (`fwupdmgr get-updates`, pa `fwupdmgr update`), `distrobox` uz `podman` (kutija sa alatima, na primer `distrobox create -n alma -i docker.io/library/almalinux:10`, pa `distrobox enter alma`), `sosreport` (`sudo sos report`), `openscap-scanner` sa `ssg-debian` (provera usklađenosti: `oscap info` na sadržaju u `/usr/share/xml/scap/ssg/content`) i zram swap (`/etc/systemd/zram-generator.conf`, `swapon --show` pokazuje `/dev/zram0`). Dodato 2026-12-18 (Marko: "ovo sve dodaj"): `systemd-oomd` (gasi program koji guta memoriju, `user.slice`), `tuned` (profil `balanced`, ručni izbor), `kdump-tools` (uključuje se jednom po računaru, `crashkernel` važi posle restarta; zato je `kernel.kexec_load_disabled = 0` u sysctl-u paketa zaštite), `cockpit` sa `cockpit-podman` i `cockpit-storaged` (`https://localhost:9090`; zid ne pušta 9090 sa mreže). **Instalirani, ali isključeni do probe u VM-u:** `firewalld` (pored našeg `nftables` zida lomi prosleđivanje Dockeru i kind-u), `usbguard` (bez pravila blokira nove USB uređaje, i diskove koje desktop montira) i SELinux (`selinux-basics`, `selinux-policy-default`...): odluka je da zameni AppArmor, a uključuje se postupno (`sudo selinux-activate`, restart sa ponovnim označavanjem, mod permissive, pa `sudo selinux-config-enforcing`); kartica Bezbednost sama prelazi na SELinux kad je aktivan. Provera na uređaju posle nadogradnje: `dpkg -l cloudandbear-tools`, `swapon --show`, `fwupdmgr --version`, `tuned-adm active`, `systemctl is-enabled firewalld usbguard` (oba disabled). **Nije provereno:** gradnja slike, `apt install` u kontejneru (`package-in-container.sh` je dopunjen, nije pokretan), rad na laptopu; paket je samo izgrađen i pregledan (`dpkg-deb`).

## ISO (živa slika i instalacija)

`image/` pravi CloudAndBear (Debian 13) live ISO sa instalaterom i ovim desktopom (preneto iz starog repozitorijuma `CloudAndBearLinux`, folder `debian/`). `image/build.sh` radi u kontejneru `debian:trixie`: od `publish/` napravi paket `cloudandbear-desktop` (`package/build-deb.sh`), live-build ga instalira u sliku zajedno sa paketima iz `image/config-overlay/package-lists`, pa se proverava da su u slici program, servis, nalog sa grupama, PAM i polkit fajlovi.

- **Na GitHubu:** Actions → **ISO** → *Run workflow*. ISO je artefakt pokretanja (7 dana); sa opcijom *objavi* ide i u izdanje `iso-DATUM`. Workflow proverava i da u slici nema tuđeg GUI-ja.
- **Na PC-u:** `.\image\build.ps1` (Docker Desktop, 15-30 min), ISO izlazi u `image\out`; `-CheckOnly` proverava samo spisak paketa.
- **Šta je u slici:** živi sistem se diže pravo u desktop (korisnik `live`, lozinka `live`; Ctrl+Alt+Q vraća konzolu), instalater u boot meniju (ime računara `cloudandbear`, Beograd, prvi korisnik u `sudo` i `docker`), firmver za laptope, NetworkManager, OpenSSH, zvuk, Docker, Podman, Ansible, kubectl, kind, PowerShell i oh-my-posh sa temom.

## Nove verzije na uređaju (apt)

Workflow **Paket** (`.github/workflows/paket.yml`, pokreće se ručno) napravi paket i apt repozitorijum (`package/build-repo.sh`) i objavi ga na GitHub Pages. Jednom na GitHubu: **Settings → Pages → Source: GitHub Actions**.

Pre pravljenja paketa moraju da prođu sve provere (posao `provere`, `run-checks.ps1` na Windows-u) i `nft -c` nad pravilima zaštitnog zida; ako nešto ne prođe, ne objavljuje se ništa. U repozitorijumu ostaju poslednje 3 verzije svakog paketa (`build-repo.sh` ranije preuzima sa objavljenog sajta). Povratak na prethodnu verziju na uređaju:

```bash
apt-cache policy cloudandbear-desktop
sudo apt install cloudandbear-desktop=VERZIJA
```

### Potpisan repozitorijum: ključ (jednom)

1. U WSL-u ili na Linuxu: `bash package/make-apt-key.sh /mnt/d/CloudAndBear-kljuc`. Javni ključ se upiše u `image/config-overlay/includes.chroot/usr/share/keyrings/cloudandbear.asc`, a tajni (bez lozinke) u zadati folder van repoa.
2. GitHub: **Settings → Secrets and variables → Actions → New repository secret**, ime `APT_SIGNING_KEY_PRIVATE`, vrednost je ceo sadržaj fajla `cloudandbear-apt-TAJNI.asc`.
3. Tajni ključ sačuvaj u menadžeru lozinki i obriši fajl. Javni ključ commituj i push-uj, pa pokreni **Paket**.

Kad je javni ključ u repou, **Paket** objavljuje samo repozitorijum potpisan baš njim (inače pada), a nova ISO slika instaliranom sistemu daje izvor `cloudandbear.sources` sa `Signed-By` (preseed). Ključ nema rok trajanja. Ako se tajni izgubi ili procuri, novi ključ se mora ručno preneti na svaki uređaj.

### Na uređaju (jednom)

Uređaj instaliran pre potpisanog repozitorijuma (i onaj sa `[trusted=yes]`), posle prvog potpisanog **Paket**-a:

```bash
sudo curl -fLo /usr/share/keyrings/cloudandbear.gpg https://marokos999.github.io/CloudAndBear-Desktop/cloudandbear.gpg
echo 'deb [signed-by=/usr/share/keyrings/cloudandbear.gpg] https://marokos999.github.io/CloudAndBear-Desktop/ trixie main' | sudo tee /etc/apt/sources.list.d/cloudandbear.list
sudo apt update
```

Drugi izvor iste adrese (npr. `cloudandbear.sources`) uz ovaj ne sme da postoji: različite opcije zaustavljaju `apt update`.

Zatim za svaku novu verziju (`apt upgrade` instalira i nove zavisnosti, a `postinst` ponovo pokreće desktop):

```bash
sudo apt update
sudo apt upgrade
```

**Ne iz Terminala na desktopu:** `postinst` gasi servis desktopa, a sa njim i Terminal i `apt` usred posla. Pokreni preko SSH-a, sa tekstualne konzole ili dugmetom u aplikaciji Programi (tamo `apt` radi u zasebnoj jedinici). Ako je ipak prekinut: `sudo dpkg --configure -a`, pa `sudo systemctl start cloudandbear-desktop`.

**Provereno (2026-11-28):** workflow **Paket** na GitHubu objavio je repozitorijum, a laptop je sa ranijeg GUI-ja nadograđen sa `apt upgrade`.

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

## Šta je provereno na laptopu (Acer Nitro AN517-55, 2026-11-28)

Stari ISO (`iso-20261115-2230`) instaliran na ceo disk, pa nadogradnja na `0.2.0+202611281044` preko apt-a sa GitHub Pages (preko ranijeg GUI-ja). Debian 13, kernel 6.12.117. Marko je potvrdio da sve što je do tada probao radi; iz izveštaja (`tests/linux/laptop-report.sh`):

- desktop je na integrisanoj grafici (`card0`, i915, eDP-1), na koju je priključen ekran; NVIDIA (`card1`, nouveau) nema priključen ekran
- servis je uključen i aktivan, u njegovom dnevniku nema grešaka; memorija oko 240 MB
- nalog je u grupama audio, video, input, render, docker
- zvuk: kartice `NVidia` (HDMI, bez kontrola jačine) i `sofhdadsp` (Master, Speaker, Headphone, uključene); desktop uzima prvu karticu sa kontrolom jačine, dakle `sofhdadsp`
- Wi-Fi vodi NetworkManager i povezan je (instalater u `/etc/network/interfaces` ostavlja samo `lo`, pa ništa ne treba ručno predavati)
- na bateriji desktop ne troši procesor (0 % jednog jezgra za 10 s), tj. animacija pozadine staje
- prepoznati su touchpad (ELAN), bežični USB miš, prekidač poklopca i dugmad za napajanje

Posle izveštaja Marko je potvrdio i: zvuk se čuje na zvučnicima, zatvaranje i otvaranje poklopca (ekran, tastatura, touchpad i Wi-Fi posle buđenja rade), Restart i Isključi iz pokretača, a jačina zvuka ostaje posle restarta.

**Provera po spisku (2026-11-28, paket `+202611281625`, `docs/LAPTOP.md`):** Firefox ESR (stranice, kucanje č ć š, touchpad, prozor, skrol, video 1080p), zvuk na zvučnicima, preuzimanja, `xdg-open`, otvaranje vrsta iz Fajlova, Programi, Sistem, uređivač i Slike, zaključavanje i poklopac rade. **Ne rade:** jačina (klizač i Fn) i svetlina (klizač i Fn). **Nije probano:** žične i Bluetooth slušalice, HDMI, USB disk; restart i Bluetooth miš su označeni da rade, ali dnevnik ne pokazuje restart, a Bluetooth je bio isključen. Brzina nije snimljena (merenje nije bilo uključeno). U dnevniku: Firefox bez AAC dekodera i PipeWire sa rezervnim izlazom "Stereo" (nisu bili instalirani `libavcodec61` i `alsa-ucm-conf`, sada zavisnosti paketa), greške vezivanja iz stila prozora (ispravljeno), pad Wi-Fi firmvera i nouveau greške pri buđenju (Wi-Fi posle toga radi).

**Dijagnoza (2026-11-28, posle `apt install alsa-ucm-conf libavcodec61`):** PipeWire koristi UCM izlaze (Speaker i tri HDMI), a promena jačine preko `wpctl` i ALSA `Master` se čuje. Klizač desktopa i Fn tasteri nisu potvrđeni (za 20 s nije stigao nijedan taster za zvuk ni svetlinu). Svetlina: upis u `nvidia_wmi_ec_backlight` menja vrednost u kontroleru, ali ne i ekran (panel vodi Intel grafika, `intel_backlight` jezgro preskače); sledi proba `acpi_backlight=native`.

**Proba uživo (2026-11-28, paket `+202611281727`, jezgro sa `acpi_backlight=native`):** rade klizači jačine i svetline i tasteri za jače, tiše, utišaj, tamnije i svetlije. Jačina se menja u PipeWire-u i čuje se, svetlina na `intel_backlight` i na ekranu, a tasteri pokazuju obaveštenje. Tasteri za zvuk stižu sa `AT Translated Set 2 keyboard`, a za svetlinu sa uređaja `Video Bus`. Time su otklonjena oba kvara sa spiska (jačina uz `alsa-ucm-conf`, svetlina uz parametar jezgra). Posle restarta je prvi start desktopa pao (`drmModeSetCrtc failed`), a drugi uspeo.

**Pad pri pokretanju (2026-11-28):** u VM-u ista poruka nastaje kad drugi program drži grafičku karticu (errno 13): stari paket posle tri pada ostaje na konzoli. Desktop sada pre otvaranja ekrana čeka do 5 s da kartica bude slobodna (`CardWait.cs`), a uz grešku piše errno. Provereno u VM-u: zauzeće od 3 s prolazi bez pada, od 7 s uz jedno ponovno pokretanje, trajno posle tri pokušaja (oko 25 s) vraća konzolu. Avalonijin `DrmOutput` se pravi samo jednom: ponovljeno pravljenje posle neuspeha oborilo je desktop nekoliko sekundi kasnije. Na laptopu se posle nadogradnje i restarta desktop pokrenuo iz prve (2026-11-28); da je tamo karticu držao drugi program, nije potvrđeno.

**Ostale probe (2026-11-28):** žične i Bluetooth slušalice, HDMI zvuk i USB disk rade na laptopu (potvrđeno ručno, bez novog izveštaja skripte). Time su prošle sve probe sa spiska. Slika na spoljnom monitoru još nije podržana.

**Napajanje, ekran, rasporedi i formati, pristupačnost, dvoklik, nalozi i SSH (2026-12-02):** paket `0.2.0+202612021445` je instaliran na laptop, a Marko je ručno prošao spisak iz svake kartice i javio da sve radi (pojedinosti u odeljcima iznad). Bez izveštaja skripte.

## Šta je provereno (VM `cab-debian-test`, paket `.deb`, 2026-11-27)

Live Debian 13 bez GUI biblioteka, paket `0.2.0+202611271838` preko `sudo apt-get install ./cab.deb`.

- **Paket:** instalacija povlači zavisnosti, nalog nastaje, servis se uključuje i pokreće (getty ustupa tty1). Ponovna instalacija preko pokrenutog desktopa (5 s) i `purge` pa instalacija (4 s) rade; posle `purge` se vraća konzola, `/var/lib/cloudandbear` nestaje, a nalog i lozinka ostaju.
- **Prvo pokretanje:** koraci preko tastature, `č ć š đ ž` na SR-US u probnom polju, lozinka postavljena preko `pkexec` i polkit pravila (u dnevniku `COMMAND=/usr/lib/cloudandbear/set-password`), `passwd -S` kaže P.
- **Zaključani ekran:** Ctrl+Alt+L, Alt+F1 tada ne radi, pogrešna lozinka ostaje zaključano (`unix_chkpwd` u dnevniku), tačna otključava; "zaključan pri pokretanju" radi.
- **Podešavanja:** prekidač pozadine preko tastature, upis u `settings.json`; opterećenje oko 30 % jednog jezgra sa animacijom, 0 % sa statičnom slikom.
- **Terminal i miš:** `htop` kao nalog `cloudandbear`; virtuelni miš (`/dev/uinput`) menja karticu klikom, skroluje točkićem i zatvara `htop` klikom na F10.
- **Izlaz:** Ctrl+Alt+Q vraća konzolu; u dnevniku servisa nema izuzetaka.
- **Ikona mreže** (paket `+202611271914`): žična veza utikač, prekid preko `nmcli` precrtano, ponovo povezivanje utikač.
- **Zvuk** (paket `+202611271933`, virtuelna AC97 kartica, bez izlaza na računar): `alsa-utils` se instalira kao zavisnost, nalog je u grupi `audio`, posle instalacije kartica je uključena (`alsactl init`), tasteri za zvuk menjaju `amixer`, klik na zvučnik i prevlačenje klizača mišem rade, utišavanje tasterom menja ikonu; nadogradnja ne dira nivoe.
- **Jedan zastoj, nerazjašnjen:** pri prvoj instalaciji VM je stala oko 9 minuta (jezgro nije izvršavalo tajmere 536 s: `clocksource: Long readout interval`, `systemd-logind` i `timesyncd` oboreni watchdog-om), a nastavila je u trenutku kad je prekinuta SSH veza. Nije se ponovio (tri pokretanja servisa, dve instalacije, 175 s mirovanja). VirtualBox na ovom računaru radi preko Hyper-V-a (NEM), gde su poznati problemi sa tajmerima, ali uzrok nije dokazan. Ako se ponovi: `VBoxManage modifyvm cab-debian-test --hpet on --paravirtprovider kvm`, a na pravom hardveru posmatrati prvu instalaciju.

## Ranija provera (VM, 2026-11-21, `install.sh`)

- Servis kao nalog `cloudandbear`, desktop na DRM-u (1280x800), izlaz Ctrl+Alt+Q i povratak konzole.
- Tastatura iz `/dev/input` (VirtualBox PS/2): Alt+F1, kucanje u pretragu, Enter, Alt+Shift menja US → SR → SR-US i pamti izbor (preživljava ponovno pokretanje servisa), `č ć š đ ž` u terminalu.
- Miš (virtuelni, `/dev/uinput`, priključen posle pokretanja): kursor se crta, zadržavanje preko dugmeta, klik zatvara prozor, prevlačenje pomera prozor.
- Prave aplikacije: **Sistem** (procesor, memorija, disk, jezgro, procesor računara), **Kontejneri** (pravi Docker: spisak, stanje, port 8080->80), **Kubernetes** (pravi kubectl: konteksti iz `/var/lib/cloudandbear/kubeconfig`, greška klastera), **Terminal** (prava bash ljuska kao nalog cloudandbear, boje, `tty`, `exit`).

**Nije provereno:** pravi laptop (Acer Nitro: dve grafike, HiDPI), touchpad (tap-to-click, skrol sa dva prsta), USB tastatura priključena u hodu, točkić miša, Mreža sa pravim Wi-Fi-jem, pravi klaster, Docker akcije (start/stop/brisanje), restart i isključenje kroz polkit.

## Poznata ograničenja

- Terminal radi kao nalog `cloudandbear` (grupa docker, kubeconfig u `/var/lib/cloudandbear`), ne kao korisnik koji je instalirao sistem. Pravi korisnik dolazi sa ekranom za prijavu (desktop kao korisnik preko logind sesije).
- Kursor je uvek strelica (nema oblika za ivice prozora ni tekst).
- Razmera se zadaje ručno (`--scale`), nema automatske za velike ekrane.
- Terminal: bez ponovnog prelamanja pri promeni širine (miš za programe radi od 2026-11-22).

## Probni postupak (VM)

1. `VBoxManage startvm cab-debian-test --type headless`, pa Enter na GRUB meniju (`controlvm keyboardputscancode 1c 9c`).
2. Live sistem je prazan pri svakom pokretanju i SSH prima samo ključ: javni ključ se ukuca na konzoli (`controlvm keyboardputstring`, korisnik `live` je već prijavljen), SSH je na `127.0.0.1:2228`.
3. `scp` paket, `sudo apt-get install -y ./cab.deb < /dev/null` (apt povlači zavisnosti), pa slike ekrana (`controlvm screenshotpng`), tasteri (`keyboardputscancode`, `keyboardputstring`) i miš preko `/dev/uinput`. Za razvoj bez paketa: `scp` publish i deploy, pa `sudo bash ~/deploy/install.sh`.
