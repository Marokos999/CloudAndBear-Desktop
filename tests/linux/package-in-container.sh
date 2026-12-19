#!/bin/bash
# Izvršava se U kontejneru debian:trixie (pokreće ga probe-package-docker.ps1): pravo "apt install" paketa
# cloudandbear-desktop sa zavisnostima iz Debianovog repozitorijuma, pa provere sadržaja, naloga, skripti i nadogradnje
# sa (lažnog) ranijeg GUI-ja istog imena paketa. Kontejner nema systemd kao PID 1, pa se servis ne pokreće:
# proverava se instalacija, ne rad servisa.
set -u
export DEBIAN_FRONTEND=noninteractive

fail=0
check() { # opis, uslov (0 = ispunjen)
  if [ "$2" = 0 ]; then echo "OK    $1"; else echo "FAIL  $1"; fail=$((fail + 1)); fi
}
quiet() { "$@" > /dev/null 2>&1; }

deb=$(ls /pkg/cloudandbear-desktop_*.deb 2> /dev/null | head -1)
[ -f "$deb" ] || { echo "nema paketa cloudandbear-desktop u /pkg"; exit 1; }
cp "$deb" /tmp/new.deb
chmod 644 /tmp/new.deb
# desktop traži cloudandbear-security (zaštita sistema): oba paketa se instaliraju zajedno, kao iz apt repozitorijuma
secdeb=$(ls /pkg/cloudandbear-security_*.deb 2> /dev/null | head -1)
[ -f "$secdeb" ] || { echo "nema paketa cloudandbear-security u /pkg"; exit 1; }
cp "$secdeb" /tmp/security.deb
chmod 644 /tmp/security.deb
# i cloudandbear-tools (alati za rad i održavanje)
toolsdeb=$(ls /pkg/cloudandbear-tools_*.deb 2> /dev/null | head -1)
[ -f "$toolsdeb" ] || { echo "nema paketa cloudandbear-tools u /pkg"; exit 1; }
cp "$toolsdeb" /tmp/tools.deb
chmod 644 /tmp/tools.deb

echo "== apt update"
apt-get update -qq > /dev/null 2>&1; check "apt-get update" $?
quiet apt-get install -y -qq libxml2-utils; check "libxml2-utils (za proveru XML-a)" $?

echo "== prva instalacija (apt install ./paket ./zaštita)"
apt-get install -y /tmp/new.deb /tmp/security.deb /tmp/tools.deb > /tmp/install.log 2>&1
check "apt install prolazi, zavisnosti se razrešavaju iz trixie" $?
tail -5 /tmp/install.log | sed 's/^/      /'
dpkg -s cloudandbear-desktop 2> /dev/null | grep -q '^Status: install ok installed'; check "paket je instaliran" $?

id cloudandbear > /dev/null 2>&1; check "nalog cloudandbear postoji (sysusers u postinst)" $?
groups=$(id -nG cloudandbear 2> /dev/null)
for g in video input render audio bluetooth netdev; do
  echo " $groups " | grep -q " $g "; check "nalog je u grupi $g" $?
done
! echo " $groups " | grep -q " docker "; check "sistemski nalog nije u grupi docker" $?
st=$(passwd -S cloudandbear 2> /dev/null | awk '{print $2}')
[ "$st" = L ] || [ "$st" = NP ]; check "nalog nema lozinku (stanje $st)" $?
getent passwd cloudandbear | grep -q ':/var/lib/cloudandbear:/usr/sbin/nologin$'; check "dom /var/lib/cloudandbear, ljuska nologin" $?

