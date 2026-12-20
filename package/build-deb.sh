#!/bin/bash
# build-deb.sh: pravi paket cloudandbear-desktop (.deb) od objavljenog programa (publish/) i fajlova iz deploy/.
#   bash package/build-deb.sh [verzija]     # izlaz: package/out/cloudandbear-desktop_VERZIJA_amd64.deb
# Prvo (na Windowsu ili Linuxu, iz korena repozitorijuma):
#   dotnet publish src/CloudAndBear.Device -c Release -r linux-x64 --self-contained -o publish
# Treba samo dpkg-deb (Debian ili Ubuntu, na Windowsu WSL). Verzija je podrazumevano 0.2.0+DATUM (UTC, do minuta);
# mora biti veća od 0.1.x, jer ovaj paket menja raniji GUI istog imena.
set -euo pipefail
umask 022   # foldere pravi mkdir, a dpkg prava foldera iz paketa primenjuje i na /usr i /etc: moraju biti 755, ne 775

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/.." && pwd)
version=${1:-0.2.0+$(date -u +%Y%m%d%H%M)}
publish=${PUBLISH:-$root/publish}
out=${OUT:-$here/out}
deploy=$root/deploy

[ -f "$publish/CloudAndBear.Device" ] || { echo "nema $publish/CloudAndBear.Device: prvo dotnet publish (vidi zaglavlje)"; exit 1; }
for f in cloudandbear-desktop.service cloudandbear.sysusers cloudandbear-desktop.pam cloudandbear-lock.pam \
  cloudandbear-desktop.rules cloudandbear-set-password org.cloudandbear.setpassword.policy cloudandbear-backlight.rules \
  cloudandbear-apt-run cloudandbear-x11-run cloudandbear-switch-user org.cloudandbear.switchuser.policy org.cloudandbear.apt.policy cloudandbear-usb-lock cloudandbear-usb-lock.rules org.cloudandbear.usblock.policy cloudandbear-offline-update org.cloudandbear.offlineupdate.policy cloudandbear-user-admin org.cloudandbear.users.policy cloudandbear-desktop-generator \
  cloudandbear-security-fix org.cloudandbear.security.policy cloudandbear-fastfetch.jsonc cloudandbear-fetch-logo.txt \
  cloudandbear-editor.desktop cloudandbear-images.desktop cloudandbear-files.desktop cloudandbear-installer.desktop cloudandbear-mimeapps.list cloudandbear-portals.conf cloudandbear.portal; do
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

# program: vlasnik root, ostali smeju samo da čitaju i izvršavaju (Windows ne čuva prava, pa se postavljaju ovde)
mkdir -p "$stage/opt"
cp -a "$publish" "$stage/opt/cloudandbear-desktop"
find "$stage/opt/cloudandbear-desktop" -name '*.pdb' -delete   # simboli za otklanjanje grešaka ne trebaju na uređaju
find "$stage/opt/cloudandbear-desktop" -type d -exec chmod 755 {} +
find "$stage/opt/cloudandbear-desktop" -type f -exec chmod 644 {} +
chmod 755 "$stage/opt/cloudandbear-desktop/CloudAndBear.Device"
[ -f "$stage/opt/cloudandbear-desktop/createdump" ] && chmod 755 "$stage/opt/cloudandbear-desktop/createdump"

# servis, nalog (sysusers), PAM (conffile), polkit pravila i akcija: isti fajlovi koje koristi deploy/install.sh
put "$deploy/cloudandbear-desktop.service" usr/lib/systemd/system/cloudandbear-desktop.service
put "$deploy/cloudandbear.sysusers" usr/lib/sysusers.d/cloudandbear.conf
put "$deploy/cloudandbear-desktop.pam" etc/pam.d/cloudandbear-desktop
put "$deploy/cloudandbear-lock.pam" etc/pam.d/cloudandbear-lock
put "$deploy/cloudandbear-desktop.rules" usr/share/polkit-1/rules.d/49-cloudandbear-desktop.rules
put "$deploy/org.cloudandbear.setpassword.policy" usr/share/polkit-1/actions/org.cloudandbear.setpassword.policy
put "$deploy/cloudandbear-set-password" usr/lib/cloudandbear/set-password 755
put "$deploy/cloudandbear-backlight.rules" usr/lib/udev/rules.d/90-cloudandbear-backlight.rules
put "$deploy/cloudandbear-apt-run" usr/lib/cloudandbear/apt-run 755
put "$deploy/cloudandbear-x11-run" usr/lib/cloudandbear/x11-run 755
put "$deploy/cloudandbear-switch-user" usr/lib/cloudandbear/switch-user 755
put "$deploy/org.cloudandbear.switchuser.policy" usr/share/polkit-1/actions/org.cloudandbear.switchuser.policy
put "$deploy/cloudandbear-desktop-generator" usr/lib/systemd/system-generators/cloudandbear-desktop-generator 755
put "$deploy/org.cloudandbear.apt.policy" usr/share/polkit-1/actions/org.cloudandbear.apt.policy
put "$deploy/cloudandbear-usb-lock" usr/lib/cloudandbear/usb-lock 755
put "$deploy/cloudandbear-usb-lock.rules" usr/lib/udev/rules.d/91-cloudandbear-usb-lock.rules
put "$deploy/org.cloudandbear.usblock.policy" usr/share/polkit-1/actions/org.cloudandbear.usblock.policy
put "$deploy/cloudandbear-offline-update" usr/lib/cloudandbear/offline-update 755
put "$deploy/org.cloudandbear.offlineupdate.policy" usr/share/polkit-1/actions/org.cloudandbear.offlineupdate.policy
put "$deploy/cloudandbear-user-admin" usr/lib/cloudandbear/user-admin 755
put "$deploy/org.cloudandbear.users.policy" usr/share/polkit-1/actions/org.cloudandbear.users.policy
put "$deploy/cloudandbear-security-fix" usr/lib/cloudandbear/security-fix 755
put "$deploy/cloudandbear-fastfetch.jsonc" usr/share/cloudandbear/fastfetch.jsonc
put "$deploy/cloudandbear-fetch-logo.txt" usr/share/cloudandbear/fetch-logo.txt
put "$deploy/org.cloudandbear.security.policy" usr/share/polkit-1/actions/org.cloudandbear.security.policy
# otvaranje fajlova iz programa i xdg-open-a u našim aplikacijama
for f in cloudandbear-editor.desktop cloudandbear-images.desktop cloudandbear-files.desktop cloudandbear-installer.desktop cloudandbear-mimeapps.list; do
  put "$deploy/$f" "usr/share/applications/$f"
