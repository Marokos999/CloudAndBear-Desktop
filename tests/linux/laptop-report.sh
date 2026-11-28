#!/bin/bash
# Provera desktopa na pravom računaru (laptop): vodi kroz spisak proba, pamti odgovore i pravi izveštaj.
#   bash laptop-report.sh              # spisak proba (može da se prekine i nastavi), pa izveštaj
#   bash laptop-report.sh ponovo       # spisak od početka
#   bash laptop-report.sh izvestaj     # samo izveštaj
#   bash laptop-report.sh merenje      # uključi merenje brzine spoljnih programa (ponovo pokreće desktop)
#   bash laptop-report.sh merenje kraj # isključi ga
# Odgovori su u ~/cloudandbear-provere.txt, izveštaj u ~/cloudandbear-izvestaj.txt. Za dnevnike traži sudo lozinku.
# Samo čita stanje (osim merenja). Imena veza i Wi-Fi mreža i lozinke ne upisuje, a MAC i lokalne IP adrese i ime
# korisnika prekriva.
export LC_ALL=C.UTF-8

user=${SUDO_USER:-$(id -un)}
home=$(getent passwd "$user" | cut -d: -f6)
uid=$(id -u "$user")
answers=${CAB_ODGOVORI:-$home/cloudandbear-provere.txt}
out=${CAB_IZVESTAJ:-$home/cloudandbear-izvestaj.txt}
dropin=/etc/systemd/system/cloudandbear-desktop.service.d/90-merenje.conf

root() { if [ "$(id -u)" = 0 ]; then "$@"; else sudo "$@"; fi; }

# neki programi umeju da čekaju zauvek (bluetoothctl kad nema adaptera), pa dobijaju rok i prazan ulaz
limited() { timeout --foreground 15 "$@" < /dev/null || echo "($1: nije odgovorio ili greška)"; }

# naredba u sesiji korisnika desktopa (PipeWire, xdg-mime)
as_user() {
  local run=(env XDG_RUNTIME_DIR="/run/user/$uid" XDG_CURRENT_DESKTOP=CloudAndBear)
  [ "$(id -u)" = 0 ] && [ "$user" != root ] && run=(runuser -u "$user" -- "${run[@]}")
  timeout --foreground 15 "${run[@]}" "$@" < /dev/null
}

# oznaka|grupa|šta probati i šta se očekuje
items() {
  cat << 'EOF'
pokretanje|Osnovno|Posle nadogradnje desktop se pokrenuo i otključava se tvojom lozinkom.
wifi|Osnovno|Wi-Fi je povezan, a ikona u traci pokazuje jačinu signala.
zvucnici|Zvuk|U Firefoxu pusti video sa zvukom: čuje se na zvučnicima laptopa.
jacina|Zvuk|Dok svira: klizač u traci i tasteri za jačinu (Fn) menjaju jačinu, utišavanje radi.
slusalice|Zvuk|Žične slušalice u priključak: zvuk prelazi na njih, a posle izvlačenja se vraća.
bt-zvuk|Zvuk|Bluetooth slušalice (aplikacija Bluetooth): pojave se ispod klizača i zvuk ide na njih.
hdmi-zvuk|Zvuk|HDMI TV ili monitor: njegov izlaz se pojavi ispod klizača (slika na njemu još nije podržana).
firefox|Pregledač|Firefox iz pokretača: stranice, kartice, meni i desni klik.
kucanje|Pregledač|Kucanje č ć š đ ž (SR raspored) i kopiranje iz Firefoxa u Uređivač teksta i nazad.
touchpad|Pregledač|Touchpad u Firefoxu: klik, desni klik i skrol sa dva prsta.
prozor|Pregledač|Uvećanje, vraćanje i pomeranje Firefoxa; video preko celog ekrana (popunjava radnu površinu).
skrol|Pregledač|Skrolovanje dugačke stranice je glatko (ako nije, napiši koliko smeta).
video|Pregledač|Video 1080p ide bez trzanja (ako secka, napiši; i da li se ventilator pojačao).
preuzimanje|Fajlovi|Preuzet fajl iz Firefoxa se otvara iz spiska preuzimanja, a "prikaži u fascikli" otvara Fajlove.
xdg-open|Fajlovi|U Terminalu: "xdg-open ~/Downloads" otvara Fajlove, "xdg-open https://debian.org &" Firefox.
vrste|Fajlovi|U Fajlovima: PDF otvara Firefox, slika Slike, tekst Uređivač teksta.
svetlina|Hardver|Klizač za svetlinu i tasteri za svetlinu (Fn).
usb|Hardver|USB disk: javi se, otvara se u Fajlovima, "Ukloni bezbedno" ga isključuje.
bt-ulaz|Hardver|Bluetooth miš ili tastatura: uparivanje i rad posle restarta (ako imaš).
programi|Sistem|Programi: "Proveri", pa instaliraj i ukloni mali paket (npr. cowsay) sa lozinkom.
sistem|Sistem|Servisi (spisak i dnevnik), diskovi u aplikaciji Sistem, vreme preko mreže u Podešavanjima.
uredjivac|Sistem|Uređivač teksta: otvori, izmeni i sačuvaj fajl; Slike: otvori fotografiju i uvećaj.
zakljucavanje|Bezbednost|Ctrl+Alt+L uz otvoren Firefox: ništa se ne vidi, lozinka otključava, sve je na mestu.
poklopac|Napajanje|Zatvori i otvori poklopac dok video svira: ekran, zvuk i Wi-Fi rade posle buđenja.
restart|Napajanje|Restartuj iz pokretača, pa nastavi skriptu: jačina i izabrani izlaz su ostali.
iskljucivanje|Napajanje|Na bateriji desktop miruje (pozadina stoji), a "Isključi" gasi računar.
EOF
}