[ -x /opt/cloudandbear-desktop/CloudAndBear.Device ]; check "program je izvršan" $?
[ "$(stat -c '%U:%a' /usr/lib/cloudandbear/set-password)" = "root:755" ]; check "set-password: root, 755" $?
[ "$(stat -c '%U:%a' /usr/lib/cloudandbear/apt-run)" = "root:755" ]; check "apt-run: root, 755" $?
[ "$(stat -c '%U:%a' /usr/lib/cloudandbear/usb-lock)" = "root:755" ] && [ -f /usr/share/polkit-1/actions/org.cloudandbear.usblock.policy ]; check "usb-lock: root, 755, uz polkit radnju" $?
[ -f /usr/lib/udev/rules.d/91-cloudandbear-usb-lock.rules ] && udevadm verify /usr/lib/udev/rules.d/91-cloudandbear-usb-lock.rules > /dev/null 2>&1; check "udev pravilo za USB uz zakljucan ekran je ispravno" $?
grep -q "^default=gtk" /usr/share/xdg-desktop-portal/cloudandbear-portals.conf; check "portali: podesavanje za desktop CloudAndBear" $?
grep -q "^DBusName=org.freedesktop.impl.portal.desktop.cloudandbear" /usr/share/xdg-desktop-portal/portals/cloudandbear.portal; check "portali: desktop se nudi za snimak ekrana" $?
[ "$(stat -c '%U:%a' /usr/lib/cloudandbear/user-admin)" = "root:755" ]; check "user-admin: root, 755" $?
xmllint --noout /usr/share/polkit-1/actions/org.cloudandbear.users.policy 2> /dev/null; check "polkit akcija za naloge je ispravan XML" $?
[ "$(stat -c '%U:%a' /usr/lib/systemd/system-generators/cloudandbear-desktop-generator)" = "root:755" ]; check "generator naloga desktopa: root, 755" $?
grep -q '^docker)' /usr/lib/cloudandbear/user-admin; check "user-admin zna 'docker IME on|off' (grupa se daje po nalogu)" $?
! grep -E '^for g in .*\bdocker\b' /usr/lib/systemd/system-generators/cloudandbear-desktop-generator > /dev/null; check "generator ne daje grupu docker sam (samo živi sistem, posebnim uslovom)" $?
xmllint --noout /usr/share/polkit-1/actions/org.cloudandbear.apt.policy 2> /dev/null; check "polkit akcija za pakete je ispravan XML" $?
[ -f /usr/lib/systemd/system/cloudandbear-desktop.service ]; check "servis je u /usr/lib/systemd/system" $?
[ -f /etc/pam.d/cloudandbear-desktop ] && [ -f /etc/pam.d/cloudandbear-lock ]; check "PAM fajlovi su u /etc/pam.d" $?
[ -f /usr/share/polkit-1/rules.d/49-cloudandbear-desktop.rules ]; check "polkit pravilo je u /usr/share/polkit-1/rules.d" $?
[ -f /usr/lib/udev/rules.d/90-cloudandbear-backlight.rules ] && udevadm verify /usr/lib/udev/rules.d/90-cloudandbear-backlight.rules > /dev/null 2>&1; check "udev pravilo za svetlinu je ispravno" $?
xmllint --noout /usr/share/polkit-1/actions/org.cloudandbear.setpassword.policy 2> /dev/null; check "polkit akcija je ispravan XML" $?
command -v pkexec > /dev/null; check "pkexec je instaliran (zavisnost)" $?
command -v amixer > /dev/null && command -v alsactl > /dev/null; check "amixer i alsactl su instalirani (zavisnost alsa-utils)" $?
command -v udisksctl > /dev/null && command -v ntfs-3g > /dev/null; check "udisksctl i ntfs-3g su instalirani (zavisnosti za diskove)" $?
command -v bluetoothctl > /dev/null && command -v rfkill > /dev/null; check "bluetoothctl i rfkill su instalirani (zavisnosti bluez, rfkill)" $?
command -v wpctl > /dev/null && command -v pw-dump > /dev/null; check "wpctl i pw-dump su instalirani (zavisnost pipewire-audio)" $?
[ -d /usr/share/alsa/ucm2 ] && ldconfig -p | grep -q 'libavcodec\.so\.61'; check "UCM profili zvučnih kartica i kodeci (libavcodec61)" $?
command -v xdg-open > /dev/null && command -v xdg-mime > /dev/null && command -v file > /dev/null; check "xdg-open, xdg-mime i file su instalirani" $?
for f in editor images files installer; do
  desktop-file-validate "/usr/share/applications/cloudandbear-$f.desktop"; check "cloudandbear-$f.desktop je ispravan" $?
