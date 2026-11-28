#!/bin/bash
# Proverava pomoćnu skriptu apt-run (šta pušta, a šta odbija) bez ikakve izmene sistema: u zasebnom prostoru montiranja
# apt-get, apt-cache, dpkg-query, systemctl i systemd-run se zamenjuju lažnim, a /var/log je privremen.
#   sudo bash tests/linux/probe-apt-run.sh        # kao root, iz korena repozitorijuma (WSL ili VM)
set -u
[ "$(id -u)" = 0 ] || { echo "pokreni kao root"; exit 1; }
if [ "${CAB_PROBE_NS:-}" != 1 ]; then
  exec env CAB_PROBE_NS=1 unshare --mount --propagation private bash "$0" "$@"
fi

repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d)
helper=$tmp/apt-run
sed 's/\r$//' "$repo/deploy/cloudandbear-apt-run" > "$helper"
export_calls=$tmp/calls

cat > "$tmp/apt-get" << EOF
#!/bin/sh
echo "apt-get \$*" >> $export_calls
[ "\$1" = -s ] || exit 0
case \$3 in
  sl) echo "Remv sl [1]" ;;
  mc) printf 'Remv mc [1]\nRemv cloudandbear-desktop [1]\n' ;;
  bitan) echo "E: Removing essential packages is not allowed" >&2; exit 100 ;;
  *) echo "Inst \$3 (1)" ;;
esac
EOF
cat > "$tmp/apt-cache" << 'EOF'
#!/bin/sh
case $2 in sl | mc | g++) printf '%s:\n  Installed: (none)\n  Candidate: 1.0\n' "$2" ;; prazan) printf 'prazan:\n  Candidate: (none)\n' ;; esac
EOF
cat > "$tmp/dpkg-query" << 'EOF'
#!/bin/sh
for p; do :; done
case $p in sl | mc | bitan | systemd | cloudandbear-desktop) printf 'installed' ;; *) exit 1 ;; esac
EOF
cat > "$tmp/systemctl" << EOF
#!/bin/sh
[ -f $tmp/busy ]
EOF
cat > "$tmp/systemd-run" << EOF
#!/bin/sh
echo "systemd-run \$*" >> $export_calls
exit \$(cat $tmp/status 2> /dev/null || echo 0)
EOF
chmod 755 "$tmp"/apt-get "$tmp"/apt-cache "$tmp"/dpkg-query "$tmp"/systemctl "$tmp"/systemd-run "$helper"

# lažni programi preko pravih, samo u ovom prostoru montiranja; bez toga se provera ne pokreće
for p in apt-get apt-cache dpkg-query systemctl systemd-run; do
  mount --bind "$tmp/$p" "$(readlink -f "/usr/bin/$p")" || { echo "nije uspelo montiranje za $p"; exit 1; }
done
mount -t tmpfs tmpfs /var/log || { echo "nije uspelo montiranje /var/log"; exit 1; }

fail=0
check() { if [ "$2" = 0 ]; then echo "OK    $1"; else echo "FAIL  $1"; fail=$((fail + 1)); fi; }
run() { rm -f "$export_calls"; out=$("$helper" "$@" 2>&1); code=$?; calls=$(cat "$export_calls" 2> /dev/null); }
ran() { grep -q '^systemd-run ' <<< "$calls"; }
refused() { [ "$code" != 0 ] && ! ran; }

run update; [ $code = 0 ] && grep -q 'systemd-run .*--unit=cloudandbear-apt .*apt-get update$' <<< "$calls"; check "update ide u zasebnu jedinicu" $?
run upgrade; grep -q 'apt-get -y .*--force-confold upgrade --with-new-pkgs$' <<< "$calls"; check "upgrade bez pitanja o konfiguraciji, sa novim paketima" $?
grep -q 'DEBIAN_FRONTEND=noninteractive' <<< "$calls"; check "bez interaktivnih pitanja" $?
run install g++; [ $code = 0 ] && grep -q ' install g++$' <<< "$calls"; check "install paketa sa + u imenu" $?
run remove sl; [ $code = 0 ] && grep -q ' remove sl$' <<< "$calls"; check "remove običnog paketa" $?
for bad in "" -y 'sl;reboot' '../x' 'a b' 'sl-' 'sl+' nepostoji prazan 'Sl'; do
  run install "$bad"; refused; check "install odbija '$bad'" $?
done
run remove nepostoji; refused; check "remove odbija paket koji nije instaliran" $?
run remove systemd; [ $code = 4 ] && refused; check "remove odbija paket sistema" $?
run remove cloudandbear-desktop; [ $code = 4 ] && refused; check "remove odbija desktop" $?
run remove mc; [ $code = 4 ] && refused && grep -q 'cloudandbear-desktop' <<< "$out"; check "remove odbija paket uz koji bi otišao desktop" $?
run remove bitan; [ $code = 4 ] && refused; check "remove staje kad ni proba ne uspe" $?
for args in "" "update x" "upgrade x" "dist-upgrade" "install" "install sl mc" "purge sl"; do
  # shellcheck disable=SC2086
  run $args; [ $code = 2 ] && refused; check "nepoznata upotreba '$args'" $?
done
touch "$tmp/busy"; run upgrade; [ $code = 3 ] && refused; check "druga radnja u toku: odbija" $?
rm -f "$tmp/busy"
echo 100 > "$tmp/status"; run upgrade; [ $code = 100 ] && grep -q 'Nije uspelo' <<< "$out"; check "greška apt-a se prenosi" $?
[ "$(stat -c %a /var/log/cloudandbear-apt.log)" = 644 ]; check "ispis je u /var/log, čitljiv" $?

[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
