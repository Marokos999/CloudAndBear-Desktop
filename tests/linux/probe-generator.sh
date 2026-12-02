#!/bin/sh
# Proverava generator koji bira nalog desktopa (deploy/cloudandbear-desktop-generator) na izmišljenom /etc-u, a napravljeni
# dodatak servisu i sa systemd-analyze. Ne dira sistem; ne treba root:  sh tests/linux/probe-generator.sh
set -u
repo=$(cd "$(dirname "$0")/../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
sed 's/\r$//' "$repo/deploy/cloudandbear-desktop-generator" > "$tmp/gen"
sed 's/\r$//' "$repo/deploy/cloudandbear-desktop.service" > "$tmp/cloudandbear-desktop.service"
fail=0
check() { if [ "$2" = 0 ]; then echo "OK    $1"; else echo "FAIL  $1"; fail=$((fail + 1)); fi; }

setup() { # članovi grupe sudo
  rm -rf "$tmp/etc" "$tmp/out"
  mkdir -p "$tmp/etc/cloudandbear" "$tmp/out"
  printf 'root:x:0:\nsudo:x:27:%s\nvideo:x:44:\ninput:x:996:\nrender:x:992:\naudio:x:29:\nnetdev:x:101:\nmarko:x:1001:\n' "$1" > "$tmp/etc/group"
  printf '%s\n' 'BOOT_IMAGE=/vmlinuz-6.12 root=UUID=1234 ro quiet' > "$tmp/cmdline"
  printf '%s\n' 'root:x:0:0::/root:/bin/bash' 'stari:x:999:999::/srv:/bin/bash' 'zatvoren:x:1000:1000::/home/zatvoren:/usr/sbin/nologin' \
    'ana:x:1002:1002::/home/ana:/bin/bash' 'marko:x:1001:1001:Marko,,,:/home/marko:/bin/bash' 'cloudandbear:x:987:987::/var/lib/cloudandbear:/usr/sbin/nologin' > "$tmp/etc/passwd"
}
run() { CAB_ETC="$tmp/etc" CAB_CMDLINE="$tmp/cmdline" sh "$tmp/gen" "$tmp/out" "$tmp/out" "$tmp/out" 2> "$tmp/err"; code=$?; conf=$(cat "$tmp/out/cloudandbear-desktop.service.d/10-user.conf" 2> /dev/null); }
user() { printf '%s\n' "$conf" | sed -n 's/^User=//p'; }

setup 'ana,stari,zatvoren,marko'; run
[ $code = 0 ] && [ "$(user)" = marko ]; check "prvi običan korisnik iz grupe sudo (po uid-u)" $?
printf '%s\n' "$conf" | grep -qx 'Group=marko'; check "primarna grupa korisnika" $?
printf '%s\n' "$conf" | grep -qx 'SupplementaryGroups= video input render audio netdev'; check "samo postojeće dodatne grupe (docker i bluetooth ovde ne postoje)" $?
printf '%s\n' "$conf" | grep -qx 'Environment="HOME=/home/marko"' && printf '%s\n' "$conf" | grep -qx 'StateDirectory='; check "kućni folder, bez StateDirectory-ja" $?
printf '%s\n' "$conf" | grep -qx 'Environment="MALLOC_ARENA_MAX=2"' && grep -qx 'Environment=MALLOC_ARENA_MAX=2' "$tmp/cloudandbear-desktop.service"
check "ograničenje memorije važi i kao korisnik i kao sistemski nalog" $?

# docker je praktično root: servis ga ne daje sam (članstvo korisnika systemd ionako uzima iz /etc/group), osim na živom sistemu
setup 'marko'; echo 'docker:x:998:' >> "$tmp/etc/group"; run
printf '%s\n' "$conf" | grep -qx 'SupplementaryGroups= video input render audio netdev'; check "docker se ne daje servisu ni kad grupa postoji" $?
printf '%s\n' 'BOOT_IMAGE=/live/vmlinuz boot=live components quiet' > "$tmp/cmdline"; run
printf '%s\n' "$conf" | grep -qx 'SupplementaryGroups= video input render audio netdev docker'; check "živi sistem (boot=live): docker se daje, korisnik live je ionako root" $?
printf '%s\n' 'BOOT_IMAGE=/vmlinuz root=UUID=1 ro nijeboot=livex quiet' > "$tmp/cmdline"; run
printf '%s\n' "$conf" | grep -qx 'SupplementaryGroups= video input render audio netdev'; check "boot=live u tuđoj reči se ne računa" $?
setup 'marko'; printf '%s\n' 'boot=live' > "$tmp/cmdline"; run
printf '%s\n' "$conf" | grep -qx 'SupplementaryGroups= video input render audio netdev'; check "živi sistem bez grupe docker: ništa se ne dodaje" $?

if command -v systemd-analyze > /dev/null 2>&1; then
  mkdir -p "$tmp/unit/cloudandbear-desktop.service.d"
  cp "$tmp/cloudandbear-desktop.service" "$tmp/unit/"
  cp "$tmp/out/cloudandbear-desktop.service.d/10-user.conf" "$tmp/unit/cloudandbear-desktop.service.d/"
  out=$(SYSTEMD_UNIT_PATH="$tmp/unit:" systemd-analyze verify --man=no cloudandbear-desktop.service 2>&1 | grep -i 'cloudandbear' | grep -viE 'not executable|No such file|Command .* is not')
  [ -z "$out" ]; check "systemd-analyze: dodatak je ispravan" $?
  [ -z "$out" ] || echo "$out" | head -5
fi

setup ''; run; [ $code = 0 ] && [ -z "$conf" ]; check "prazna grupa sudo: ostaje sistemski nalog" $?
setup 'stari,zatvoren'; run; [ -z "$conf" ]; check "sistemski nalozi i nalozi bez prijave se ne biraju" $?
setup 'marko'; echo 'ana' > "$tmp/etc/cloudandbear/desktop-user"; run; [ "$(user)" = ana ]; check "zadat korisnik u desktop-user ima prednost" $?
setup 'marko'; printf '# komentar\ncloudandbear\n' > "$tmp/etc/cloudandbear/desktop-user"; run; [ $code = 0 ] && [ -z "$conf" ]; check "desktop-user 'cloudandbear': sistemski nalog" $?
for bad in 'nema' 'root' 'a;rm' '-x'; do
  setup 'marko'; printf '%s\n' "$bad" > "$tmp/etc/cloudandbear/desktop-user"; run; [ $code = 0 ] && [ -z "$conf" ]; check "desktop-user '$bad' se ne primenjuje" $?
done

[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
