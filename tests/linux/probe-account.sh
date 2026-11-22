#!/bin/bash
# Proba PAM provere lozinke i postavljanja lozinke naloga (PamAuthService, LinuxAccountService, deploy/cloudandbear-set-password)
# na PRAVOM Linuxu. Ne zahteva polkit: umesto pkexec koristi lazni koji samo postavlja PKEXEC_UID. Sam pkexec i polkit
# pravilo se ovde ne proveravaju (to se proverava na uredjaju).
#
# Priprema (na Windowsu), program za linux-x64:
#   dotnet publish tests/CloudAndBear.Probe.Linux -r linux-x64 --self-contained -c Release -o publish-probe
# Pokretanje kao root (WSL ili VM), iz korena repozitorijuma:
#   sudo bash tests/linux/probe-account.sh publish-probe
#
# Pravi privremeni nalog "cloudandbear" ako ne postoji i brise ga na kraju (postojeci nalog se ne dira).
set -u

[ "$(id -u)" = 0 ] || { echo "pokreni kao root"; exit 1; }
here=$(cd "$(dirname "$0")" && pwd)
deploy="$here/../../deploy"
publish=$(cd "${1:-$here/../../publish-probe}" && pwd) || { echo "nema foldera sa programom (prvo dotnet publish)"; exit 1; }

if id cloudandbear > /dev/null 2>&1; then
  echo "nalog cloudandbear vec postoji: ne diram ga, prekidam"
  exit 1
fi

work=$(mktemp -d)
cleanup() {
  userdel -r cloudandbear > /dev/null 2>&1
  rm -rf "$work" /etc/pam.d/cloudandbear-lock
}
trap cleanup EXIT

cp -r "$publish" "$work/probe"
chmod -R a+rX "$work" "$work/probe/CloudAndBear.Probe.Linux"
chmod 755 "$work/probe/CloudAndBear.Probe.Linux"
install -m 644 "$deploy/cloudandbear-lock.pam" /etc/pam.d/cloudandbear-lock
install -m 755 -o root -g root "$deploy/cloudandbear-set-password" /tmp/set-password
printf '#!/bin/sh\nPKEXEC_UID=$(id -u cloudandbear) exec "$@"\n' > /tmp/fakepkexec
printf '#!/bin/sh\nexec /usr/bin/passwd -S cloudandbear\n' > /tmp/passwd-cab
chmod 755 /tmp/fakepkexec /tmp/passwd-cab

useradd -m cloudandbear
uid=$(id -u cloudandbear)
usermod -p '!' cloudandbear
fail=0
expect() { # opis, ocekivano, dobijeno
  if [ "$2" = "$3" ]; then echo "OK    $1"; else echo "FAIL  $1 (ocekujem $2, dobio $3)"; fail=$((fail + 1)); fi
}

echo x | /tmp/set-password 2> /dev/null;                         expect "skripta: bez PKEXEC_UID se odbija" 2 $?
echo x | PKEXEC_UID=0 /tmp/set-password 2> /dev/null;            expect "skripta: pozivalac root se odbija" 2 $?
printf 'abc\n' | PKEXEC_UID=$uid /tmp/set-password 2> /dev/null; expect "skripta: prekratka lozinka" 4 $?
printf 'Nova-Lozinka1\n' | PKEXEC_UID=$uid /tmp/set-password;    expect "skripta: ispravna lozinka" 0 $?
expect "skripta: nalog posle ima lozinku (P)" P "$(passwd -S cloudandbear | awk '{print $2}')"
printf 'Druga-Lozinka2\n' | PKEXEC_UID=$uid /tmp/set-password 2> /dev/null; expect "skripta: druga lozinka se odbija" 3 $?

probe() { runuser -u cloudandbear -- env HOME=/home/cloudandbear "$work/probe/CloudAndBear.Probe.Linux" "$@"; }
out=$(probe 'Nova-Lozinka1' 'Druga-Lozinka2')
echo "$out" | grep -q "allowed=True" ;                  expect "PAM: nalog sa lozinkom sme da se zakljuca" 0 $?
echo "$out" | grep -q "'Nova-Lozinka1' = True" ;       expect "PAM: tacna lozinka prolazi (bez root prava)" 0 $?
echo "$out" | grep -q "'Druga-Lozinka2' = False" ;     expect "PAM: pogresna lozinka ne prolazi" 0 $?

usermod -p '!' cloudandbear
printf 'pa:ss-123 x\n' | PKEXEC_UID=$uid /tmp/set-password; expect "skripta: dvotacka i razmak u lozinci" 0 $?
probe 'pa:ss-123 x' | grep -q "'pa:ss-123 x' = True";       expect "PAM: lozinka sa dvotackom prolazi" 0 $?

usermod -p '!' cloudandbear
echo "-- C# LinuxAccountService (lazni pkexec)"
"$work/probe/CloudAndBear.Probe.Linux" --account | tee "$work/account.txt"
grep -q "ima lozinku (pre): False" "$work/account.txt";  expect "servis: nalog bez lozinke" 0 $?
grep -q "prekratka: Lozinka nije prihvaćena" "$work/account.txt"; expect "servis: prekratka lozinka daje poruku" 0 $?
grep -q "postavljena: null" "$work/account.txt";         expect "servis: lozinka postavljena" 0 $?
grep -q "ima lozinku (posle): True" "$work/account.txt"; expect "servis: nalog sada ima lozinku" 0 $?
grep -q "ponovo: Nalog već ima lozinku" "$work/account.txt"; expect "servis: druga lozinka se odbija" 0 $?
grep -q "bez pkexec: .* nije instaliran" "$work/account.txt"; expect "servis: bez pkexec daje poruku" 0 $?

rm -f /tmp/set-password /tmp/fakepkexec /tmp/passwd-cab
[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
