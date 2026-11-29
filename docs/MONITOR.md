# Spoljni monitor

Plan od 2026-11-28. **Faze 0, 1 (preslikavanje) i 2 (prošireni desktop) su prošle na laptopu** (2026-11-28 i 29). Radi sa monitorom na drugoj grafičkoj kartici (HDMI na ovom laptopu).

## Cilj

Priključen monitor prikazuje desktop, prvo istu sliku kao laptop (preslikavanje), a zatim svoj deo radne površine (prošireni desktop). Priključivanje i isključivanje rade bez ponovnog pokretanja desktopa, a greška na spoljnom ekranu ne ruši desktop.

## Šta znamo

**Laptop** (izveštaj od 2026-11-28, bez priključenog monitora):

| Grafika | Upravljački program | Priključci |
|---|---|---|
| `card0` (Intel) | `i915` | `eDP-1` (ekran laptopa, 1920x1080), `DP-1`, `DP-2` |
| `card1` (NVIDIA) | `nouveau` | **`HDMI-A-1`**, `DP-3`, `eDP-2` |

- HDMI priključak vodi NVIDIA, a desktop crta Intel grafikom. Slika zato mora da pređe sa jedne kartice na drugu.
- `DP-1` i `DP-2` su na Intel grafici. Pretpostavka je da su to USB-C priključci; to treba proveriti monitorom ili adapterom.
- U dnevniku jezgra `nouveau` je imao greške pri buđenju iz spavanja.
- Sa monitorom na HDMI-ju (2026-11-28) `HDMI-A-1` je `connected`, 1920x1080, kao i ekran laptopa. NVIDIA je AD107, a `nouveau` je pri priključivanju napravio `/dev/fb1` za taj ekran.

**Avalonia 12.1.6** (pročitan izvorni kod `Avalonia.LinuxFramebuffer`):

- Podržava jedan izlaz: jedan priključak, jedan `TopLevel`. Podrška za više monitora nije nađena.
- Veličina slike se određuje jednom, pri pravljenju `DrmOutput`-a. Događaj promene veličine niko ne šalje.
- `IOutputBackend` i `IGlOutputBackend` su javni, pa možemo ubaciti svoj izlaz. Pozivi libdrm-a i GBM-a su interni, pa ih deklarišemo sami.
- `DrmOutput` se posle neuspeha ne sme praviti ponovo (rušio je desktop, vidi `docs/DEVICE.md`).

## Kako slika stiže na HDMI

| | A) kopija preko procesora | B) kopija preko grafike |
|---|---|---|
| Kako | posle svake slike desktop je pročita iz Intel grafike i upiše u bafer druge kartice (dumb buffer) | bafer se deli (PRIME), a `nouveau` ga sam prepiše |
| Zavisi od | samo od osnovnog KMS-a, radi sa svakim upravljačkim programom | od `nouveau` 3D podrške za ovu karticu |
| Cena | oko 500 MB/s pri 1080p i 60 slika u sekundi; opterećenje procesora treba izmeriti | manja, ali više koda i veći rizik |

**Preporuka: A**, a B samo ako merenje pokaže da je A prespor. Dok se na ekranu ništa ne menja, ne crta se ni kopira. Animirana pozadina menja svaku sliku, pa je uz spoljni monitor verovatno treba zaustaviti ili usporiti.

Na priključku Intel grafike kopija ne treba: ista slika se postavlja na drugi izlaz iste kartice.

## Faze

### Faza 0: provera na laptopu

Bez koda desktopa. Sa priključenim monitorom:

1. Koji priključak postaje `connected` i koje rezolucije daje (HDMI, a po mogućstvu i USB-C). **HDMI je prošao**, USB-C nije probano.
2. Probna slika preko KMS-a: `modetest -M nouveau -s HDMI-A-1:1920x1080` (paket `libdrm-tests`) pokazuje obojene trake dok se ne pritisne Enter. Desktop tu karticu ne koristi, pa može da radi. Upis u `/dev/fb1` nije uspeo („Operation not permitted“): jezgro ga tako odbija dok je taj bafer suspendovan, verovatno jer NVIDIA tada spava.