done
default() { XDG_CURRENT_DESKTOP=CloudAndBear xdg-mime query default "$1"; }
[ "$(default text/plain)" = cloudandbear-editor.desktop ] && [ "$(default image/png)" = cloudandbear-images.desktop ] \
  && [ "$(default inode/directory)" = cloudandbear-files.desktop ] \
  && [ "$(default application/vnd.debian.binary-package)" = cloudandbear-installer.desktop ] \
  && [ "$(default application/x-compressed-tar)" = cloudandbear-installer.desktop ] \
  && [ "$(default application/gzip)" = cloudandbear-installer.desktop ] \
  && [ "$(default application/x-xz)" = cloudandbear-installer.desktop ]
check "xdg-mime: tekst, slike, folderi i instalacije idu u naše aplikacije" $?
out=$(runuser -u cloudandbear -- env XDG_RUNTIME_DIR=/tmp /opt/cloudandbear-desktop/CloudAndBear.Device --open /etc/hostname 2>&1)
[ $? = 1 ] && echo "$out" | grep -q "Desktop nije pokrenut"; check "--open bez pokrenutog desktopa kaže zašto" $?
dpkg -V cloudandbear-desktop > /tmp/verify.txt 2>&1; check "dpkg -V: fajlovi su kakvi su u paketu" $?
[ -L /etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service ]; check "servis je uključen (veza u multi-user.target.wants)" $?

out=$(systemd-analyze verify /usr/lib/systemd/system/cloudandbear-desktop.service 2>&1)
[ -z "$out" ]; check "systemd-analyze verify: servis je ispravan" $?
[ -z "$out" ] || echo "$out" | head -8 | sed 's/^/      /'

echo "== biblioteke"
missing=$(cd /opt/cloudandbear-desktop && for f in *.so CloudAndBear.Device; do ldd "$f" 2> /dev/null | grep "not found" | sed "s/^/$f: /"; done | grep -v lttng)
[ -z "$missing" ]; check "nijedna biblioteka programa ne nedostaje (osim neobaveznog lttng)" $?
[ -z "$missing" ] || echo "$missing" | sed 's/^/      /'
for lib in libdrm.so.2 libgbm.so.1 libinput.so.10 libEGL.so.1 libGL.so.1 libevdev.so.2 libpam.so.0 libfontconfig.so.1; do
  ldconfig -p | grep -q "$lib"; check "dlopen biblioteka $lib je instalirana" $?
done
[ -f /usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf ]; check "font DejaVu Sans Mono je instaliran (terminal)" $?

echo "== pokretanje programa (kontejner nema ekran: mora kratko da kaže zašto i izađe sa kodom 1, bez pada)"
out=$(runuser -u cloudandbear -- env HOME=/tmp timeout 20 /opt/cloudandbear-desktop/CloudAndBear.Device 2>&1)
code=$?
echo "$out" | head -6 | sed 's/^/      /'
echo "$out" | grep -q "error while loading shared libraries"; r=$?; [ $r = 0 ] && r=1 || r=0
check "program se pokreće (nema greške učitavanja biblioteka)" $r
echo "$out" | grep -q "ne može da otvori ekran"; check "bez ekrana ispisuje poruku" $?
echo "$out" | grep -q "Unhandled exception"; r=$?; [ $r = 0 ] && r=1 || r=0
check "bez ekrana nema neuhvaćenog izuzetka" $r
[ $code = 1 ]; check "izlazni kod je 1 (bez core dump-a)" $?

echo "== set-password sa pravim chpasswd"
uid=$(id -u cloudandbear)
printf 'abc\n' | PKEXEC_UID=$uid /usr/lib/cloudandbear/set-password 2> /dev/null; [ $? = 4 ]; check "prekratka lozinka se odbija" $?
printf 'Nova-Lozinka1\n' | PKEXEC_UID=$uid /usr/lib/cloudandbear/set-password; [ $? = 0 ]; check "ispravna lozinka se postavlja" $?
[ "$(passwd -S cloudandbear | awk '{print $2}')" = P ]; check "nalog sada ima lozinku (P)" $?
printf 'Druga-Lozinka2\n' | PKEXEC_UID=$uid /usr/lib/cloudandbear/set-password 2> /dev/null; [ $? = 3 ]; check "druga lozinka se odbija" $?
usermod -p '!' cloudandbear

