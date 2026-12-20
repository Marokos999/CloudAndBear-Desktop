#!/bin/bash
# install.sh: postavlja CloudAndBear Desktop na uredjaj (VM, laptop). Pokrece se sa sudo.
#   sudo bash ~/deploy/install.sh            # program je u ~/cab-device (scp -r publish ...:cab-device)
#   sudo bash ~/deploy/install.sh /putanja   # program je negde drugde
# Postavlja: program u /opt/cloudandbear-desktop, servis, nalog cloudandbear (sysusers), PAM (servis i zakljucani ekran), polkit pravila; pa pokrece servis.
# Zakljucani ekran (Ctrl+Alt+L) radi tek kad nalog ima lozinku: ekran prvog pokretanja je postavlja (pkexec + skripta),
# a rucno: sudo passwd cloudandbear
# Ekran prvog pokretanja se prikazuje dok ne postoji /var/lib/cloudandbear/settings.json (obrisi ga da se prikaze ponovo).
# Stari servis cloudandbear-gui (raniji GUI) se gasi, jer deli nalog i tty1.
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
app=${1:-${SUDO_USER:+$(getent passwd "$SUDO_USER" | cut -d: -f6)/cab-device}}
app=${app:-$here/../cab-device}

[ "$(id -u)" = 0 ] || { echo "pokreni sa sudo"; exit 1; }
[ -f "$app/CloudAndBear.Device" ] || { echo "nema $app/CloudAndBear.Device (prvo scp -r publish ...:cab-device)"; exit 1; }
for f in cloudandbear-desktop.service cloudandbear.sysusers cloudandbear-desktop.pam cloudandbear-lock.pam cloudandbear-desktop.rules \
  cloudandbear-set-password org.cloudandbear.setpassword.policy cloudandbear-backlight.rules cloudandbear-apt-run cloudandbear-x11-run cloudandbear-switch-user org.cloudandbear.switchuser.policy org.cloudandbear.apt.policy cloudandbear-offline-update org.cloudandbear.offlineupdate.policy cloudandbear-usb-lock cloudandbear-usb-lock.rules org.cloudandbear.usblock.policy cloudandbear-user-admin org.cloudandbear.users.policy cloudandbear-security-fix org.cloudandbear.security.policy cloudandbear-desktop-generator \
  cloudandbear-editor.desktop cloudandbear-images.desktop cloudandbear-files.desktop cloudandbear-installer.desktop cloudandbear-mimeapps.list cloudandbear-portals.conf cloudandbear.portal; do
  [ -f "$here/$f" ] || { echo "nema $here/$f"; exit 1; }
done

echo "== zaustavljam stari desktop"
systemctl disable --now cloudandbear-gui 2> /dev/null || true
systemctl stop cloudandbear-desktop 2> /dev/null || true

echo "== program u /opt/cloudandbear-desktop"
rm -rf /opt/cloudandbear-desktop
mkdir -p /opt
cp -r "$app" /opt/cloudandbear-desktop
# vlasnik root, ostali smeju samo da citaju i izvrsavaju (scp sa Windowsa pravi foldere samo za vlasnika, a nalog cloudandbear ne bi mogao da ih otvori)
chown -R root:root /opt/cloudandbear-desktop
chmod -R a+rX,go-w /opt/cloudandbear-desktop
chmod 755 /opt/cloudandbear-desktop/CloudAndBear.Device

