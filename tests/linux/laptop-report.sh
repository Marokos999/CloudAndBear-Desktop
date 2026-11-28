#!/bin/bash
# Provera desktopa na pravom računaru (laptop): vodi kroz spisak proba, pamti odgovore i pravi izveštaj.
#   bash laptop-report.sh              # spisak proba (može da se prekine i nastavi), pa izveštaj
#   bash laptop-report.sh ponovo       # spisak od početka
#   bash laptop-report.sh izvestaj     # samo izveštaj
#   bash laptop-report.sh merenje      # uključi merenje brzine spoljnih programa (ponovo pokreće desktop)
#   bash laptop-report.sh merenje kraj # isključi ga
#   bash laptop-report.sh dijagnoza    # jačina, svetlina i posebni tasteri: treba gledati i slušati laptop
#   bash laptop-report.sh uzivo        # 4 koraka: šta menjaju klizači i tasteri desktopa
#   bash laptop-report.sh svetlina-jezgro [kraj]   # proba: jezgro sa acpi_backlight=native (kraj ga uklanja)
# Odgovori su u ~/cloudandbear-provere.txt, a izveštaj, dijagnoza i beleška uživo u ~/cloudandbear-*.txt. Za dnevnike
# traži sudo lozinku. Samo čita stanje (osim merenja, parametra jezgra i dijagnoze, koja posle probe vraća jačinu i
# svetlinu). Imena veza i Wi-Fi mreža i lozinke ne upisuje, MAC i lokalne IP adrese i ime korisnika prekriva, a od
# tastera nikad ne beleži slova, brojeve i znake.
export LC_ALL=C.UTF-8

user=${SUDO_USER:-$(id -un)}
home=$(getent passwd "$user" | cut -d: -f6)
uid=$(id -u "$user")
answers=${CAB_ODGOVORI:-$home/cloudandbear-provere.txt}
out=${CAB_IZVESTAJ:-$home/cloudandbear-izvestaj.txt}
dropin=/etc/systemd/system/cloudandbear-desktop.service.d/90-merenje.conf
backlight=${CAB_BACKLIGHT:-/sys/class/backlight}   # proba u VM-u zadaje izmišljen folder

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
    libspa-0.2-bluetooth rtkit xdg-utils firefox-esr alsa-utils alsa-ucm-conf libavcodec61 network-manager firmware-sof-signed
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

# ---- dijagnoza: zašto ne rade jačina, svetlina ili tasteri ----

# pitanje na ekran, odgovor "da" ili "ne"
yes_no() {
  local reply
  printf '  %s (d/n): ' "$1" >&2
  read -r reply
  case ${reply,,} in d | da) echo da ;; *) echo ne ;; esac
}

pause_for() {
  printf '  %s Zatim pritisni Enter. ' "$1"
  read -r _
}

# tasteri pritisnuti tokom probe u istom terminalu ne smeju da postanu odgovor na sledeće pitanje
flush_input() { if [ -t 0 ]; then while read -r -t 0.2 -n 1000 _; do :; done; fi; }

sink_volume() { as_user wpctl get-volume @DEFAULT_AUDIO_SINK@ 2>&1 | grep -v '^W '; }

# sadašnja vrednost ALSA kontrole (sirova), za vraćanje posle probe
mixer_value() { amixer -c "$1" sget "$2" 2> /dev/null | sed -nE 's/.*Playback ([0-9]+) \[.*/\1/p' | head -n 1; }

