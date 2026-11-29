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
  *.deb)
    if grep -q uklanja "\$3"; then echo "Remv cloudandbear-desktop [1]"
    elif grep -q nedostaje "\$3"; then echo "E: Unable to correct problems" >&2; exit 100
    else echo "Inst iz-fajla (1)"; fi ;;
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
cat > "$tmp/dpkg-deb" << 'EOF'
#!/bin/sh
# "paket": prvi red fajla je paket=IME
sed -n '1s/^paket=//p' "$2" | grep . || exit 2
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
chmod 755 "$tmp" "$tmp"/apt-get "$tmp"/apt-cache "$tmp"/dpkg-query "$tmp"/dpkg-deb "$tmp"/systemctl "$tmp"/systemd-run "$helper"

# lažni programi preko pravih, samo u ovom prostoru montiranja; bez toga se provera ne pokreće
for p in apt-get apt-cache dpkg-query dpkg-deb systemctl systemd-run; do
  mount --bind "$tmp/$p" "$(readlink -f "/usr/bin/$p")" || { echo "nije uspelo montiranje za $p"; exit 1; }
done
mount -t tmpfs tmpfs /var/log || { echo "nije uspelo montiranje /var/log"; exit 1; }
mount -t tmpfs -o mode=755 tmpfs /var/cache || { echo "nije uspelo montiranje /var/cache"; exit 1; }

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
rm -f "$tmp/status"

# instalacioni fajlovi: čita ih korisnik koji ih bira (ovde nobody), instalira se kopija
copy=/var/cache/cloudandbear/instalacija.deb
deb() { printf 'paket=%s\n%s\n' "$2" "${3:-}" > "$tmp/$1"; chmod 644 "$tmp/$1"; }
export PKEXEC_UID=65534
deb program.deb code
run install-file "$tmp/program.deb"
[ $code = 0 ] && grep -q "apt-get -y .*install $copy\$" <<< "$calls" && cmp -s "$tmp/program.deb" "$copy" && [ "$(stat -c %U:%a "$copy")" = root:644 ]
check "install-file instalira kopiju koju menja samo root" $?
deb tajni.deb tajna; chmod 600 "$tmp/tajni.deb"
run install-file "$tmp/tajni.deb"; [ $code = 2 ] && refused && [ ! -s "$copy" ]; check "install-file ne čita fajl koji korisnik ne sme" $?
ln -s "$tmp/tajni.deb" "$tmp/veza.deb"
run install-file "$tmp/veza.deb"; [ $code = 2 ] && refused && ! grep -qs tajna "$copy"; check "install-file ne prati vezu ka tuđem fajlu" $?
printf 'nije paket\n' > "$tmp/smece.deb"; chmod 644 "$tmp/smece.deb"
for bad in program.deb "$tmp/nema.deb" "$tmp/program" "$tmp/smece.deb" -y; do
  run install-file "$bad"; [ $code = 2 ] && refused; check "install-file odbija '${bad#"$tmp"/}'" $?
done
for name in -oAPT::x=1 'Zli Paket' 'a;reboot'; do
  deb ime.deb "$name"; run install-file "$tmp/ime.deb"; [ $code = 2 ] && refused; check "install-file odbija paket po imenu '$name'" $?
done
deb sistem.deb sudo; run install-file "$tmp/sistem.deb"; [ $code = 4 ] && refused; check "install-file ne zamenjuje paket sistema" $?
deb desktop.deb cloudandbear-desktop; run install-file "$tmp/desktop.deb"; [ $code = 0 ] && ran; check "install-file nadograđuje desktop" $?
deb zli.deb zli uklanja; run install-file "$tmp/zli.deb"; [ $code = 4 ] && refused && grep -q cloudandbear-desktop <<< "$out"; check "install-file ne uklanja desktop" $?
deb fali.deb fali nedostaje; run install-file "$tmp/fali.deb"; [ $code = 4 ] && refused; check "install-file staje kad proba ne uspe" $?
run install-file "$tmp/program.deb"; touch "$tmp/busy"; deb drugi.deb drugi
run install-file "$tmp/drugi.deb"; [ $code = 3 ] && refused && cmp -s "$tmp/program.deb" "$copy"; check "druga radnja u toku: kopija ostaje netaknuta" $?
rm -f "$tmp/busy"
unset PKEXEC_UID
run install-file "$tmp/tajni.deb"; [ $code = 0 ] && ran; check "bez pkexec-a (root) čita se kao root" $?
run install-file; [ $code = 2 ] && refused; check "install-file bez fajla" $?

[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
