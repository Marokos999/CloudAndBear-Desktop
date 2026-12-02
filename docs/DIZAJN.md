# Dizajn Cloud & Bear distribucije: uzor i plan (2026-12-02)

Cilj: da Cloud & Bear izgleda kao jedna celina, ne kao skup programa. Uzor je estetika Linux desktopa koji se deli po društvenim mrežama ("rice"), ali sa onim što naš desktop može i hoće: Debian, naš kompozitor, tema "Čuvar oblaka" (tamnoplava noć, narandžasti akcenat, medved).

> **Dopuna (2026-12-02):** Marko hoće da sistem izgleda i radi kao ML4W OS. Istraživanje sa tačnim vrednostima i novim planom je u `docs/DIZAJN-ML4W.md`; ovaj plan ostaje kao prvi nacrt, a redosled važi onaj iz novog dokumenta.

## Uzor

Reel `nxtech._` (Arch Linux + ML4W + Hyprland, 2026-11-28, `instagram.com/reel/DgTPoh0ozBT`). Marko ga je dao samo kao dizajnerski uzor; Termux i aux se ne pojavljuju u njemu (otvoreno pitanje niže). U kadrovima: ispis sistema (neofetch sa ML4W logom), pregled svih radnih površina odjednom, birač pozadine kao red sličica, tanka traka sa satom, plutajući zaobljeni paneli iznad velike pozadine.

| Uzimamo | Ne uzimamo |
|---|---|
| Plutajući, zaobljeni paneli sa razmakom od ivice | Zamućenje (blur) i prozirne površine: DRM crta softverski, pa bi sat i animirana pozadina opteretili procesor |
| Pregled radnih površina (kod nas okruženja) | Pločasti raspored prozora (tiling) i animacije prozora |
| Birač pozadine kao red sličica | Gornja traka (imamo donju traku i dok) |
| Ispis sistema u stilu neofetch-a | Arch, AUR, Hyprland (ostajemo na Debianu i svom kompozitoru) |

## Principi dizajna

1. **Jedan jezik boja:** tokeni iz `Theme/Tokens.axaml`; narandžasta znači aktivno ili glavno, crvena samo opasnost, zelena ispravno, žuta oprez. Nove boje se ne dodaju mimo tokena.
2. **"Staklo" bez providnosti:** površine su neprozirne, u dva stepena (`Surface`, `SurfaceRaised`), sa tankom ivicom od 1 px; dubina se pravi razmakom i ivicom, ne senkom.
3. **Plutanje:** paneli stoje 8 px od ivice ekrana, uglovi 16 (`RadiusL`), a pozadina se vidi oko njih.
4. **Ikone:** linije na mreži 16×16, boja teksta, akcenat za izabrano (kao u traci i doku).
5. **Jedan font** (Inter) i veličine iz tokena (`FontSize*`).

## Koraci

Svaki korak je prvo izgled (snimak koji Marko vidi), pa tek onda ponašanje, kao kod doka.

### 1. Plutajući paneli
- Traka i dok dobijaju razmak 8 px od ivica ekrana i zaobljenje 16; između njih i ivice se vidi pozadina.
- Radna površina prozora (`WorkAreas`) računa razmake: maksimizovan prozor ne ulazi pod panele, a prozor preko celog ekrana i dalje prekriva sve.
- Menjaju se: `Theme/PanelStyles.axaml`, `Theme/DockStyles.axaml`, raspored u `Views/DesktopView.axaml`, `DesktopViewModel` (`SetPanelHeight`, `SetDockWidth`), položaji pokretača, kalendara i menija (iznad trake plus razmak), provere radne površine.
- Isto za traku na drugom monitoru.
- Rizik: zaobljeni uglovi traže isecanje (`ClipToBounds`) panela, a pozadina se animira; proveriti potrošnju procesora u VM-u.

### 2. Ispis sistema
- Kartica "O sistemu" na vrhu aplikacije Sistem: logo (oblak i medved, vektor) levo, desno red po red ključ (u akcentu) i vrednost: Cloud & Bear (verzija desktopa), Debian, jezgro, računar, procesor, memorija, disk, rad bez prekida, paketi, ekran (rezolucija i razmera), tema.
- Dugme "Kopiraj" stavlja ispis u klipbord kao običan tekst (za forum i prijave grešaka).
- `ISystemService` već daje jezgro, ime računara, rad bez prekida i memoriju; dodaju se ime sistema (`/etc/os-release`), procesor (`/proc/cpuinfo`), broj paketa (`dpkg-query`) i desktop verzija. Samo čitanje, bez novih prava.
- Lažna izvedba za pregled na PC-u kao i kod ostalih servisa.

### 3. Birač pozadine
- Kartica "Pozadina" u Podešavanjima: red zaobljenih sličica, izabrana ima narandžast okvir, klik menja pozadinu odmah. Medved (statična i animirana) ostaje jedna od pozadina.
- Izbor se pamti u `settings.json`; zaključani ekran koristi istu pozadinu.
- Treba 6 do 8 novih pozadina (1920×1080, JPEG, oko 300 do 600 KB; paket je danas 38 MB). Pravimo ih sami (Flux/ComfyUI, prompt kao u `assets/wallpaper-bear-prompt.txt`), da nema tuđih autorskih prava.
- Moguć je i folder korisnika (`~/Pictures/Wallpapers`) kao dodatni izvor, u istoj kartici.

### 4. Pregled okruženja
- Jedan taster (predlog: Alt+F2 ili Super+Tab) otvara sloj preko radne površine sa četiri velike kartice, po jedna za okruženje (DevOps, Cloud, Network, Security): ikona, naziv i umanjeni prozori kao pravougaonici sa ikonom i naslovom. Klik bira okruženje i zatvara pregled, Escape ga zatvara.
- **Zavisi od razdvajanja prozora po okruženjima** (funkcionalnost doka koja još nije urađena). Prvo izgled sa izmišljenim prozorima, posle stvarni.
- Žive sličice prozora tek kasnije (softversko crtanje), do tada naslov i ikona.

## Predloženi redosled

1. Plutajući paneli: menja geometriju radne površine, pa ide prvi dok je dok još samo izgled.
2. Ispis sistema: mali i nezavisan.
3. Birač pozadine: traži izbor i pravljenje slika.
4. Pregled okruženja: tek kad okruženja stvarno razdvajaju prozore.

Pre svakog koraka snimci (`tools/CloudAndBear.Snapshot`), posle njega provere i snimci za pregled, pa paket i probe na laptopu kao i dosad.

## Otvoreno

- **Termux i aux:** Marko je rekao da "treba da budu deo ovoga", ali nije objašnjeno šta su u njegovoj zamisli (četvrto okruženje, program u doku ili pomoćni red). Video sa uzorom ih ne sadrži.
- **Broj okruženja:** četiri (DevOps, Cloud/Platform, Network, Security; Security dodat 2026-12-02); programi se zasad dele među okruženjima.
- **Taster za pregled okruženja:** Alt+F2, Super+Tab ili drugi.
