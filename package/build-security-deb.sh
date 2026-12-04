#!/bin/bash
# build-security-deb.sh: pravi paket cloudandbear-security (.deb): zaštitni zid (nftables), ojačan SSH, sysctl, automatske
# bezbednosne zakrpe i AppArmor (kao zavisnosti), od fajlova iz deploy/security.
#   bash package/build-security-deb.sh [verzija]    # izlaz: package/out/cloudandbear-security_VERZIJA_amd64.deb
# Treba samo dpkg-deb (Debian ili Ubuntu, na Windowsu WSL). Verzija je podrazumevano 0.1.0+DATUM (UTC, do minuta).
set -euo pipefail
umask 022

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/.." && pwd)
version=${1:-0.1.0+$(date -u +%Y%m%d%H%M)}
out=${OUT:-$here/out}
deploy=$root/deploy/security

for f in cloudandbear-firewall.nft cloudandbear-firewall.service cloudandbear-firewall-zone 50-cloudandbear-firewall 10-cloudandbear-ssh.conf 90-cloudandbear-hardening.conf 52cloudandbear-security \
  50-cloudandbear-journald.conf cloudandbear-audit.rules cloudandbear-helpers.apparmor; do
  [ -f "$deploy/$f" ] || { echo "nema $deploy/$f"; exit 1; }
done
command -v dpkg-deb > /dev/null || { echo "treba dpkg-deb (paket dpkg-dev)"; exit 1; }

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

# put IZVOR ODREDISTE [MOD]: kopira tekstualni fajl bez CR (Windows) sa zadatim pravima
put() {
  mkdir -p "$(dirname "$stage/$2")"
  sed 's/\r$//' "$1" > "$stage/$2"
  chmod "${3:-644}" "$stage/$2"
}

put "$deploy/cloudandbear-firewall.nft" etc/cloudandbear/firewall.nft 640
put "$deploy/cloudandbear-firewall.service" usr/lib/systemd/system/cloudandbear-firewall.service
put "$deploy/cloudandbear-firewall-zone" usr/lib/cloudandbear/firewall-zone 755
put "$deploy/50-cloudandbear-firewall" usr/lib/NetworkManager/dispatcher.d/50-cloudandbear-firewall 755
put "$deploy/10-cloudandbear-ssh.conf" etc/ssh/sshd_config.d/10-cloudandbear.conf
put "$deploy/90-cloudandbear-hardening.conf" etc/sysctl.d/90-cloudandbear-hardening.conf
put "$deploy/52cloudandbear-security" etc/apt/apt.conf.d/52cloudandbear-security
put "$deploy/50-cloudandbear-journald.conf" usr/lib/systemd/journald.conf.d/50-cloudandbear.conf
put "$deploy/cloudandbear-audit.rules" etc/audit/rules.d/50-cloudandbear.rules 640
put "$deploy/cloudandbear-helpers.apparmor" etc/apparmor.d/cloudandbear-helpers
# javni ključ apt repozitorijuma ide i paketom, da se novi ključ na uređaje prenese običnom nadogradnjom
key=$root/image/config-overlay/includes.chroot/usr/share/keyrings/cloudandbear.asc
[ ! -f "$key" ] || put "$key" usr/share/keyrings/cloudandbear.asc

# dokumentacija
put "$here/copyright" usr/share/doc/cloudandbear-security/copyright
changelog=$(mktemp)
cat > "$changelog" << EOF
cloudandbear-security ($version) stable; urgency=medium

  * Zaštitni zid (nftables, samo dolazni saobraćaj; SSH samo sa kućne mreže),ojačan SSH, sysctl ojačavanje
    jezgra, automatske bezbednosne zakrpe (unattended-upgrades) i AppArmor.
  * Paket napravljen od deploy/security (package/build-security-deb.sh).

 -- Marokos999 <Marokos999@users.noreply.github.com>  $(date -u -R)
EOF
gzip -9n -c "$changelog" > "$stage/usr/share/doc/cloudandbear-security/changelog.gz"
chmod 644 "$stage/usr/share/doc/cloudandbear-security/changelog.gz"
rm -f "$changelog"

# kontrolni podaci
mkdir -p "$stage/DEBIAN"
for s in postinst prerm; do
  put "$here/security/$s" "DEBIAN/$s" 755
done
printf '%s\n' /etc/cloudandbear/firewall.nft /etc/ssh/sshd_config.d/10-cloudandbear.conf /etc/sysctl.d/90-cloudandbear-hardening.conf \
  /etc/apt/apt.conf.d/52cloudandbear-security /etc/audit/rules.d/50-cloudandbear.rules /etc/apparmor.d/cloudandbear-helpers > "$stage/DEBIAN/conffiles"
size=$(du -sk --exclude=DEBIAN "$stage" | cut -f1)
cat > "$stage/DEBIAN/control" << EOF
Package: cloudandbear-security
Version: $version
Architecture: amd64
Maintainer: Marokos999 <Marokos999@users.noreply.github.com>
Installed-Size: $size
Depends: nftables, apparmor, apparmor-utils, apparmor-profiles, unattended-upgrades, auditd, lynis, debsums, systemd
Section: admin
Priority: optional
Homepage: https://github.com/Marokos999/CloudAndBear-Desktop
Description: CloudAndBear zaštita sistema (zaštitni zid, SSH, jezgro, zakrpe, AppArmor)
 Osnovna zaštita CloudAndBear Linuxa: zaštitni zid nftables koji odbija dolazni
 saobraćaj osim ping-a, DHCP-a, SSH-a sa mreže označene kao kućna (zona "home"
 u NetworkManager-u) ili preko Tailscale-a, i saobraćaja kontejnera
 (cloudandbear-firewall.service,pravila u /etc/cloudandbear/firewall.nft),
 ojačan SSH server (bez root prijave, najviše 3 pokušaja), sysctl ojačavanje
 jezgra, automatske bezbednosne zakrpe Debiana (unattended-upgrades, bez
 automatskog restarta), AppArmor sa Debianovim profilima, trajan dnevnik,
 auditd sa osnovnim pravilima, lynis i debsums.
 .
 Ne dira Docker i Podman: pravila su u sopstvenoj tabeli, bez "flush ruleset".
EOF
(cd "$stage" && find . -type f ! -path './DEBIAN/*' -printf '%P\0' | xargs -0 md5sum > DEBIAN/md5sums)
find "$stage" -type d -exec chmod 755 {} +

mkdir -p "$out"
# amd64, a ne all: live-build instalira samo lokalne pakete čije ime završava arhitekturom slike (kao i desktop)
deb="$out/cloudandbear-security_${version}_amd64.deb"
dpkg-deb --root-owner-group -Zxz -b "$stage" "$deb" > /dev/null
echo "paket: $deb ($(du -h "$deb" | cut -f1))"
dpkg-deb -I "$deb" | sed -n '1,/^ Description/p' | head -16