answer_of() { [ -f "$answers" ] && grep "^$1|" "$answers" | tail -n 1; }

ask() {
  # fajl odgovora koji pripada drugom korisniku zamenjuje se svojom kopijom (folder je korisnikov)
  if [ -e "$answers" ] && [ ! -w "$answers" ]; then
    cp "$answers" "$answers.kopija" && mv -f "$answers.kopija" "$answers" || { echo "Ne mogu da pišem u $answers."; return 1; }
  fi
  total=$(items | wc -l)
  done_before=0
  for id in $(items | cut -d'|' -f1); do [ -n "$(answer_of "$id")" ] && done_before=$((done_before + 1)); done
  echo "Provera CloudAndBear desktopa: $total proba. Odgovor je slovo, uz njega može napomena."
  echo "  d = radi   n = ne radi   p = preskoči   k = prekini (odgovori ostaju)"
  echo "  primer: n pucketa kad se pojača"
  [ "$done_before" -gt 0 ] && echo "Već odgovoreno: $done_before (od početka: bash laptop-report.sh ponovo)."

  number=0
  while IFS='|' read -r id group text <&3; do
    number=$((number + 1))
    [ -n "$(answer_of "$id")" ] && continue

    echo
    echo "[$number/$total] $group"
    echo "  $text"
    while true; do
      printf '  d/n/p/k: '
      read -r reply || return 1
      word=${reply%%[[:space:]]*}
      note=${reply#"$word"}
      case ${word,,} in
        d | da) letter=da ;;
        n | ne) letter=ne ;;
        p | preskoci | preskoči) letter=preskoceno ;;
        k | kraj) return 1 ;;
        *) continue ;;
      esac
      break
    done
    note=$(printf '%s' "$note" | sed -E 's/^[[:space:]]+//; s/\|/\//g')
    if [ "$letter" = ne ] && [ -z "$note" ]; then
      printf '  Šta se dešava? '
      read -r note || true
      note=$(printf '%s' "$note" | sed 's/|/\//g')
    fi
    echo "$id|$letter|$note" >> "$answers"
    [ "$(id -u)" = 0 ] && chown "$user:" "$answers"
  done 3< <(items)
  return 0
}

section() { echo; echo "== $*"; }

summary() {
  yes=0 no=0 skipped=0 open=0
  lines=
  while IFS='|' read -r id group text; do
    IFS='|' read -r _ result note <<< "$(answer_of "$id")"
    case $result in
      da) yes=$((yes + 1)); mark='da ' ;;
      ne) no=$((no + 1)); mark='NE ' ;;
      preskoceno) skipped=$((skipped + 1)); mark=' - ' ;;
      *) open=$((open + 1)); mark=' ? ' ;;
    esac
    lines+="[$mark] $id ($group): $text${note:+  >> $note}"$'\n'
  done < <(items)
  echo "radi: $yes, ne radi: $no, preskočeno: $skipped, bez odgovora: $open"
  printf '%s' "$lines"
}