echo "== lintian"
if apt-get install -y -qq lintian > /dev/null 2>&1; then
  # dir-or-file-in-opt se očekuje (samostalan .NET program u /opt, ima ih po jedan za svaki fajl): samo se broji
  lintian --tag-display-limit 0 /tmp/new.deb > /tmp/lintian.txt 2>&1
  echo "      dir-or-file-in-opt: $(grep -c dir-or-file-in-opt /tmp/lintian.txt) (očekivano)"
  grep -v dir-or-file-in-opt /tmp/lintian.txt | sed 's/^/      /' | head -40
else
  echo "      (lintian nije instaliran)"
fi

echo "== uklanjanje i purge"
mkdir -p /var/lib/cloudandbear && echo '{}' > /var/lib/cloudandbear/settings.json
apt-get remove -y cloudandbear-desktop > /dev/null 2>&1; check "apt remove prolazi" $?
[ ! -e /opt/cloudandbear-desktop ] && [ ! -e /usr/lib/systemd/system/cloudandbear-desktop.service ]; check "remove: program i servis su uklonjeni" $?
[ ! -L /etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service ]; check "remove: veza servisa je uklonjena" $?
[ -f /var/lib/cloudandbear/settings.json ]; check "remove: stanje aplikacije ostaje" $?
apt-get purge -y cloudandbear-desktop > /dev/null 2>&1; check "apt purge prolazi" $?
[ ! -e /var/lib/cloudandbear ] && [ ! -e /etc/pam.d/cloudandbear-lock ]; check "purge: stanje i PAM fajlovi su obrisani" $?
id cloudandbear > /dev/null 2>&1; check "nalog cloudandbear ostaje posle purge" $?

echo "== nadogradnja sa ranijeg GUI-ja (isto ime paketa, verzija 0.1.x, servis cloudandbear-gui)"
old=/tmp/old
rm -rf $old && mkdir -p $old/DEBIAN $old/opt/cloudandbear-gui $old/usr/lib/systemd/system $old/etc/pam.d
printf 'Package: cloudandbear-desktop\nVersion: 0.1.0+202611150000\nArchitecture: amd64\nMaintainer: x <x@example.com>\nDescription: raniji GUI (proba)\n' > $old/DEBIAN/control
echo '/etc/pam.d/cloudandbear-gui' > $old/DEBIAN/conffiles
printf '#!/bin/sh\nexit 0\n' > $old/opt/cloudandbear-gui/CloudAndBear.Desktop
chmod 755 $old/opt/cloudandbear-gui/CloudAndBear.Desktop
printf '[Unit]\nDescription=raniji GUI\n[Service]\nExecStart=/opt/cloudandbear-gui/CloudAndBear.Desktop\n[Install]\nWantedBy=multi-user.target\n' > $old/usr/lib/systemd/system/cloudandbear-gui.service
echo 'auth required pam_permit.so' > $old/etc/pam.d/cloudandbear-gui
dpkg-deb --root-owner-group -b $old /tmp/old.deb > /dev/null 2>&1
dpkg -i /tmp/old.deb > /dev/null 2>&1; check "raniji paket je instaliran" $?
mkdir -p /etc/systemd/system/multi-user.target.wants
ln -s /usr/lib/systemd/system/cloudandbear-gui.service /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service
mkdir -p /etc/polkit-1/rules.d && echo '// staro' > /etc/polkit-1/rules.d/49-cloudandbear-gui.rules

apt-get install -y /tmp/new.deb /tmp/security.deb /tmp/tools.deb > /tmp/upgrade.log 2>&1; check "apt install nove verzije preko ranije (nadogradnja)" $?
[ "$(dpkg -s cloudandbear-desktop | awk '/^Version:/{print $2}' | cut -c1-5)" = 0.2.0 ]; check "instalirana je verzija 0.2.0" $?
[ ! -e /opt/cloudandbear-gui ]; check "program ranijeg GUI-ja je uklonjen" $?
[ ! -e /usr/lib/systemd/system/cloudandbear-gui.service ]; check "servis ranijeg GUI-ja je uklonjen" $?
[ ! -e /etc/pam.d/cloudandbear-gui ]; check "PAM fajl ranijeg GUI-ja je uklonjen (ostatak conffile-a)" $?
[ ! -e /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service ] && [ ! -L /etc/systemd/system/multi-user.target.wants/cloudandbear-gui.service ]; check "veza ranijeg servisa je uklonjena" $?
[ ! -e /etc/polkit-1/rules.d/49-cloudandbear-gui.rules ]; check "staro polkit pravilo je uklonjeno" $?
[ -L /etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service ]; check "novi servis je uključen (prenos uključenosti)" $?
id cloudandbear > /dev/null 2>&1; check "nalog postoji posle nadogradnje" $?

