# Instalacija na ovaj PC (pored Windowsa, na disku D:)

Računar: Gigabyte A520M K (UEFI, BIOS F5), Ryzen 5 5500, GeForce GTX 1650, 32 GB.
Diskovi: **Kingston NVMe 466 GB** (Windows, `C:`, ne dira se) i **Samsung SATA 1 TB** (`D:`: projekti, VM-ovi, ključevi). Linux ide u prostor oslobođen na Samsungu, sa sopstvenim EFI-jem, pa se disk sa Windowsom uopšte ne menja.

Provereno pre početka (2026-12-06): slika `D:\VMs OS\iso-0412b\cloudandbear-debian.iso` (04.12. 15:13) ima ispravan SHA-256 (`734238a2…b84e`). Slika ima `firmware-nvidia-gsp` i `firmware-nvidia-graphics` (GTX 1650 radi preko `nouveau`), `firmware-realtek` (Ethernet). `os-prober` **nije** na spisku paketa slike, pa Windows u GRUB meniju nije zagarantovan. **Nije provereno:** da li desktop dobija sliku na ovoj grafičkoj kartici (prva probana NVIDIA), i da li je Paket za poslednji commit objavljen (slika je starija od poslednja tri commita; posle instalacije ide `apt upgrade`).

**Rezultat (2026-12-06):** instalirano po ovom uputstvu na Samsung 1 TB: ESP 1 GB, ext4 141 GB (`/`) i swap 7,7 GB posle smanjenja `D:` na 781,5 GB. Windows se dižu normalno, a `D:` je netaknut i zdrav. Marko je javio da je sve prošlo kako treba. Izlazi komandi iz dela "Prvo dizanje" (grafika `nouveau`, mreža) nisu zabeleženi.

## 0. Pre svega

- **Ključevi:** kopiraj `D:\CloudAndBear Linux\keys` na drugo mesto (ne na fleš koji se briše). Smanjivanje NTFS-a je bezbedno, ali se dira tabela particija diska sa ključevima.
- **BitLocker:** `C:` izgleda zaštićen BitLockerom. Zato **ne menjaj Secure Boot ni BIOS podešavanja ako ne moraš**, a ključ za oporavak drži pri ruci (`account.microsoft.com/devices/recoverykey`). Disk `D:` izgleda nije šifrovan (potvrdi u Settings → Privacy & security → Device encryption / BitLocker; ako jeste, ne smanjuj ga dok ne razmislimo).
- Windows: isključi brzo pokretanje (Control Panel → Power Options → Choose what the power buttons do → isključi "Turn on fast startup"), da `D:` ne ostane "u hibernaciji". Hibernacija je već isključena.

## 1. Slika na fleš

Fleš u računaru (Kingston DataTraveler 3.0, 57,7 GB, `E:`) ima stari sadržaj i **briše se**. Rufus (`winget install Rufus.Rufus`, ili sa rufus.ie): Device = taj fleš, Boot selection = `cloudandbear-debian.iso`, na pitanje o režimu izaberi **DD Image mode**, pa START. Pre toga proveri da ti je u listi samo fleš od 57,7 GB.

## 2. Mesto na disku D:

Disk Management (`diskmgmt.msc`) → desni klik na `D:` → **Shrink Volume** → upiši `153600` (150 GB). Ako nudi manje, ugasi pretragu i oporavak sistema za `D:`, privremeno ugasi paging fajl na `D:` (ako ga ima) i probaj ponovo. Mesto ostaje kao **Unallocated**: ne pravi novu particiju u Windowsu, jer instalater sam pravi particije za Linux (i EFI, kog u Windowsu ne bi imao čime da napravi kako treba). Ako si ipak napravio "New Simple Volume" od tih 150 GB, vrati ga: desni klik na **tu novu** particiju (ne na `D:`, proveri veličinu) → **Delete Volume**, i opet ostaje Unallocated.

## 3. Dizanje sa fleša

