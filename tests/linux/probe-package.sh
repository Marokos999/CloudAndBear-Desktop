#!/bin/bash
# Proba skripti paketa cloudandbear-desktop (postinst, prerm, postrm) u izolovanom okruženju: privatni mount prostor sa
# praznim /etc i /run, a systemctl i systemd-sysusers su beležnici koji samo upisuju šta su dobili. Ne dira sistem.
# Proverava nadogradnju sa ranijeg GUI-ja (cloudandbear-gui), ručno postavljanje (install.sh), prvu instalaciju i nadogradnju.
#
# Priprema: dotnet publish src/CloudAndBear.Device -c Release -r linux-x64 --self-contained -o publish
#           (u WSL-u ili na Linuxu) bash package/build-deb.sh
# Pokretanje kao root (WSL ili VM), iz korena repozitorijuma:
#   sudo bash tests/linux/probe-package.sh [paket.deb]      # bez argumenta: najnoviji u package/out
set -u

[ "$(id -u)" = 0 ] || { echo "pokreni kao root"; exit 1; }
command -v unshare > /dev/null || { echo "treba unshare (paket util-linux)"; exit 1; }
command -v dpkg-deb > /dev/null || { echo "treba dpkg-deb"; exit 1; }

here=$(cd "$(dirname "$0")" && pwd)
deb=${1:-$(ls -t "$here"/../../package/out/*.deb 2> /dev/null | head -1)}
[ -f "$deb" ] || { echo "nema paketa (prvo package/build-deb.sh)"; exit 1; }

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
dpkg-deb -e "$deb" "$work/ctl"

cat > "$work/inner.sh" << 'INNER'
#!/bin/bash
work=$1
export LOG=$work/log
mount -t tmpfs tmpfs /etc
mount -t tmpfs tmpfs /run
mount -t tmpfs tmpfs /var/lib 2> /dev/null || true

mkdir -p "$work/bin"
cat > "$work/bin/systemctl" << 'EOF'
#!/bin/sh
echo "systemctl $*" >> "$LOG"
if [ "$1" = is-active ]; then [ "${STUB_ACTIVE:-0}" = 1 ]; fi
EOF
cat > "$work/bin/systemd-sysusers" << 'EOF'
#!/bin/sh
echo "sysusers $*" >> "$LOG"
EOF
cat > "$work/bin/alsactl" << 'EOF'
#!/bin/sh
echo "alsactl $*" >> "$LOG"
exit 99
EOF
chmod 755 "$work/bin/systemctl" "$work/bin/systemd-sysusers" "$work/bin/alsactl"
export PATH="$work/bin:$PATH"

fail=0
check() { # opis, uslov (0 = ispunjen)
  if [ "$2" = 0 ]; then echo "OK    $1"; else echo "FAIL  $1"; fail=$((fail + 1)); fi
}
logged() { grep -q -- "$1" "$LOG"; }

reset_env() {
  : > "$LOG"
  rm -rf /etc/systemd /etc/polkit-1 /etc/pam.d /run/systemd /var/lib/cloudandbear /var/lib/alsa
  mkdir -p /etc/systemd/system/multi-user.target.wants /etc/polkit-1/rules.d /run/systemd/system
}
run_postinst() { STUB_ACTIVE=${STUB_ACTIVE:-0} sh "$work/ctl/postinst" configure "$@"; }

echo "== prva instalacija"
reset_env
run_postinst
logged "sysusers /usr/lib/sysusers.d/cloudandbear.conf"; check "nalog se pravi preko sysusers" $?
logged "systemctl enable cloudandbear-desktop.service"; check "servis se uključuje" $?
logged "systemctl start cloudandbear-desktop.service"; check "servis se pokreće" $?

echo "== nadogradnja sa ranijeg GUI-ja (cloudandbear-gui uključen, polkit pravilo u /etc)"
reset_env
ln -s /usr/lib/systemd/system/cloudandbear-gui.service /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service
echo "// staro" > /etc/polkit-1/rules.d/49-cloudandbear-gui.rules
mkdir -p /etc/pam.d && echo "auth required pam_permit.so" > /etc/pam.d/cloudandbear-gui
run_postinst 0.1.0+202611151200
logged "systemctl stop cloudandbear-gui.service"; check "raniji GUI se zaustavlja" $?
[ ! -e /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service ] && [ ! -L /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service ]; check "veza ranijeg GUI-ja se briše" $?
[ ! -e /etc/polkit-1/rules.d/49-cloudandbear-gui.rules ]; check "staro polkit pravilo se briše" $?
[ ! -e /etc/pam.d/cloudandbear-gui ]; check "ostatak PAM fajla ranijeg GUI-ja (conffile) se briše" $?
logged "systemctl enable cloudandbear-desktop.service"; check "novi servis se uključuje (prenos uključenosti)" $?
logged "systemctl start cloudandbear-desktop.service"; check "novi servis se pokreće" $?

echo "== nadogradnja ranijeg GUI-ja koji nije bio uključen"
reset_env
run_postinst 0.1.0+202611151200
logged "systemctl enable cloudandbear-desktop.service"; r=$?; [ $r = 0 ] && r=1 || r=0
check "novi servis se ne uključuje sam" $r
logged "systemctl start cloudandbear-desktop.service"; r=$?; [ $r = 0 ] && r=1 || r=0
check "novi servis se ne pokreće sam" $r

echo "== ručno postavljen desktop (install.sh: servis i pravilo u /etc)"
reset_env
echo "[Unit]" > /etc/systemd/system/cloudandbear-desktop.service
ln -s /etc/systemd/system/cloudandbear-desktop.service /etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service
echo "// staro" > /etc/polkit-1/rules.d/49-cloudandbear-desktop.rules
run_postinst 0.2.0+202611210000
[ ! -e /etc/systemd/system/cloudandbear-desktop.service ] && [ ! -L /etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service ]; check "ručne kopije servisa se brišu" $?
[ ! -e /etc/polkit-1/rules.d/49-cloudandbear-desktop.rules ]; check "ručno pravilo se briše" $?
logged "systemctl enable cloudandbear-desktop.service"; check "servis se uključuje paketnom jedinicom" $?
logged "systemctl start cloudandbear-desktop.service"; check "servis se ponovo pokreće" $?

echo "== nadogradnja paketa, servis ne radi"
reset_env
STUB_ACTIVE=0 run_postinst 0.2.0+202611210000
logged "systemctl start cloudandbear-desktop.service"; r=$?; [ $r = 0 ] && r=1 || r=0
check "isključen servis ostaje isključen" $r
logged "systemctl enable cloudandbear-desktop.service"; r=$?; [ $r = 0 ] && r=1 || r=0
check "nadogradnja ne uključuje servis koji je neko isključio" $r

echo "== nadogradnja paketa, servis radi"
reset_env
STUB_ACTIVE=1 run_postinst 0.2.0+202611210000
logged "systemctl start cloudandbear-desktop.service"; check "aktivan servis se ponovo pokreće" $?
logged "systemctl stop cloudandbear-desktop.service"; check "ponovno pokretanje ide preko stop pa start" $?

echo "== uklanjanje i purge"
reset_env
sh "$work/ctl/prerm" remove
logged "systemctl stop cloudandbear-desktop.service"; check "prerm zaustavlja servis" $?
logged "systemctl disable cloudandbear-desktop.service"; check "prerm isključuje servis" $?
: > "$LOG"
sh "$work/ctl/prerm" upgrade
[ ! -s "$LOG" ]; check "prerm pri nadogradnji ne dira servis" $?
mkdir -p /var/lib/cloudandbear && echo x > /var/lib/cloudandbear/settings.json
sh "$work/ctl/postrm" remove
[ -f /var/lib/cloudandbear/settings.json ]; check "remove čuva stanje aplikacije" $?
sh "$work/ctl/postrm" purge
[ ! -e /var/lib/cloudandbear ]; check "purge briše stanje aplikacije" $?

echo "== zvučni nivoi (alsactl init)"
reset_env
run_postinst
logged "alsactl init"; check "prva instalacija bez sačuvanog stanja podešava nivoe" $?
reset_env
run_postinst 0.2.0+202611271914
logged "alsactl init"; check "nadogradnja sa verzije bez zvuka podešava nivoe" $?
reset_env
run_postinst 0.2.0+202611280000
logged "alsactl init"; r=$?; [ $r = 0 ] && r=1 || r=0
check "nadogradnja nove verzije ne dira nivoe" $r
reset_env
mkdir -p /var/lib/alsa && echo state > /var/lib/alsa/asound.state
run_postinst
logged "alsactl init"; r=$?; [ $r = 0 ] && r=1 || r=0
check "sačuvano stanje se ne dira" $r

[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
INNER

unshare -m bash "$work/inner.sh" "$work"
exit $?
