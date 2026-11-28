# Provera na laptopu

Skripta `tests/linux/laptop-report.sh` vodi kroz spisak proba (26, svaka jedno slovo i po želji napomena), meri brzinu spoljnih programa i pravi izveštaj. Traje oko pola sata; može da se prekine i nastavi.

## 1. Novi paket

Na GitHubu: **Actions → Paket → Run workflow**, i sačekaj da prođe (paket mora biti noviji od poslednjeg commita).

## 2. Skripta na laptop (PowerShell na PC-u)

```powershell
scp "D:\CloudAndBear Desktop\tests\linux\laptop-report.sh" marokos@192.168.1.5:
```

## 3. Nadogradnja (Terminal na laptopu)

```bash
sudo apt update && sudo apt upgrade
sudo apt install firefox-esr
```

Desktop se pri nadogradnji ponovo pokreće; otključaj ga i otvori Terminal.

## 4. Merenje i probe (Terminal na laptopu)

```bash
bash laptop-report.sh merenje     # desktop se ponovo pokreće
bash laptop-report.sh             # spisak proba, na kraju izveštaj
```

- Odgovor: `d` radi, `n` ne radi, `p` preskoči (nemaš uređaj), `k` prekini. Napomena ide posle slova: `n pucketa kad pojačam`.
- Proba "restartuj" i "isključi": odgovori posle ponovnog pokretanja, skripta nastavlja gde je stala (`bash laptop-report.sh`).
- Ponovo od početka: `bash laptop-report.sh ponovo`. Samo izveštaj: `bash laptop-report.sh izvestaj`.

## 5. Kraj

```bash
bash laptop-report.sh merenje kraj
```

Izveštaj preuzmi na PC (PowerShell) i javi da je tu:

```powershell
scp marokos@192.168.1.5:cloudandbear-izvestaj.txt D:\cabscratch\
```

Izveštaj ne sadrži imena Wi-Fi mreža ni lozinke, a MAC i lokalne IP adrese i ime korisnika su prekriveni. Ne ide u repozitorijum.

## Dijagnoza: jačina, svetlina i tasteri

Kad nešto od toga ne radi. Traje oko 3 minuta; gledaj i slušaj laptop, a na pitanja odgovaraj sa PC-a. Skripta kratko menja jačinu i svetlinu pa ih vraća, a od tastera beleži samo posebne (zvuk, svetlina i slične), nikad slova.

```powershell
ssh -t marokos@192.168.1.5 "bash laptop-report.sh dijagnoza"
```

```powershell
scp marokos@192.168.1.5:cloudandbear-dijagnoza.txt D:\cabscratch\
```

## Uživo: šta menjaju klizači i tasteri

Kad dijagnoza ne pokaže zašto klizač ili taster ne rade. Četiri koraka (klizač jačine, klizač svetline, tasteri za jačinu, tasteri za svetlinu): uputstvo se ispiše na PC-u, uradiš to na laptopu, pa na PC-u pritisneš Enter i odgovoriš na dva pitanja. Za svaki korak se beleže promene jačine (PipeWire i ALSA) i svetline, tasteri koji ne pišu tekst i broj klikova i pomeraja miša ili touchpada, a na početku i da li se iz okruženja desktopa stiže do PipeWire-a. Nema roka, a pre početka otključaj desktop.

```powershell
ssh -t marokos@192.168.1.5 "bash laptop-report.sh uzivo"
```

```powershell
scp marokos@192.168.1.5:cloudandbear-uzivo.txt D:\cabscratch\
```

## Svetlina koja ne menja ekran

Na nekim laptopima sa Intel i NVIDIA grafikom jezgro izabere uređaj za svetlinu koji ekran ne sluša (`nvidia_wmi_ec_backlight`). Rešenje: parametar jezgra `acpi_backlight=native`, posle koga svetlinu vodi Intel grafika (`intel_backlight`). Na Acer Nitro AN517-55 ovo je potvrđeno (2026-11-28). Parametar ostaje i posle restarta i nadogradnji jezgra dok se ne ukloni.

```powershell
ssh -t marokos@192.168.1.5 "bash laptop-report.sh svetlina-jezgro && sudo reboot"
```

Vraćanje kako je bilo:

```powershell
ssh -t marokos@192.168.1.5 "bash laptop-report.sh svetlina-jezgro kraj && sudo reboot"
```

## Ako nešto zapne

- Desktop se zaglavio: `Ctrl+Alt+Q` vraća konzolu; prijavi se i pokreni `bash laptop-report.sh izvestaj`. Ako ni to ne radi, isto uradi sa PC-a preko `ssh marokos@192.168.1.5`.
- Zvuk ne radi: u izveštaju je stanje PipeWire-a; privremeno pomaže `systemctl --user restart pipewire wireplumber pipewire-pulse`.
