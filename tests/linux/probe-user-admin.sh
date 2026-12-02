#!/bin/sh
# Proverava pomoćnu skriptu user-admin: šta odbija, pa pravi probni nalog (lozinka sa standardnog ulaza) i uklanja ga.
#   sudo bash tests/linux/probe-user-admin.sh      # kao root, iz korena repozitorijuma (WSL ili VM)
# Menja /etc/passwd i /etc/group (probni nalozi cabprobauser i cabprobauser2), pa ih na kraju briše.
set -u
repo=$(cd "$(dirname "$0")/../.." && pwd)
[ "$(id -u)" = 0 ] || { echo "mora kao root (sudo)"; exit 1; }
helper=$(mktemp)
sed 's/\r$//' "$repo/deploy/cloudandbear-user-admin" > "$helper"
chmod 755 "$helper"
name=cabprobauser
accounts() {
    userdel -r "$name" 2> /dev/null || true
    userdel -r "${name}2" 2> /dev/null || true
}
# grupa docker za probu: ako je računar nema, pravi se privremena i briše na kraju
made_group=0
if ! getent group docker > /dev/null; then
    groupadd docker && made_group=1
fi
trap 'accounts; [ "$made_group" = 0 ] || groupdel docker 2> /dev/null; rm -f "$helper"' EXIT
accounts
failed=0
check() { if [ "$2" = 0 ]; then echo "OK    $1"; else echo "FAIL  $1"; failed=1; fi; }
code() { "$@" > /dev/null 2>&1 < /dev/null; echo $?; }

for bad in Veliko 1abc 'a b' 'a;b' -x 'ime.sa.tackom' 'čćž'; do
    [ "$(code "$helper" add "$bad" user)" = 2 ]; check "odbija ime '$bad'" $?
done
long=$(printf 'a%.0s' $(seq 1 32))
[ "$(code "$helper" add "$long" user)" = 2 ]; check "odbija ime od 32 znaka" $?
[ "$(code "$helper" add root user)" = 3 ]; check "odbija ime koje već postoji (root)" $?
[ "$(code "$helper" add "$name" tajni)" = 2 ]; check "odbija nepoznatu vrstu naloga" $?
[ "$(code "$helper" ssh)" = 2 ] && [ "$(code "$helper" nesto)" = 2 ]; check "odbija nepotpunu i nepoznatu naredbu" $?
[ "$(code "$helper" ssh kad)" = 2 ] || [ "$(code "$helper" ssh kad)" = 3 ]; check "odbija nepoznatu radnju za SSH" $?

printf 'ab\n' | "$helper" add "${name}2" user > /dev/null 2>&1
[ "$?" = 4 ]; check "odbija prekratku lozinku" $?

printf 'probnalozinka\n' | "$helper" add "$name" admin > /dev/null 2>&1
[ "$?" = 0 ] && getent passwd "$name" > /dev/null; check "pravi nalog (lozinka sa standardnog ulaza)" $?
[ -d "/home/$name" ]; check "nalog ima home folder" $?
id -nG "$name" | tr ' ' '\n' | grep -qx sudo; check "administrator je u grupi sudo" $?
[ "$(passwd -S "$name" | awk '{print $2}')" = P ]; check "nalog ima lozinku" $?
[ "$(code "$helper" add "$name" user)" = 3 ]; check "isti nalog se ne pravi dvaput" $?

# docker: grupa se ne daje sama, samo na izričit zahtev za običan nalog
in_docker() { id -nG "$1" | tr ' ' '\n' | grep -qx docker; }
! in_docker "$name"; check "novi nalog nije u grupi docker" $?
[ "$(code "$helper" docker "$name")" = 2 ] && [ "$(code "$helper" docker)" = 2 ] && [ "$(code "$helper" docker "$name" mozda)" = 2 ]; check "docker odbija nepotpunu naredbu i nepoznatu radnju" $?
for bad in Veliko 'a;b' -x 'čćž' 'a b'; do
    [ "$(code "$helper" docker "$bad" on)" = 2 ]; check "docker odbija ime '$bad'" $?
done
[ "$(code "$helper" docker nepostojeci on)" = 3 ]; check "docker odbija nalog koji ne postoji" $?
[ "$(code "$helper" docker root on)" = 3 ] && ! in_docker root; check "docker ne dira root (ni sistemske naloge)" $?
[ "$(code "$helper" docker "$name" on)" = 0 ] && in_docker "$name"; check "docker on: nalog ulazi u grupu docker" $?
[ "$(code "$helper" docker "$name" on)" = 0 ] && in_docker "$name"; check "docker on se ponavlja bez greške" $?
[ "$(code "$helper" docker "$name" off)" = 0 ] && ! in_docker "$name"; check "docker off: nalog izlazi iz grupe" $?
[ "$(code "$helper" docker "$name" off)" = 0 ] && ! in_docker "$name"; check "docker off se ponavlja bez greške" $?
"$helper" docker "$name" on 2> /dev/null < /dev/null | grep -q "Važi od sledeće prijave"; check "poruka kaže da važi od sledeće prijave" $?
"$helper" docker "$name" off > /dev/null 2>&1 < /dev/null

if systemctl cat ssh.service > /dev/null 2>&1; then
    echo "      (SSH server postoji: uključivanje i isključivanje se ne probaju da ne menjaju sistem)"
else
    [ "$(code "$helper" ssh on)" = 3 ]; check "bez SSH servera 'ssh on' javlja da nije instaliran" $?
fi

[ "$failed" = 0 ] && echo "SVE U REDU" || { echo "GRESAKA"; exit 1; }
