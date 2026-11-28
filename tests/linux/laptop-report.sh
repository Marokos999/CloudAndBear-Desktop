#!/bin/bash
# Izveštaj sa pravog računara za proveru desktopa:   sudo bash laptop-report.sh [izlazni fajl]
# Samo čita stanje. Imena veza i Wi-Fi mreža i lozinke se ne upisuju, a MAC adrese se prekrivaju.
export LC_ALL=C
out=${1:-cloudandbear-izvestaj.txt}

section() { echo; echo "== $*"; }

report() {
  section "sistem"
  grep '^PRETTY_NAME=' /etc/os-release
  uname -r
  cat /sys/class/dmi/id/product_name 2> /dev/null

  section "paket i servis"
  dpkg-query -W -f='${Package} ${Version} ${db:Status-Status}\n' cloudandbear-desktop alsa-utils network-manager firmware-sof-signed
  echo "servis: $(systemctl is-enabled cloudandbear-desktop) / $(systemctl is-active cloudandbear-desktop)"
  id cloudandbear

  section "ekran (priključci i drajveri)"
  for c in /sys/class/drm/card*-*; do echo "$(basename "$c") $(cat "$c/status")"; done
  for c in /sys/class/drm/card[0-9]; do echo "$(basename "$c") $(basename "$(readlink -f "$c/device/driver")")"; done

  section "ulazni uređaji"
  grep '^N: Name=' /proc/bus/input/devices

  section "zvuk"
  cat /proc/asound/cards
  for i in $(awk '/^ *[0-9]+ \[/{print $1}' /proc/asound/cards); do
    echo "-- kartica $i"
    amixer -c "$i" scontrols
    for control in Master Speaker Headphone; do amixer -c "$i" -M sget "$control" 2> /dev/null; done
  done
  ls -l /var/lib/alsa/asound.state

  section "mreža (bez imena veza)"
  nmcli -t -f DEVICE,TYPE,STATE device
  echo "-- adapteri koje vodi /etc/network/interfaces:"
  grep -hE '^[[:space:]]*(auto|allow-hotplug|iface)[[:space:]]' /etc/network/interfaces /etc/network/interfaces.d/* 2> /dev/null

  section "napajanje"
  for p in /sys/class/power_supply/*; do
    echo "$(basename "$p") $(cat "$p/status" "$p/online" "$p/capacity" 2> /dev/null | tr '\n' ' ')"
  done

  section "procesor koji troši desktop (10 s)"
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

  section "dnevnik servisa (od pokretanja računara)"
  journalctl -b -u cloudandbear-desktop --no-pager | tail -n 150

  section "upozorenja jezgra"
  journalctl -b -k -p warning --no-pager | tail -n 60
}

report 2>&1 | sed -E 's/([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}/XX:XX:XX:XX:XX:XX/g' > "$out"
chmod 644 "$out"
echo "Izveštaj je u $out"
