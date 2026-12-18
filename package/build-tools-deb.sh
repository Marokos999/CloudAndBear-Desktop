#!/bin/bash
# build-tools-deb.sh: pravi paket cloudandbear-tools (.deb): alati za rad i održavanje sistema koje je RHEL imao, a mi nismo
# (nadogradnja firmvera, zajedničke kutije sa alatima, dijagnostika, provera usklađenosti, zram swap). Sam paket je zbir
# zavisnosti i jednog fajla podešavanja; cloudandbear-desktop ga traži, pa stiže običnom nadogradnjom.
#   bash package/build-tools-deb.sh [verzija]    # izlaz: package/out/cloudandbear-tools_VERZIJA_amd64.deb
# Treba samo dpkg-deb (Debian ili Ubuntu, na Windowsu WSL). Verzija je podrazumevano 0.1.0+DATUM (UTC, do minuta).
set -euo pipefail
umask 022

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/.." && pwd)
version=${1:-0.1.0+$(date -u +%Y%m%d%H%M)}
out=${OUT:-$here/out}
deploy=$root/deploy/tools

[ -f "$deploy/zram-generator.conf" ] || { echo "nema $deploy/zram-generator.conf"; exit 1; }
command -v dpkg-deb > /dev/null || { echo "treba dpkg-deb (paket dpkg-dev)"; exit 1; }

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

# put IZVOR ODREDISTE [MOD]: kopira tekstualni fajl bez CR (Windows) sa zadatim pravima
put() {
  mkdir -p "$(dirname "$stage/$2")"
  sed 's/\r$//' "$1" > "$stage/$2"
  chmod "${3:-644}" "$stage/$2"
}

put "$deploy/zram-generator.conf" etc/systemd/zram-generator.conf
put "$here/copyright" usr/share/doc/cloudandbear-tools/copyright

changelog=$(mktemp)
cat > "$changelog" << EOF
cloudandbear-tools ($version) stable; urgency=medium

  * Alati preuzeti iz poređenja sa RHEL-om i Fedorom: fwupd (firmver), distrobox (kutije sa alatima po okruženju),
    sosreport (dijagnostika jednom naredbom), openscap-scanner i ssg-debian (provera usklađenosti), zram swap.
  * Paket napravljen od deploy/tools (package/build-tools-deb.sh).

 -- Marokos999 <Marokos999@users.noreply.github.com>  $(date -u -R)
EOF
gzip -9n -c "$changelog" > "$stage/usr/share/doc/cloudandbear-tools/changelog.gz"
chmod 644 "$stage/usr/share/doc/cloudandbear-tools/changelog.gz"
rm -f "$changelog"

mkdir -p "$stage/DEBIAN"
put "$here/tools/postinst" DEBIAN/postinst 755
printf '%s\n' /etc/systemd/zram-generator.conf > "$stage/DEBIAN/conffiles"
size=$(du -sk --exclude=DEBIAN "$stage" | cut -f1)
cat > "$stage/DEBIAN/control" << EOF
Package: cloudandbear-tools
Version: $version
Architecture: amd64
Maintainer: Marokos999 <Marokos999@users.noreply.github.com>
Installed-Size: $size
Depends: fwupd, distrobox, podman, sosreport, openscap-scanner, ssg-debian, systemd-zram-generator, systemd
Suggests: tuned
Section: admin
Priority: optional
Homepage: https://github.com/Marokos999/CloudAndBear-Desktop
Description: CloudAndBear alati za rad i održavanje sistema
 Zbir alata koje CloudAndBear traži uz desktop: fwupd (nadogradnja firmvera
 laptopa i diskova), distrobox (kutije sa alatima, na primer AlmaLinux ili
 Fedora, za svako okruženje), sosreport (dijagnostika sistema jednom naredbom),
 openscap-scanner sa ssg-debian (provera usklađenosti sa bezbednosnim
 profilima) i sabijeni swap u memoriji (zram, /etc/systemd/zram-generator.conf).
 .
 tuned (profili potrošnje) je samo predlog: ne uključuje se sam, jer menja rad
 procesora i diskova.
EOF
(cd "$stage" && find . -type f ! -path './DEBIAN/*' -printf '%P\0' | xargs -0 md5sum > DEBIAN/md5sums)
find "$stage" -type d -exec chmod 755 {} +

mkdir -p "$out"
# amd64, a ne all: live-build instalira samo lokalne pakete čije ime završava arhitekturom slike (kao i desktop)
deb="$out/cloudandbear-tools_${version}_amd64.deb"
dpkg-deb --root-owner-group -Zxz -b "$stage" "$deb" > /dev/null
echo "paket: $deb ($(du -h "$deb" | cut -f1))"
dpkg-deb -I "$deb" | sed -n '1,/^ Description/p' | head -14