echo "== zaštita sistema (paket cloudandbear-security)"
dpkg -s cloudandbear-security 2> /dev/null | grep -q '^Status: install ok installed'; check "paket cloudandbear-security je instaliran" $?
for dep in nftables apparmor apparmor-utils apparmor-profiles unattended-upgrades auditd lynis debsums; do
  dpkg -s "$dep" 2> /dev/null | grep -q '^Status: install ok installed'; check "zavisnost $dep je instalirana" $?
done
[ -f /etc/cloudandbear/firewall.nft ] && [ "$(stat -c %a /etc/cloudandbear/firewall.nft)" = 640 ]; check "pravila zaštitnog zida postoje (prava 640)" $?
[ -f /usr/lib/systemd/system/cloudandbear-firewall.service ]; check "servis zaštitnog zida postoji" $?
[ -L /etc/systemd/system/sysinit.target.wants/cloudandbear-firewall.service ]; check "zaštitni zid je uključen pri prvoj instalaciji" $?
[ ! -L /etc/systemd/system/sysinit.target.wants/nftables.service ] && [ ! -L /etc/systemd/system/multi-user.target.wants/nftables.service ]; check "Debianov nftables.service ostaje isključen (njegov flush ruleset bi obrisao Docker pravila)" $?
quiet systemd-analyze verify /usr/lib/systemd/system/cloudandbear-firewall.service; check "systemd-analyze verify nema primedbi na servis zaštitnog zida" $?

echo "== alati (paket cloudandbear-tools)"
dpkg -s cloudandbear-tools 2> /dev/null | grep -q '^Status: install ok installed'; check "paket cloudandbear-tools je instaliran" $?
for dep in fwupd distrobox podman sosreport openscap-scanner ssg-debian systemd-zram-generator systemd-oomd tuned kdump-tools cockpit \
  cockpit-podman cockpit-storaged usbguard firewalld mtr-tiny cups cups-client cups-filters avahi-daemon libnss-mdns xdg-desktop-portal xdg-desktop-portal-gtk selinux-basics selinux-policy-default selinux-utils policycoreutils setools; do
  dpkg -s "$dep" 2> /dev/null | grep -q '^Status: install ok installed'; check "zavisnost $dep je instalirana" $?
done
[ ! -L /etc/systemd/system/multi-user.target.wants/firewalld.service ]; check "firewalld je instaliran, ali isključen (naš zid ostaje jedini)" $?
[ ! -L /etc/systemd/system/multi-user.target.wants/usbguard.service ]; check "usbguard je instaliran, ali isključen (bez pravila blokira USB)" $?
[ "$(cat /etc/tuned/active_profile 2> /dev/null)" = balanced ]; check "tuned: profil balanced" $?
[ -f /etc/systemd/oomd.conf.d/50-cloudandbear.conf ] && [ -f /etc/systemd/system/user.slice.d/50-cloudandbear-oomd.conf ]; check "podešavanje systemd-oomd postoji" $?
grep -q '^kernel.kexec_load_disabled = 0' /etc/sysctl.d/90-cloudandbear-hardening.conf; check "kexec je dozvoljen zbog kdump-a" $?
[ ! -e /sys/fs/selinux/enforce ]; check "SELinux nije aktivan (uključuje se naredbom selinux-activate)" $?
[ -f /etc/systemd/zram-generator.conf ] && grep -q '^zram-size' /etc/systemd/zram-generator.conf; check "zram podešavanje postoji" $?
dpkg -s cloudandbear-desktop 2> /dev/null | grep -q '^Depends:.*cloudandbear-tools'; check "desktop traži cloudandbear-tools (stiže običnom nadogradnjom)" $?
nft_out=$(nft -c -f /etc/cloudandbear/firewall.nft 2>&1); nft_code=$?
if [ "$nft_code" != 0 ] && echo "$nft_out" | grep -qiE 'operation not permitted|permission|netlink|protocol not supported'; then
  echo "SKIP  nft -c: kontejner nema prava za netlink ($nft_out)"