done

# portali za programe: izbor fajla i izgled preko xdg-desktop-portal-gtk
put "$deploy/cloudandbear-portals.conf" usr/share/xdg-desktop-portal/cloudandbear-portals.conf
put "$deploy/cloudandbear.portal" usr/share/xdg-desktop-portal/portals/cloudandbear.portal

# dokumentacija
put "$here/copyright" usr/share/doc/cloudandbear-desktop/copyright
changelog=$(mktemp)
cat > "$changelog" << EOF
cloudandbear-desktop ($version) stable; urgency=medium

  * Novi desktop (CloudAndBear.Device): prozori, traka, pokretač, terminal,
    zaključani ekran i ekran prvog pokretanja.
  * Menja raniji GUI (cloudandbear-gui); servis je cloudandbear-desktop.
  * Paket napravljen od publish/ (package/build-deb.sh).

 -- Marokos999 <Marokos999@users.noreply.github.com>  $(date -u -R)
EOF
mkdir -p "$stage/usr/share/doc/cloudandbear-desktop"
gzip -9n -c "$changelog" > "$stage/usr/share/doc/cloudandbear-desktop/changelog.gz"
chmod 644 "$stage/usr/share/doc/cloudandbear-desktop/changelog.gz"
rm -f "$changelog"

# kontrolni podaci
mkdir -p "$stage/DEBIAN"
for s in postinst prerm postrm; do
  put "$here/$s" "DEBIAN/$s" 755
done
printf '%s\n' /etc/pam.d/cloudandbear-desktop /etc/pam.d/cloudandbear-lock > "$stage/DEBIAN/conffiles"
size=$(du -sk --exclude=DEBIAN "$stage" | cut -f1)
cat > "$stage/DEBIAN/control" << EOF
Package: cloudandbear-desktop
Version: $version
Architecture: amd64
Maintainer: Marokos999 <Marokos999@users.noreply.github.com>
Installed-Size: $size
Depends: cloudandbear-security, cloudandbear-tools, firefox-esr, libc6 (>= 2.34), libgcc-s1, libstdc++6, zlib1g, libgl1, libfontconfig1, libdrm2, libegl1, libgbm1, libinput10, libevdev2, libgl1-mesa-dri, libegl-mesa0, libpam0g, fonts-dejavu-core, systemd, libpam-systemd, polkitd, pkexec, kbd, alsa-utils, udisks2, ntfs-3g, bluez, rfkill, libxkbcommon0, xkb-data, libwayland-client0, dbus-user-session, libnotify4, pipewire-audio, rtkit, alsa-ucm-conf, libavcodec61, xdg-utils, file, shared-mime-info, desktop-file-utils, xz-utils, bzip2, zstd, squashfs-tools, fastfetch, appstream, apt-config-icons, xwayland, xauth, matchbox-window-manager, libdecor-0-plugin-1-gtk
Recommends: sane-utils, ffmpeg, espeak-ng, gocryptfs, poppler-utils, tesseract-ocr, flatpak, network-manager, docker.io | docker-ce, kubernetes-client | kubectl, firmware-sof-signed
Section: admin
Priority: optional
Homepage: https://github.com/Marokos999/CloudAndBearLinux
Description: CloudAndBear Desktop (Avalonia, direktno na ekran)
 Jedini grafički interfejs CloudAndBear Linuxa: desktop sa prozorima, trakom i
 pokretačem, terminal, mreža (Wi-Fi), kontejneri (Docker), Kubernetes (samo
 čitanje), sistem i podešavanja. Crta direktno na ekran (DRM/KMS), bez X11 i
 Wayland servera.
 .
 Radi kao nalog cloudandbear na tty1 umesto konzolne prijave; Ctrl+Alt+Q vraća
 konzolu. Pri prvom pokretanju prikazuje ekran za izbor tastature i lozinku
 naloga (zaključani ekran radi tek kad nalog ima lozinku). Program je samostalan
 (.NET runtime je u paketu).
EOF
(cd "$stage" && find . -type f ! -path './DEBIAN/*' -printf '%P\0' | xargs -0 md5sum > DEBIAN/md5sums)
find "$stage" -type d -exec chmod 755 {} +   # za svaki slučaj, i za mktemp folder (0700)

mkdir -p "$out"
deb="$out/cloudandbear-desktop_${version}_amd64.deb"
dpkg-deb --root-owner-group -Zxz -b "$stage" "$deb" > /dev/null
echo "paket: $deb ($(du -h "$deb" | cut -f1))"
dpkg-deb -I "$deb" | sed -n '1,/^ Description/p' | head -22