report() {
  section "provere"
  summary

  section "sistem"
  date '+%Y-%m-%d %H:%M'
  grep '^PRETTY_NAME=' /etc/os-release
  uname -r
  cat /sys/class/dmi/id/product_name 2> /dev/null

  section "paketi i servis"
  dpkg-query -W -f='${Package} ${Version} ${db:Status-Status}\n' cloudandbear-desktop pipewire wireplumber pipewire-pulse \
    libspa-0.2-bluetooth rtkit xdg-utils firefox-esr alsa-utils network-manager firmware-sof-signed
  echo "servis: $(systemctl is-enabled cloudandbear-desktop) / $(systemctl is-active cloudandbear-desktop)"
  id -nG "$user"

  section "ekran (priključci i drajveri)"
  for c in /sys/class/drm/card*-*; do echo "$(basename "$c") $(cat "$c/status") $(head -n 1 "$c/modes" 2> /dev/null)"; done
  for c in /sys/class/drm/card[0-9]; do echo "$(basename "$c") $(basename "$(readlink -f "$c/device/driver")")"; done

  section "ulazni uređaji"
  grep '^N: Name=' /proc/bus/input/devices

  section "zvuk: PipeWire"
  for unit in pipewire wireplumber pipewire-pulse; do echo "$unit: $(as_user systemctl --user is-active "$unit")"; done
  as_user wpctl status 2>&1 | grep -v '^W ' | sed -n '/^Audio/,/^Video/p'
  as_user wpctl get-volume @DEFAULT_AUDIO_SINK@ 2>&1 | grep -v '^W '

  section "zvuk: ALSA kartice"
  cat /proc/asound/cards

  section "spoljni programi"
  ls "/run/user/$uid" 2> /dev/null | grep -E 'wayland|cloudandbear|pipewire|pulse|bus'
  for type in text/plain image/png inode/directory text/html application/pdf x-scheme-handler/https; do
    echo "$type -> $(as_user xdg-mime query default "$type" 2> /dev/null)"
  done

  section "brzina spoljnih programa (poslednja dva dana; uključuje se sa: merenje)"
  [ -f "$dropin" ] && echo "merenje je uključeno" || echo "merenje je isključeno"
  root journalctl -t CloudAndBear.Device --since '-2 days' --no-pager -o short | grep 'merenje:' | tail -n 60

  section "Bluetooth"
  echo "servis: $(systemctl is-active bluetooth)"
  if systemctl is-active --quiet bluetooth; then
    limited bluetoothctl show | grep -E 'Powered|Discoverable|nije odgovorio'
    echo "povezani:"
    limited bluetoothctl devices Connected
  fi

  section "diskovi (bez imena)"
  limited lsblk -o NAME,TRAN,RM,SIZE,FSTYPE,MOUNTPOINTS | sed -E 's#(/media/[^/]+/).*#\1...#'

  section "svetlina"
  for b in /sys/class/backlight/*; do echo "$(basename "$b") $(cat "$b/brightness")/$(cat "$b/max_brightness")"; done

  section "mreža (bez imena veza)"
  limited nmcli -t -f DEVICE,TYPE,STATE device

  section "napajanje"
  for p in /sys/class/power_supply/*; do
    echo "$(basename "$p") $(cat "$p/status" "$p/online" "$p/capacity" 2> /dev/null | tr '\n' ' ')"
  done

  section "procesor i memorija desktopa (10 s; neka tada ništa ne radi)"
  pid=$(systemctl show -p MainPID --value cloudandbear-desktop)
  if [ "${pid:-0}" -gt 0 ] 2> /dev/null; then
    ticks() { awk '{print $14 + $15}' "/proc/$pid/stat"; }
    before=$(ticks)
    sleep 10
    after=$(ticks)
    echo "$(( (after - before) * 100 / (10 * $(getconf CLK_TCK)) )) % jednog jezgra; memorija: $(awk '/^VmRSS/{print $2, $3}' "/proc/$pid/status")"
  else
    echo "servis ne radi"
  fi

  section "dnevnik desktopa (od pokretanja računara)"
  root journalctl -b -t CloudAndBear.Device --no-pager -o short | grep -v 'merenje:' | tail -n 120
  root journalctl -b -u cloudandbear-desktop --no-pager -o short | tail -n 40

  section "padovi i greške zvuka"
  root journalctl -b --no-pager -o short \
    | grep -iE 'segfault|core dumped|out of memory|oom-kill|(pipewire|wireplumber)[^:]*: .*(error|fail)|cab-app-.*(fail|killed)' | tail -n 40

  section "upozorenja jezgra"
  root journalctl -b -k -p warning --no-pager | tail -n 60
}

# MAC adrese (i u imenima Bluetooth uređaja), lokalne IP adrese i ime korisnika
mask() {
  sed -E \
    -e 's/([0-9A-Fa-f]{2}[:_]){5}[0-9A-Fa-f]{2}/XX:XX:XX:XX:XX:XX/g' \
    -e 's/\b(10|192\.168|172\.(1[6-9]|2[0-9]|3[01])|169\.254)(\.[0-9]{1,3}){2,3}\b/x.x.x.x/g' \
    -e 's/\b[0-9a-fA-F]{1,4}(:[0-9a-fA-F]{0,4}){4,7}\b/x::x/g' \
    -e "s/\\b$user\\b/korisnik/g"
}

write_report() {
  echo
  echo "Pravim izveštaj (oko 15 s). Za dnevnike treba tvoja sudo lozinka."
  root true || echo "Bez sudo lozinke izveštaj neće imati dnevnike."
  # u privremeni fajl pa preimenovanje: stari izveštaj koji je napravio sudo pripada root-u i ne može da se prepiše
  new=$(mktemp "$out.XXXXXX") || { echo "Izveštaj NIJE napisan: ne mogu da pišem u $(dirname "$out")."; return 1; }
  report 2>&1 | mask > "$new"
  chmod 644 "$new"
  [ "$(id -u)" = 0 ] && chown "$user:" "$new"
  if ! mv -f "$new" "$out"; then
    echo "Izveštaj NIJE upisan u $out; novi je u $new."
    return 1
  fi
  grep -m1 '^radi:' "$out"
  echo "Izveštaj je u $out"
  echo "Sa PC-a ga preuzmi (PowerShell):"
  echo "  scp $user@$(hostname -I 2> /dev/null | awk '{print $1}'):$(basename "$out") D:\\cabscratch\\"
}

# merenje broja slika u sekundi koje spoljni programi dobijaju prikazano (poruke u dnevniku desktopa)
timing() {
  if [ "$1" = kraj ]; then
    root rm -f "$dropin" || return 1
    echo "Merenje je isključeno."
  else
    root mkdir -p "$(dirname "$dropin")" || return 1
    printf '[Service]\nEnvironment=CLOUDANDBEAR_WAYLAND_TIMING=1\n' | root tee "$dropin" > /dev/null
    echo "Merenje je uključeno."
  fi
  echo "Desktop se ponovo pokreće za nekoliko sekundi: otvoreni programi se zatvaraju. Otključaj ga i nastavi."
  # kao zasebna sistemska jedinica: zaustavljanje desktopa gasi i Terminal iz kog je skripta pokrenuta
  root systemctl daemon-reload
  root systemd-run --quiet --collect --unit=cab-merenje-restart --on-active=3 \
    sh -c 'systemctl stop cloudandbear-desktop; sleep 3; systemctl start cloudandbear-desktop'
}

case ${1:-} in
  '' | ponovo)
    [ "${1:-}" = ponovo ] && rm -f "$answers"
    if ask; then
      write_report
    else
      echo
      echo "Prekinuto. Nastavi:   bash laptop-report.sh"
      echo "Izveštaj odmah:       bash laptop-report.sh izvestaj"
    fi
    ;;
  izvestaj) write_report ;;
  merenje) timing "${2:-}" ;;
  *)
    sed -n '2,10s/^# \{0,1\}//p' "$0"
    exit 2
    ;;
esac