Isključi računar, pritisni **F12** (Gigabyte boot meni) odmah posle uključivanja i izaberi **UEFI: Kingston DataTraveler…**. U meniju slike izaberi instalaciju ("Install"). Ako se ne digne zbog Secure Boot-a, javi pre nego što išta menjaš u BIOS-u.

## 4. Instalater (ovde se greši)

1. Jezik, država, tastatura, mreža (kablom), ime računara `cloudandbear`, korisnik i lozinka: kuca ih Marko, ništa se ne snima.
2. Particionisanje: **"Guided – use the largest continuous free space"** (NE "entire disk" i NE "encrypted LVM": oni bi uzeli ceo disk). Izaberi disk **Samsung 1 TB (SATA, obično `sda`)**, ne NVMe od 500 GB. Raspored: "All files in one partition".
3. Na ekranu sa pregledom (poslednja provera pre upisa) u spisku sme da piše samo **nove** particije (`#3`, `#4`...) na tom disku. Ako piše da se formatira `#2` ili bilo šta na `nvme0n1`, **izaberi "No"** i vrati se.
4. Bez šifrovanja u ovom prvom pokušaju. Šifrovan disk (LUKS) ide ručnim particionisanjem; to radimo kad prvi pokušaj proradi.
5. GRUB ide na EFI tog diska automatski. Windows ne mora da se pojavi u GRUB meniju (nema `os-prober`); to se rešava posle (`sudo apt install os-prober && sudo update-grub`), a F12 meni uvek nudi oba sistema.

## 5. Posle instalacije

- Izvuci fleš kad instalater javi. U BIOS-u (Del) ili preko F12 biraš između **debian** (GRUB, Linux) i **Windows Boot Manager** (Windows, nepromenjen).
- Prvi ulazak: ekran prvog pokretanja (tastatura, lozinka naloga). Zatim u Terminalu: `sudo apt update && sudo apt upgrade` (donosi poslednji dizajn, ako je Paket objavljen).
- Za proveru grafike, ako desktop ne uđe ili je crn ekran: Ctrl+Alt+F2, pa `journalctl -b -p warning` i `ls /dev/dri`; pošalji izlaz.

## Prvo dizanje: šta proveriti (dok si u Linuxu, Claude na ovom PC-u nije dostupan)

Sesija sa Claude-om radi na Windowsu ovog računara, pa dok je on ugašen ili u Linuxu, veze nema; ništa se ne gubi i nastavlja se kad se vratiš u Windows. Zato zapisuj ili slikaj telefonom.

1. Posle "Installation complete" izvadi fleš i restartuj. **F12 → debian**. Ako se digne Windows, ponovo F12.
2. Desktop se diže sam, pa ekran prvog pokretanja (tastatura, lozinka naloga). Zabeleži: da li je ekran crn, koliko traje dizanje, da li radi miš i tastatura.
3. U Terminalu desktopa (ako ne ide: Ctrl+Alt+F2 za konzolu) otkucaj redom i slikaj izlaz:
   - `ls /dev/dri` (treba `card0` i `renderD128`)
   - `lsmod | grep nouveau`
   - `ip -br a` (mreža)
   - `lsblk -f` (`sda` treba da ima NTFS `D:` i tri nove particije; `nvme0n1` nepromenjen)
   - `journalctl -b -p warning --no-pager | head -40`
   - `sudo apt update && sudo apt upgrade` (donosi poslednji dizajn)
4. Ako je ekran crn: slikaj ga, pa Ctrl+Alt+F2, prijavi se i radi gornje komande.
5. Povratak u Windows: restart, **F12 → Windows Boot Manager**. Ako traži BitLocker ključ za oporavak, nalazi se na `account.microsoft.com/devices/recoverykey`.
6. U Windowsu mi javi šta si video (slike ekrana su dovoljne).

## Povratak (ako ne valja)

Windows i `C:` nisu diran. Za uklanjanje Linuxa: u Disk Management obriši Linux particije na Samsungu pa **Extend Volume** na `D:`, a "debian" unos iz boot menija skloni u BIOS-u ili alatom za EFI unose. Ništa u Windowsu ne zavisi od njega.