**Prolazi ako:** monitor je prepoznat i `nouveau` na njemu prikaže probnu sliku. Ako `nouveau` to ne može, HDMI ostaje bez slike uz slobodne upravljačke programe, a ostaje put preko USB-C.

**Prošlo (2026-11-28, laptop):** na HDMI monitoru su se videle probne trake, dok je desktop radio na ekranu laptopa.

### Faza 1: preslikavanje

- `ScreenOutput.cs` omotava Avalonijin `DrmOutput` i pre prikaza na laptopu daje sliku niti za monitor (`ExternalMonitor.cs`), a ona je prikazuje na drugoj kartici preko dumb bafera (`ExternalScreen.cs`, put A).
- Monitor se traži svake sekunde, kao tastature i miševi. Dok nije priključen, druga kartica se ne otvara.
- Na monitoru se bira rezolucija laptopa. Ako je monitor nema: ona koju preporučuje, slika u sredini, bez razvlačenja.
- Greška na spoljnom ekranu ga samo isključuje i upisuje se u dnevnik; ponovo se proba kad se monitor isključi i priključi.
- **Još nije urađeno:** monitor na istoj kartici kao ekran laptopa (USB-C na Intel grafici).

**Provereno u VM-u** (2026-11-28, paket `+202611281853`): desktop sa omotačem radi kao pre; slika uzeta iz grafike ista je kao na ekranu, i posle promene na desktopu (čitanje oko 10 ms po slici uz softversko crtanje); KMS deo (uključivanje ekrana, boje, uspravna slika, smena bafera) prošao je u probnoj verziji na ekranu VM-a. VM nema drugu karticu (Debianovo jezgro nema `vkms`), pa se prenos na drugu karticu proverava samo na laptopu.

**Na laptopu (2026-11-28, paket `+202611281853`):** desktop se vidi na HDMI monitoru, a priključivanje u hodu i video rade (potvrđeno ručno). Opterećenje procesora nije izmereno.

### Faza 2: prošireni desktop

Podrazumevano kad se priključi monitor; u Podešavanjima se bira preslikavanje, i da li je monitor levo ili desno.

- Desktop se crta na veću površinu u grafici (`OffscreenSurface.cs`, traži OpenGL ES 3): ekran laptopa dobija svoj deo, a monitor, u svojoj preporučenoj rezoluciji, svoj. Novu veličinu Avaloniji javljamo sami. Ako veća površina ne uspe, slika se preslikava.
- Oba ekrana imaju traku (od 2026-11-29; na monitoru Start, aplikacije i sat). Pokretač, kalendar, meniji i poruke stoje na ekranu na kom se poslednji put kliknulo, i tamo se otvaraju novi prozori; zaključana kartica je na laptopu. Prozori se prevlače između ekrana, a uvećavaju (i idu preko celog ekrana, na zahtev programa) na onom na kom su.
- Miš ostaje na ekranima (i kad su različite visine). Zaključavanje zatamnjuje i drugi ekran. Posle isključivanja monitora njegovi prozori prelaze na laptop.
- Na monitoru je statična pozadina, da animacija ne troši procesor dva puta.
- Wayland programi (Firefox) vide oba ekrana (`wl_output`: `CAB-1` laptop, `CAB-2` monitor) i znaju na kom im je prozor (`wl_surface.enter`/`leave`; prozor je na ekranu na kom mu je sredina). Meniji ostaju na ekranu na kom se otvaraju. Kad se monitor isključi, `CAB-2` nestaje, a programi rade dalje.
- **Još nije urađeno:** prečica za premeštanje prozora na drugi ekran ne postoji.

