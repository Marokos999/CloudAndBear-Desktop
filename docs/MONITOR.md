# Spoljni monitor

Plan od 2026-11-28. **Faza 0 je prošla** istog dana. U samom desktopu još ništa nije urađeno: crta samo na jedan ekran (na laptopu na ugrađeni), pa na spoljnom monitoru nema slike.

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

- Naš izlaz omotava Avalonijin `DrmOutput`: posle svake slike prenosi je na drugi ekran (isti kernel uređaj: drugi izlaz; druga kartica: put A).
- Monitor se traži svake sekunde, kao tastature i miševi.
- Na monitoru se bira 1920x1080. Druge rezolucije: slika u sredini, bez razvlačenja.
- Greška na spoljnom ekranu ga samo isključuje i upisuje se u dnevnik.

**Još nije provereno:** da se Avalonijin `DrmOutput` može ovako omotati. To je prvi korak faze; ako ne može, pišemo ceo izlaz sami.

**Prolazi ako:** u VM-u sa dva ekrana i na laptopu monitor prati desktop (Firefox, video, zaključavanje), priključivanje i isključivanje rade, a izmereno opterećenje procesora je prihvatljivo.

### Faza 2: prošireni desktop

- Naš izlaz crta veću radnu površinu i svakom ekranu daje njegov deo.
- Ljuska dobija spisak ekrana: traka i pokretač na glavnom, uvećanje i ceo ekran po ekranu, miš prelazi između ekrana, zaključavanje pokriva oba.
- Wayland programima se prijavljuju oba ekrana.
- Podešavanja: preslikavanje ili proširenje, monitor levo ili desno.

**Još nije provereno:** da li Avalonia preuređuje prozor kad se veličina promeni u hodu. Ako ne može, promena rasporeda tražiće ponovno pokretanje desktopa, uz upozorenje.

**Prolazi ako:** prozor se prevlači na monitor i tamo uveličava, a posle isključivanja monitora svi prozori su na ekranu laptopa.

### Faza 3: po potrebi

Kopija preko grafike (put B), samo ako je faza 1 prespora.

## Gde se proverava

VirtualBox VM sa dva monitora pokriva dva izlaza na istoj kartici i ljusku. Prenos sa kartice na karticu i `nouveau` mogu se proveriti samo na laptopu.

## Rizici

| Rizik | Šta radimo |
|---|---|
| `nouveau` ne radi pouzdano na ovoj kartici | faza 0 pre ostalog posla; spoljni ekran se pri grešci isključuje, desktop radi dalje |
| Sporo kopiranje | merenje u fazi 1; zaustavljena animacija pozadine; put B |
| NVIDIA troši bateriju dok je monitor priključen | kartica se otvara samo dok je monitor tu |
| Greška u našem izlazu ostavlja crn ekran | u fazi 1 ekran laptopa i dalje crta Avalonijin kod; `Ctrl+Alt+Q` vraća konzolu |

## Van plana

Više od dva ekrana, različite razmere po ekranu, okretanje slike, USB adapteri sa DisplayLink-om, NVIDIA-in zatvoreni upravljački program.
