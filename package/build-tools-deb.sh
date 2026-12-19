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

for f in zram-generator.conf 50-cloudandbear-oomd.conf 50-cloudandbear-oomd-user-slice.conf; do
  [ -f "$deploy/$f" ] || { echo "nema $deploy/$f"; exit 1; }
done
put "$deploy/zram-generator.conf" etc/systemd/zram-generator.conf
put "$deploy/50-cloudandbear-oomd.conf" etc/systemd/oomd.conf.d/50-cloudandbear.conf
put "$deploy/50-cloudandbear-oomd-user-slice.conf" etc/systemd/system/user.slice.d/50-cloudandbear-oomd.conf
put "$here/copyright" usr/share/doc/cloudandbear-tools/copyright

changelog=$(mktemp)
cat > "$changelog" << EOF
cloudandbear-tools ($version) stable; urgency=medium

  * Alati preuzeti iz poređenja sa RHEL-om i Fedorom: fwupd (firmver), distrobox (kutije sa alatima po okruženju),
    sosreport (dijagnostika jednom naredbom), openscap-scanner i ssg-debian (provera usklađenosti), zram swap,
    cockpit (web konzola), kdump-tools (snimak pada jezgra), systemd-oomd, tuned (profil balanced).
  * Instalirani, ali isključeni do probe: firewalld, usbguard i SELinux (selinux-basics, selinux-policy-default).
  * mtr-tiny: dijagnostika mreže u doku okruženja Network (putanja do javne adrese).
  * cups, cups-client, cups-filters, avahi-daemon, libnss-mdns: štampa; mrežni štampači se nalaze sami
    (Podešavanja, odeljak Štampači).
  * xdg-desktop-portal, xdg-desktop-portal-gtk: izbor fajla i podešavanja izgleda za programe iz Flatpaka i pregledače.
  * Paket napravljen od deploy/tools (package/build-tools-deb.sh).

 -- Marokos999 <Marokos999@users.noreply.github.com>  $(date -u -R)
EOF
gzip -9n -c "$changelog" > "$stage/usr/share/doc/cloudandbear-tools/changelog.gz"
chmod 644 "$stage/usr/share/doc/cloudandbear-tools/changelog.gz"
rm -f "$changelog"

mkdir -p "$stage/DEBIAN"
put "$here/tools/postinst" DEBIAN/postinst 755
printf '%s\n' /etc/systemd/zram-generator.conf /etc/systemd/oomd.conf.d/50-cloudandbear.conf \
  /etc/systemd/system/user.slice.d/50-cloudandbear-oomd.conf > "$stage/DEBIAN/conffiles"
size=$(du -sk --exclude=DEBIAN "$stage" | cut -f1)
cat > "$stage/DEBIAN/control" << EOF
Package: cloudandbear-tools
Version: $version
Architecture: amd64
Maintainer: Marokos999 <Marokos999@users.noreply.github.com>
Installed-Size: $size
Depends: fwupd, distrobox, podman, sosreport, openscap-scanner, ssg-debian, systemd-zram-generator, systemd-oomd, tuned, kdump-tools, cockpit, cockpit-podman, cockpit-storaged, usbguard, firewalld, mtr-tiny, cups, cups-client, cups-filters, avahi-daemon, libnss-mdns, xdg-desktop-portal, xdg-desktop-portal-gtk, selinux-basics, selinux-policy-default, selinux-utils, policycoreutils, setools, systemd
Section: admin
Priority: optional
Homepage: https://github.com/Marokos999/CloudAndBear-Desktop
Description: CloudAndBear alati za rad i održavanje sistema
 Zbir alata koje CloudAndBear traži uz desktop: fwupd (nadogradnja firmvera
 laptopa i diskova), distrobox (kutije sa alatima, na primer AlmaLinux ili
 Fedora, za svako okruženje), sosreport (dijagnostika sistema jednom naredbom),
 openscap-scanner sa ssg-debian (provera usklađenosti sa bezbednosnim
 profilima), sabijeni swap u memoriji (zram), cockpit (web konzola na portu
 9090; zaštitni zid ga ne pušta sa mreže), kdump-tools (snimak pada jezgra),
 systemd-oomd (gasi program koji guta memoriju pre zamrzavanja) i tuned
 (profil balanced).
 .
 firewalld, usbguard i SELinux su instalirani, ali isključeni dok se ne probaju:
 firewalld pored našeg zida lomi Docker, usbguard bez pravila blokira nove USB
 uređaje, a SELinux se uključuje naredbom selinux-activate (prvo permissive).
EOF
(cd "$stage" && find . -type f ! -path './DEBIAN/*' -printf '%P\0' | xargs -0 md5sum > DEBIAN/md5sums)
find "$stage" -type d -exec chmod 755 {} +

mkdir -p "$out"
# amd64, a ne all: live-build instalira samo lokalne pakete čije ime završava arhitekturom slike (kao i desktop)
deb="$out/cloudandbear-tools_${version}_amd64.deb"
dpkg-deb --root-owner-group -Zxz -b "$stage" "$deb" > /dev/null
echo "paket: $deb ($(du -h "$deb" | cut -f1))"
dpkg-deb -I "$deb" | sed -n '1,/^ Description/p' | head -14