**Provereno** (2026-11-28): provere ljuske i uređaja; u VM-u, probnom verzijom koja sliku „monitora“ od 1600x900 upisuje u fajl: proširenje, prevlačenje mišem i uvećanje na drugom ekranu, isključivanje i ponovno priključivanje, prelaz na preslikavanje i monitor levo iz Podešavanja, zaključavanje.

**Programi i drugi ekran** (2026-11-29): pravim protokolom (`tests/CloudAndBear.Probe.Wayland`) i u VM-u, paketom `+202611290653` i istom probnom verzijom monitora, sa Firefoxom ESR: prevlačenje na monitor, meni na monitoru (koristi i visinu preko one koju ima ekran laptopa), uvećanje, isključivanje (običan i uvećan prozor prelaze na laptop, meni tamo radi) i ponovno priključivanje; Firefox i desktop se nisu rušili.

**Na laptopu (2026-11-29, paket `+202611281920`):** prošireni desktop radi na HDMI monitoru (potvrđeno ručno). Brzina nije izmerena, a prijava drugog ekrana programima još nije probana.

**Traka na monitoru i ceo ekran** (2026-11-29, paket `+202611291035`): provere ljuske i protokola, i u VM-u sa istom probnom verzijom monitora i malim probnim Wayland programom: traka na monitoru, kalendar sa njenog sata, ceo ekran na monitoru i na ekranu računara (traka drugog ostaje), pokretač iznad programa preko celog ekrana i povratak u prozor. **Na laptopu (isti paket, YouTube u Google Chrome-u, snimak):** prvi klik na ceo ekran stavio je ceo pregledač preko ekrana (kao F11), a tek drugi video. Desktop je na zahtev prvo odgovarao "još nije preko celog ekrana". Od paketa `+202611291109` odgovara jednom, stanjem i veličinom zajedno (`tests/CloudAndBear.Probe.Wayland`). **Ispravka na laptopu radi** (potvrđeno ručno, 2026-11-29). U VM-u se sa Firefoxom ESR greška nije javljala ni sa starim ponašanjem.

**Prolazi ako:** na laptopu prozor ide na monitor i tamo radi (i Firefox), isključivanje vraća sve na laptop, a brzina je prihvatljiva.

**Proba na laptopu** (posle workflow-a **Paket**). Nadogradnja, pa priključi monitor:

```powershell
ssh -t marokos@192.168.1.5 "sudo apt update && sudo apt upgrade"
```

Šta desktop kaže o monitoru:

```powershell
ssh -t marokos@192.168.1.5 "sudo journalctl -b -t CloudAndBear.Device | grep -i monitor"
```

### Faza 3: po potrebi

Kopija preko grafike (put B), samo ako je faza 1 prespora.

## Gde se proverava

VirtualBox VM ima jednu grafičku karticu, a Debianovo jezgro nema `vkms`: drugi ekran se u VM-u glumi probnom verzijom koja njegovu sliku upisuje u fajl (nije u repozitorijumu). Prenos na drugu karticu i `nouveau` mogu se proveriti samo na laptopu.

## Rizici

| Rizik | Šta radimo |
|---|---|
| `nouveau` ne radi pouzdano na ovoj kartici | faza 0 pre ostalog posla; spoljni ekran se pri grešci isključuje, desktop radi dalje |
| Sporo kopiranje | merenje (`bash laptop-report.sh merenje`); zaustavljena animacija pozadine; put B |
| NVIDIA troši bateriju dok je monitor priključen | kartica se otvara samo dok je monitor tu |
| Greška u našem izlazu ostavlja crn ekran | ekran laptopa prikazuje Avalonijin `DrmOutput`; ako veća površina ne uspe, prelazi se na preslikavanje; `Ctrl+Alt+Q` vraća konzolu |

## Van plana

Više od dva ekrana, različite razmere po ekranu, okretanje slike, USB adapteri sa DisplayLink-om, NVIDIA-in zatvoreni upravljački program.