else
  check "pravila zaštitnog zida su sintaksno ispravna (nft -c)" $nft_code
  [ "$nft_code" = 0 ] || echo "$nft_out" | sed 's/^/      /'
fi
grep -q 'policy drop' /etc/cloudandbear/firewall.nft && ! grep -q 'flush ruleset' /etc/cloudandbear/firewall.nft; check "pravila: odbija dolazno i ne briše tuđa pravila" $?
grep -q 'tcp dport 22' /etc/cloudandbear/firewall.nft && ! grep 'tcp dport 22' /etc/cloudandbear/firewall.nft | grep -qvE 'iifname (@home_ifaces|"tailscale0")'; check "pravila: SSH samo sa kućne mreže ili preko Tailscale-a" $?
[ -x /usr/lib/cloudandbear/firewall-zone ] && sh -n /usr/lib/cloudandbear/firewall-zone; check "skripta za kućnu mrežu postoji i sintaksno je ispravna" $?
dispatcher=/usr/lib/NetworkManager/dispatcher.d/50-cloudandbear-firewall
[ -x "$dispatcher" ] && [ "$(stat -c '%U %a' "$dispatcher")" = "root 755" ]; check "NetworkManager dispatcher skripta (root, 755)" $?
# lažni nft i nmcli: u skup ulaze samo adapteri veza sa zonom home, a VPN veza nikad
fake=$(mktemp -d)
cat > "$fake/nft" << 'SH'
#!/bin/sh
[ "$1" = -f ] && cat > "$FAKE_OUT"
exit 0
SH
cat > "$fake/nmcli" << 'SH'
#!/bin/sh
case "$*" in
  *--active*) printf '%s\n' a:802-11-wireless:wlan0 b:802-3-ethernet:eth0 c:vpn:wlan1 d:wireguard:wg0 ;;
  *"uuid b") echo public ;;
  *) echo home ;;
esac
SH
chmod 755 "$fake/nft" "$fake/nmcli"
sed "s|^PATH=.*|PATH=$fake:/usr/bin:/bin|" /usr/lib/cloudandbear/firewall-zone | FAKE_OUT="$fake/out" sh
grep -qx 'add element inet cloudandbear home_ifaces { "wlan0", "wg0" }' "$fake/out"; check "kućni adapteri: samo zona home, bez VPN veze" $?
rm -rf "$fake"
quiet apt-get install -y -qq openssh-server; check "openssh-server (za proveru ojačanog SSH-a)" $?
ssh-keygen -A > /dev/null 2>&1
[ -f /etc/ssh/sshd_config.d/10-cloudandbear.conf ]; check "ojačan SSH: sshd_config.d/10-cloudandbear.conf" $?
sshd -t > /dev/null 2>&1; check "sshd -t prihvata podešavanja" $?
sshd -T 2> /dev/null | grep -qx 'permitrootlogin no' && sshd -T 2> /dev/null | grep -qx 'maxauthtries 3' && sshd -T 2> /dev/null | grep -qx 'x11forwarding no'; check "sshd: bez root prijave, 3 pokušaja, bez X11" $?
sshd -T 2> /dev/null | grep -qx 'passwordauthentication yes'; check "sshd: lozinke ostaju uključene dok se ne postavi ključ" $?
[ -f /etc/sysctl.d/90-cloudandbear-hardening.conf ] && ! grep -q 'unprivileged_userns' /etc/sysctl.d/90-cloudandbear-hardening.conf && ! grep -q 'ip_forward' /etc/sysctl.d/90-cloudandbear-hardening.conf; check "sysctl: postoji, ne dira korisničke prostore imena ni ip_forward" $?
apt-config dump 2> /dev/null | grep -q 'APT::Periodic::Unattended-Upgrade "1"'; check "apt: automatske zakrpe uključene" $?
apt-config dump 2> /dev/null | grep -q 'Unattended-Upgrade::Automatic-Reboot "false"'; check "apt: bez automatskog restarta" $?

[ "$fail" = 0 ] && echo "SVE U REDU" || echo "GRESAKA: $fail"
exit "$fail"