backlight_values() {
  for b in "$backlight"/*; do
    [ -e "$b/brightness" ] || continue
    echo "$(basename "$b") ($(cat "$b/type")): $(cat "$b/brightness")/$(cat "$b/max_brightness"), stvarno $(cat "$b/actual_brightness" 2> /dev/null)"
  done
}

# stanje pre proba
facts() {
  section "paketi"
  dpkg-query -W -f='${Package} ${Version} ${db:Status-Status}\n' cloudandbear-desktop alsa-ucm-conf libasound2t64 pipewire-alsa libavcodec61

  section "zvučni izlaz"
  as_user wpctl status 2>&1 | grep -v '^W ' | sed -n '/^Audio/,/Sources:/p'
  as_user pw-dump --no-colors 2> /dev/null | python3 -c '
import json, sys
for item in json.load(sys.stdin):
    info = item.get("info") or {}
    props = info.get("props") or {}
    kind = props.get("media.class", "")
    if kind not in ("Audio/Sink", "Audio/Device"):
        continue
    keys = ("node.name", "node.nick", "device.name", "device.profile.name", "api.alsa.path", "alsa.card", "alsa.card_name",
            "api.alsa.use-ucm", "node.description", "device.description")
    print(kind, item["id"], {k: props[k] for k in keys if k in props})
    params = info.get("params") or {}
    for p in params.get("Props", []):
        print("  Props", {k: p[k] for k in ("volume", "mute", "channelVolumes", "softVolumes", "softMute") if k in p})
    for p in params.get("Profile", []):
        print("  profil", p.get("name"))
    for r in params.get("Route", []):
        print("  put", r.get("name"), r.get("direction"), r.get("available"),
              {k: (r.get("props") or {}).get(k) for k in ("channelVolumes", "softVolumes", "mute")})
    names = [p.get("name") for p in params.get("EnumProfile", [])]
    if names:
        print("  profili", names)
' 2>&1

  section "ALSA mikser"
  for i in $(awk '/^ *[0-9]+ \[/{print $1}' /proc/asound/cards); do
    echo "-- kartica $i"
    amixer -c "$i" scontents 2> /dev/null | grep -E "^Simple|Playback [0-9]|Capabilities: .*p(volume|switch)"
  done

  section "svetlina"
  backlight_values
  section "jezgro"
  cat /proc/cmdline
  lsmod | grep -E '^(video|nvidia_wmi_ec_backlight|i915|nouveau|acer_wmi|wmi) '
  root dmesg | grep -iE 'backlight|acpi.*video|nvidia.wmi|acer.wmi' | tail -n 25

  section "uređaji sa tasterima za zvuk ili svetlinu"
  python3 - << 'EOF'
import os
for name in sorted(os.listdir('/sys/class/input')):
    if not name.startswith('event'):
        continue
    base = '/sys/class/input/%s/device/' % name
    words = open(base + 'capabilities/key').read().split()
    bits = sum(int(w, 16) << (64 * i) for i, w in enumerate(reversed(words)))
    found = [c for c in (113, 114, 115, 224, 225) if bits >> c & 1]
    if found:
        print(name, open(base + 'name').read().strip(), found)
EOF
}

# posebni tasteri 20 sekundi: samo kodovi od 112 naviše (bez Super i Menu), nikad slova i brojevi
special_keys() {
  root python3 - << 'EOF'
import os, select, struct, time
names = {113: "utišaj", 114: "tiše", 115: "jače", 224: "tamnije", 225: "svetlije", 240: "nepoznat"}
devices = {}
for node in sorted(os.listdir('/dev/input')):
    if node.startswith('event'):
        fd = os.open('/dev/input/' + node, os.O_RDONLY | os.O_NONBLOCK)
        devices[fd] = '%s (%s)' % (node, open('/sys/class/input/%s/device/name' % node).read().strip())
scan, count, end = {}, 0, time.time() + 20
while time.time() < end:
    for fd in select.select(list(devices), [], [], 0.5)[0]:
        try:
            data = os.read(fd, 24 * 64)
        except OSError:
            continue
        for at in range(0, len(data) - 23, 24):
            _, _, kind, code, value = struct.unpack_from('qqHHi', data, at)
            if kind == 4 and code == 4:
                scan[fd] = value
            elif kind == 1:
                if value == 1 and code >= 112 and code not in (125, 126, 127):
                    print('%s: taster %d %s, sken kod 0x%x' % (devices[fd], code, names.get(code, ''), scan.get(fd, 0)), flush=True)
                    count += 1
                scan.pop(fd, None)
print('posebnih tastera: %d' % count)
EOF
}

diagnose() {
  result=$home/cloudandbear-dijagnoza.txt
  [ -n "${CAB_DIJAGNOZA:-}" ] && result=$CAB_DIJAGNOZA
  new=$(mktemp "$result.XXXXXX") || { echo "Ne mogu da pišem u $(dirname "$result")."; return 1; }
  echo "Dijagnoza (oko 3 minuta). Gledaj i slušaj laptop; za svetlinu i tastere treba tvoja sudo lozinka."
  root true || echo "Bez sudo lozinke deo proba neće raditi."
  started=$(date '+%Y-%m-%d %H:%M:%S')
  facts >> "$new" 2>&1

  echo
  echo "1. Zvuk"
  pause_for "Pusti na laptopu video ili muziku sa zvukom (neka stalno svira)."
  volume=$(sink_volume | awk '/^Volume:/{print $2}')
  {
    section "proba: PipeWire jačina"
    echo "pre: $(sink_volume)"
    as_user wpctl set-volume @DEFAULT_AUDIO_SINK@ 0.15 2>&1 | grep -v '^W '
    echo "posle: $(sink_volume)"
  } >> "$new"
  answer=$(yes_no "Sada je 15 %. Da li je zvuk postao mnogo tiši?")
  echo "PipeWire 15 %: tiše: $answer" >> "$new"
  [ -n "$volume" ] && as_user wpctl set-volume @DEFAULT_AUDIO_SINK@ "$volume" > /dev/null 2>&1

  card=$(as_user wpctl inspect @DEFAULT_AUDIO_SINK@ 2> /dev/null | awk -F'"' '/ alsa\.card = /{print $2; exit}')
  card=${card:-1}
  for control in Master Speaker; do
    before=$(mixer_value "$card" "$control")
    [ -n "$before" ] || continue
    amixer -c "$card" sset "$control" 15% > /dev/null 2>&1
    answer=$(yes_no "ALSA $control (kartica $card) je na 15 %. Da li je zvuk postao mnogo tiši?")
    echo "ALSA kartica $card $control 15 % (bilo $before): tiše: $answer" >> "$new"
    amixer -c "$card" sset "$control" "$before" > /dev/null 2>&1
  done

  pause_for "U desktopu klikni zvučnik u traci i pomeri klizač na oko 30 %."
  { section "proba: klizač desktopa"; echo "izlaz posle klizača: $(sink_volume)"; } >> "$new"
  echo "prozor se otvorio i procenat se menjao: $(yes_no "Da li se prozor otvorio i procenat menjao?")" >> "$new"
  echo "zvuk se menjao: $(yes_no "Da li se zvuk menjao?")" >> "$new"
  [ -n "$volume" ] && as_user wpctl set-volume @DEFAULT_AUDIO_SINK@ "$volume" > /dev/null 2>&1

  echo
  echo "2. Svetlina"
  for b in "$backlight"/*; do
    [ -e "$b/brightness" ] || continue
    before=$(cat "$b/brightness")
    max=$(cat "$b/max_brightness")
    pause_for "Proba uređaja $(basename "$b"): gledaj ekran."
    echo $((max / 10)) | root tee "$b/brightness" > /dev/null
    answer=$(yes_no "Da li se ekran jako zatamnio?")
    echo "$(basename "$b") na $((max / 10))/$max: tamnije: $answer, stvarno $(cat "$b/actual_brightness" 2> /dev/null)" >> "$new"
    echo "$max" | root tee "$b/brightness" > /dev/null
    echo "$(basename "$b") na $max: svetlije: $(yes_no "Da li se ekran posvetlio?")" >> "$new"
    echo "$before" | root tee "$b/brightness" > /dev/null
  done
  pause_for "U desktopu klikni ikonu svetline u traci (ako je ima) i pomeri klizač na oko 20 %."
  { section "proba: klizač svetline"; backlight_values; } >> "$new"
  echo "ekran se menjao od klizača: $(yes_no "Da li se ekran menjao?")" >> "$new"

  echo
  echo "3. Tasteri"
  pause_for "Posle Entera 20 sekundi pritiskaj na laptopu: jače, tiše, utišaj, tamnije, svetlije (uz Fn ako treba)."
  section "proba: posebni tasteri" >> "$new"
  special_keys 2>&1 | tee -a "$new"
  flush_input
  echo "obaveštenje na ekranu laptopa: $(yes_no "Da li se na laptopu pojavljivalo obaveštenje o zvuku ili svetlini?")" >> "$new"

  {
    section "stanje posle proba"
    sink_volume
    backlight_values
    section "dnevnik desktopa tokom dijagnoze"
    root journalctl -t CloudAndBear.Device --since "$started" --no-pager -o short | tail -n 60
  } >> "$new" 2>&1

  masked=$(mktemp "$result.XXXXXX")
  mask < "$new" > "$masked"
  rm -f "$new"
  chmod 644 "$masked"
  [ "$(id -u)" = 0 ] && chown "$user:" "$masked"
  mv -f "$masked" "$result" || { echo "Dijagnoza NIJE upisana u $result; nova je u $masked."; return 1; }
  echo
  echo "Dijagnoza je u $result"
  echo "Sa PC-a je preuzmi (PowerShell):"
  echo "  scp $user@$(hostname -I 2> /dev/null | awk '{print $1}'):$(basename "$result") D:\\cabscratch\\"
}

# ---- uživo: korak po korak, šta menjaju klizači i tasteri desktopa ----

# u kakvom okruženju desktop radi i da li se iz njega stiže do PipeWire-a (ista naredba koju zove klizač)
desktop_facts() {
  systemctl show cloudandbear-desktop -p ActiveState -p ActiveEnterTimestamp -p NRestarts
  root python3 - "$(systemctl show cloudandbear-desktop -p MainPID --value)" << 'EOF'
import subprocess, sys
pid = sys.argv[1]
if pid in ('', '0'):
    print('desktop ne radi')
    sys.exit()
environ = open('/proc/%s/environ' % pid, 'rb').read().decode(errors='replace')
env = dict(item.split('=', 1) for item in environ.split('\0') if '=' in item)
status = dict(line.split(':', 1) for line in open('/proc/%s/status' % pid))
for name in ('XDG_RUNTIME_DIR', 'DBUS_SESSION_BUS_ADDRESS', 'PIPEWIRE_REMOTE'):
    print('%s=%s' % (name, env.get(name, '(nema)')))
try:
    result = subprocess.run(['wpctl', 'get-volume', '@DEFAULT_AUDIO_SINK@'], env=env, capture_output=True, text=True, timeout=5,
                            user=int(status['Uid'].split()[0]), group=int(status['Gid'].split()[0]),
                            extra_groups=[int(group) for group in status['Groups'].split()])
    print('wpctl iz okruženja desktopa (izlaz %d): %s %s' % (result.returncode, result.stdout.strip(), result.stderr.strip()))
except Exception as error:
    print('wpctl iz okruženja desktopa: greška: %s' % error)
EOF
}

# dok se ne pritisne Enter: svaka promena jačine (PipeWire i ALSA) i svetline, svaki taster koji ne piše tekst,
# i koliko se kliktalo i pomeralo mišem ili touchpadom; ispisuje na ekran i dopisuje u belešku $new
watch_changes() {
  local code
  # kod ide kao argument, da ulaz ostane slobodan za Enter. Bez cevi ka tee: sudo (use_pty) komandi u cevi ne
  # prosleđuje ono što se kuca dok ona sama ne čita sa terminala.
  IFS= read -r -d '' code << 'EOF'
import glob, os, select, struct, subprocess, sys, threading, time, traceback
user, uid, folder = os.environ['CAB_USER'], os.environ['CAB_UID'], os.environ['CAB_BACKLIGHT']
note = open(os.environ['CAB_NOTE'], 'a')
names = {1: 'Esc', 102: 'Home', 103: 'gore', 104: 'PageUp', 105: 'levo', 106: 'desno', 107: 'End', 108: 'dole', 109: 'PageDown',
         113: 'utišaj', 114: 'tiše', 115: 'jače', 224: 'tamnije', 225: 'svetlije', 240: 'nepoznat'}
# slova, brojevi, znaci, razmak, Enter, Backspace, Tab, Shift, Ctrl, Alt i numerički deo se ne beleže
typing = set(range(2, 58)) | set(range(71, 84)) | {86, 96, 97, 98, 100}

def say(text):
    print(text, flush=True)
    note.write(text + '\n')
    note.flush()

sys.excepthook = lambda *error: say(''.join(traceback.format_exception(*error)))

def run(command):
    try:
        return subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=3).stdout.strip()
    except Exception as error:
        return 'greška: %s' % error

def state():
    as_user = ['runuser', '-u', user, '--'] if user != 'root' else []
    values = {'PipeWire': run(as_user + ['env', 'XDG_RUNTIME_DIR=/run/user/' + uid, 'wpctl', 'get-volume', '@DEFAULT_AUDIO_SINK@'])}
    for card in sorted(glob.glob('/proc/asound/card[0-9]*')):
        number = card.rsplit('card', 1)[1]
        text = run(['amixer', '-c', number, 'sget', 'Master'])
        levels = [line.split(':', 1)[1].strip() for line in text.splitlines() if 'Playback' in line and '[' in line]
        if levels:
            values['ALSA Master kartice ' + number] = levels[0]
    for device in sorted(glob.glob(folder + '/*')):
        try:
            values[os.path.basename(device)] = open(device + '/brightness').read().strip()
        except OSError:
            pass
    return values

devices = {}
for path in sorted(glob.glob('/dev/input/event*')):
    node = os.path.basename(path)
    fd = os.open(path, os.O_RDONLY | os.O_NONBLOCK)
    devices[fd] = '%s (%s)' % (node, open('/sys/class/input/%s/device/name' % node).read().strip())

start, last, scan, pointer, keys = time.time(), {}, {}, {}, 0

def show():
    for name, value in state().items():
        if last.get(name) != value:
            say('%5.1f s  %s: %s' % (time.time() - start, name, value))
            last[name] = value

# Enter čeka posebna nit koja stvarno čita sa terminala (tek tada ga sudo preda komandi)
entered = threading.Event()
def wait_for_enter():
    while os.read(0, 1) not in (b'', b'\n'):
        pass
    entered.set()

show()
threading.Thread(target=wait_for_enter, daemon=True).start()
listen, next_check, done = list(devices), time.time() + 0.5, False
while not done:
    done = entered.is_set()   # posle Entera još jedan prolaz, da se pokupi ono što je stiglo
    for fd in select.select(listen, [], [], 0.1)[0]:
        try:
            data = os.read(fd, 24 * 64)
        except OSError:
            listen.remove(fd)   # uređaj je isključen
            continue
        for at in range(0, len(data) - 23, 24):
            _, _, kind, code, value = struct.unpack_from('qqHHi', data, at)
            seen = None
            if kind == 4 and code == 4:
                scan[fd] = value
            elif kind == 1:
                # dugmad miša i touchpada (272-335) nisu tasteri: samo se broje klikovi i dodiri
                if value == 1 and code in (272, 273, 330):
                    seen = 'dodira' if code == 330 else 'klikova'
                elif value == 1 and code not in typing and not 272 <= code < 336:
                    say('%5.1f s  taster %d %s, sken kod 0x%x, %s' % (time.time() - start, code, names.get(code, ''), scan.get(fd, 0), devices[fd]))
                    keys += 1
                scan.pop(fd, None)
            elif (kind == 2 and code in (0, 1)) or (kind == 3 and code in (53, 54)):
                seen = 'pomeraja'
            if seen:
                counts = pointer.setdefault(fd, {'klikova': 0, 'dodira': 0, 'pomeraja': 0})
                counts[seen] += 1
    if done or time.time() >= next_check:
        show()
        next_check = time.time() + 0.5
for fd, counts in pointer.items():
    say('%s: %s' % (devices[fd], ', '.join('%s %d' % item for item in counts.items())))
say('zabeleženih tastera: %d' % keys)
EOF
  root env CAB_USER="$user" CAB_UID="$uid" CAB_BACKLIGHT="$backlight" CAB_NOTE="$new" python3 -c "$code"
}

# jedan korak probe: uputstvo, beleženje do Entera, pa pitanja
step() {
  local title=$1 text=$2 question
  shift 2
  printf '\n%s\n  %s\n  Kad to uradiš, ovde pritisni Enter.\n' "$title" "$text"
  section "$title" >> "$new"
  watch_changes
  flush_input
  for question; do echo "$question $(yes_no "$question")" >> "$new"; done
}

live() {
  result=${CAB_UZIVO:-$home/cloudandbear-uzivo.txt}
  new=$(mktemp "$result.XXXXXX") || { echo "Ne mogu da pišem u $(dirname "$result")."; return 1; }
  root true || { echo "Treba sudo lozinka."; return 1; }
  started=$(date '+%Y-%m-%d %H:%M:%S')
  echo "Proba u 4 koraka. Radi na laptopu, a Enter i odgovore (d/n) kucaj ovde."
  pause_for "Na laptopu otključaj desktop i pusti video ili muziku sa zvukom."
  {
    section "paketi i jezgro"
    dpkg-query -W -f='${Package} ${Version} ${db:Status-Status}\n' cloudandbear-desktop alsa-ucm-conf libavcodec61
    cat /proc/cmdline
    backlight_values
    section "desktop"
    desktop_facts
  } >> "$new" 2>&1
  step "1. Klizač jačine" "Klikni zvučnik u traci i povuci klizač jačine na oko 30 %, pa na 80 %." \
    "Da li se procenat pored klizača menjao?" "Da li se zvuk menjao?"
  step "2. Klizač svetline" "U istom prozoru povuci klizač svetline na oko 20 %, pa na 100 %." \
    "Da li se procenat pored klizača menjao?" "Da li se svetlina ekrana menjala?"
  step "3. Tasteri za jačinu" "Zatvori prozor. Uz Fn pritisni nekoliko puta taster za tiše, pa za jače (ikonice zvučnika)." \
    "Da li se zvuk menjao?" "Da li se na laptopu pojavilo obaveštenje?"
  step "4. Tasteri za svetlinu" "Uz Fn pritisni nekoliko puta taster za tamnije, pa za svetlije (ikonice sunca)." \
    "Da li se svetlina ekrana menjala?" "Da li se na laptopu pojavilo obaveštenje?"
  {
    section "stanje posle proba"
    sink_volume
    backlight_values
    section "dnevnik desktopa tokom probe"
    root journalctl -t CloudAndBear.Device --since "$started" --no-pager -o short | tail -n 40
  } >> "$new" 2>&1
  masked=$(mktemp "$result.XXXXXX")
  mask < "$new" > "$masked"
  rm -f "$new"
  chmod 644 "$masked"
  [ "$(id -u)" = 0 ] && chown "$user:" "$masked"
  mv -f "$masked" "$result" || { echo "Beleška NIJE upisana u $result; nova je u $masked."; return 1; }
  echo
  echo "Beleška je u $result"
  echo "Sa PC-a je preuzmi (PowerShell):"
  echo "  scp $user@$(hostname -I 2> /dev/null | awk '{print $1}'):$(basename "$result") D:\\cabscratch\\"
}

# proba za laptope kojima ekran ne reaguje na svetlinu (na primer nvidia_wmi_ec_backlight uz Intel grafiku)
backlight_kernel() {
  file=${CAB_GRUB:-/etc/default/grub.d/cab-svetlina.cfg}
  if [ "$1" = kraj ]; then
    root rm -f "$file" || return 1
    echo "Parametar jezgra je uklonjen."
  else
    root mkdir -p "$(dirname "$file")" || return 1
    printf '%s\n' '# proba svetline; uklanja se sa: bash laptop-report.sh svetlina-jezgro kraj' \
      'GRUB_CMDLINE_LINUX_DEFAULT="$GRUB_CMDLINE_LINUX_DEFAULT acpi_backlight=native"' | root tee "$file" > /dev/null || return 1
    echo "Dodat je parametar jezgra acpi_backlight=native."
  fi
  root update-grub || { echo "update-grub nije uspeo."; return 1; }
  echo "Važi posle restarta: sudo reboot"
}

# merenje broja slika u sekundi koje spoljni programi dobijaju prikazano (poruke u dnevniku desktopa)
timing() {
  if [ "$1" = kraj ]; then
    root rm -f "$dropin" || return 1
    echo "Merenje je isključeno."
  else
    root mkdir -p "$(dirname "$dropin")" || return 1
    printf '[Service]\nEnvironment=CLOUDANDBEAR_WAYLAND_TIMING=1 CLOUDANDBEAR_MONITOR_TIMING=1\n' | root tee "$dropin" > /dev/null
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
  dijagnoza) diagnose ;;
  uzivo) live ;;
  svetlina-jezgro) backlight_kernel "${2:-}" ;;
  *)
    sed -n '2,15s/^# \{0,1\}//p' "$0"
    exit 2
    ;;
esac