echo "== servis, nalog, PAM, polkit"
install -D -m 644 "$here/cloudandbear-desktop.service" /etc/systemd/system/cloudandbear-desktop.service
install -D -m 644 "$here/cloudandbear.sysusers" /usr/lib/sysusers.d/cloudandbear.conf
install -D -m 644 "$here/cloudandbear-desktop.pam" /etc/pam.d/cloudandbear-desktop
install -D -m 644 "$here/cloudandbear-lock.pam" /etc/pam.d/cloudandbear-lock
install -D -m 644 "$here/cloudandbear-desktop.rules" /etc/polkit-1/rules.d/49-cloudandbear-desktop.rules
# postavljanje lozinke naloga iz ekrana prvog pokretanja: skripta (root, 755) + polkit akcija; zove se preko pkexec
install -D -m 755 -o root -g root "$here/cloudandbear-set-password" /usr/lib/cloudandbear/set-password
install -D -m 644 "$here/org.cloudandbear.setpassword.policy" /usr/share/polkit-1/actions/org.cloudandbear.setpassword.policy
# aplikacija Programi: instalacija i nadogradnja paketa (pkexec + lozinka administratora)
install -D -m 755 -o root -g root "$here/cloudandbear-apt-run" /usr/lib/cloudandbear/apt-run
install -D -m 755 -o root -g root "$here/cloudandbear-x11-run" /usr/lib/cloudandbear/x11-run
install -D -m 755 -o root -g root "$here/cloudandbear-switch-user" /usr/lib/cloudandbear/switch-user
install -D -m 644 -o root -g root "$here/org.cloudandbear.switchuser.policy" /usr/share/polkit-1/actions/org.cloudandbear.switchuser.policy
install -D -m 644 "$here/org.cloudandbear.apt.policy" /usr/share/polkit-1/actions/org.cloudandbear.apt.policy
# novi USB uredjaji dok je ekran zakljucan
install -D -m 755 -o root -g root "$here/cloudandbear-usb-lock" /usr/lib/cloudandbear/usb-lock
install -D -m 644 "$here/cloudandbear-usb-lock.rules" /usr/lib/udev/rules.d/91-cloudandbear-usb-lock.rules
install -D -m 644 "$here/org.cloudandbear.usblock.policy" /usr/share/polkit-1/actions/org.cloudandbear.usblock.policy
install -D -m 755 -o root -g root "$here/cloudandbear-offline-update" /usr/lib/cloudandbear/offline-update
install -D -m 644 "$here/org.cloudandbear.offlineupdate.policy" /usr/share/polkit-1/actions/org.cloudandbear.offlineupdate.policy
# Podešavanja: novi nalozi i SSH (pkexec + lozinka administratora)
install -D -m 755 -o root -g root "$here/cloudandbear-user-admin" /usr/lib/cloudandbear/user-admin
install -D -m 644 "$here/org.cloudandbear.users.policy" /usr/share/polkit-1/actions/org.cloudandbear.users.policy
install -D -m 755 -o root -g root "$here/cloudandbear-security-fix" /usr/lib/cloudandbear/security-fix
install -D -m 644 "$here/org.cloudandbear.security.policy" /usr/share/polkit-1/actions/org.cloudandbear.security.policy
command -v pkexec > /dev/null || echo "UPOZORENJE: nema pkexec (apt install pkexec): ekran prvog pokretanja nece moci da postavi lozinku"
# otvaranje fajlova iz programa i xdg-open-a u nasim aplikacijama (paket instalira i pipewire-audio i xdg-utils)
for f in cloudandbear-editor.desktop cloudandbear-images.desktop cloudandbear-files.desktop cloudandbear-installer.desktop cloudandbear-mimeapps.list; do
  install -D -m 644 "$here/$f" "/usr/share/applications/$f"
done
install -D -m 644 "$here/cloudandbear-portals.conf" /usr/share/xdg-desktop-portal/cloudandbear-portals.conf
install -D -m 644 "$here/cloudandbear.portal" /usr/share/xdg-desktop-portal/portals/cloudandbear.portal
command -v wpctl > /dev/null && command -v xdg-open > /dev/null || echo "UPOZORENJE: za zvuk i otvaranje fajlova: apt install pipewire-audio rtkit alsa-ucm-conf libavcodec61 xdg-utils file shared-mime-info"
systemd-sysusers /usr/lib/sysusers.d/cloudandbear.conf
# svetlina ekrana: grupa video sme da je menja (udev pravilo, odmah primenjeno)
install -D -m 644 "$here/cloudandbear-backlight.rules" /usr/lib/udev/rules.d/90-cloudandbear-backlight.rules
udevadm control --reload && udevadm trigger --subsystem-match=backlight --action=add || true
mkdir -p /var/lib/cloudandbear
chown -R cloudandbear:cloudandbear /var/lib/cloudandbear
id cloudandbear

# nalog pod kojim radi desktop (korisnik iz grupe sudo, inace cloudandbear): bira ga generator pri daemon-reload
install -D -m 755 "$here/cloudandbear-desktop-generator" /usr/lib/systemd/system-generators/cloudandbear-desktop-generator
systemctl daemon-reload
systemctl enable cloudandbear-desktop
echo "== pokrecem desktop (kao nalog cloudandbear)"
systemctl start cloudandbear-desktop
sleep 3
systemctl --no-pager --lines=0 status cloudandbear-desktop | sed -n 1,4p
ps -o user=,pid=,args= -C CloudAndBear.Device
