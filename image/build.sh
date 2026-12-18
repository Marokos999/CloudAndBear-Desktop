#!/bin/bash
# build.sh — pravi CloudAndBear (zasnovano na Debianu 13) live ISO pomoću live-build.
# Pokreće se UNUTAR Debian kontejnera (image/build.ps1 ili workflow ISO): live-build traži Linux fajl-sistem (chroot, linkovi),
# ne Windows folder.
# Ulaz: /src = folder image/, /repo = koren repozitorijuma sa već objavljenim programom (publish/), oba samo za čitanje;
# izlaz: /out/cloudandbear-debian.iso
# Pravilo: nikakvih drugih GUI-a (nema desktop okruženja, X11, menadžera prijave ni grafičkog instalatera); u slici je samo
# CloudAndBear Desktop.
set -euo pipefail
src=${SRC:-/src}
repo=${REPO:-/repo}
out=${OUT:-/out}
work=/build
export DEBIAN_FRONTEND=noninteractive

echo "== alati za izgradnju"
apt-get update -qq
apt-get install -y -qq live-build debootstrap xorriso squashfs-tools mtools dosfstools syslinux syslinux-common isolinux \
  grub-pc-bin grub-efi-amd64-bin ca-certificates cpio nftables > /dev/null

rm -rf "$work"
mkdir -p "$work" "$out"
cd "$work"

echo "== lb config"
lb config \
  --distribution trixie \
  --architectures amd64 \
  --archive-areas "main contrib non-free-firmware" \
  --binary-images iso-hybrid \
  --bootloaders "syslinux,grub-efi" \
  --debian-installer live \
  --debian-installer-gui false \
  --apt-recommends false \
  --security true --updates true \
  --iso-application "CloudAndBear Linux" \
  --iso-publisher "CloudAndBear; https://github.com/Marokos999/CloudAndBear-Desktop" \
  --iso-volume "CLOUDANDBEAR" \
  --image-name cloudandbear \
  --bootappend-live "boot=live components quiet"

# naša konfiguracija preko one koju je napravio lb config; Windows može da ostavi CRLF, pa se uklanja
cp -a "$src/config-overlay/." config/
find config -type f -exec sed -i 's/\r$//' {} +
find config/hooks -type f -name '*.chroot' -exec chmod +x {} + 2> /dev/null || true

# Desktop ulazi u sliku kao paket cloudandbear-desktop (.deb), isti koji ide u apt repozitorijum (package/build-deb.sh).
# live-build sam instalira sve iz config/packages.chroot (imena moraju da završavaju na _amd64.deb), zavisnosti paketa
# povlači iz Debiana, a postinst paketa pravi nalog cloudandbear i uključuje servis. Preporučeni paketi se ne instaliraju
# (--apt-recommends false), pa su u spisku paketa. Paket se pravi tek posle prethodnih naredbi: one menjaju fajlove u
# config/, a binarni se ne diraju.
if [ "${CHECK_ONLY:-0}" != "1" ]; then
  echo "== desktop: paket cloudandbear-desktop (iz publish/)"
  [ -f "$repo/publish/CloudAndBear.Device" ] || { echo "NEMA $repo/publish/CloudAndBear.Device: prvo dotnet publish (vidi build.ps1 ili workflow)"; exit 1; }
  mkdir -p config/packages.chroot
  OUT="$PWD/config/packages.chroot" bash "$repo/package/build-deb.sh" ${DESKTOP_VERSION:+"$DESKTOP_VERSION"}

  # zaštita: paket cloudandbear-security (zaštitni zid, SSH, sysctl, zakrpe, AppArmor); desktop ga traži kao zavisnost
  echo "== zaštita: paket cloudandbear-security"
  OUT="$PWD/config/packages.chroot" bash "$repo/package/build-security-deb.sh" ${SECURITY_VERSION:+"$SECURITY_VERSION"}

  # alati: paket cloudandbear-tools (fwupd, distrobox, sosreport, openscap, zram); desktop ga traži kao zavisnost
  echo "== alati: paket cloudandbear-tools"
  OUT="$PWD/config/packages.chroot" bash "$repo/package/build-tools-deb.sh" ${TOOLS_VERSION:+"$TOOLS_VERSION"}
fi

# sintaksa pravila zaštitnog zida (nft -c ništa ne menja); bez prava za netlink u okruženju samo upozorenje, a prava greška prekida
if [ "${CHECK_ONLY:-0}" != "1" ]; then
  echo "== provera pravila zaštitnog zida (nft -c)"
  if nft_out=$(nft -c -f "$repo/deploy/security/cloudandbear-firewall.nft" 2>&1); then
    echo "OK    pravila zaštitnog zida su ispravna"
  elif echo "$nft_out" | grep -qiE 'operation not permitted|permission|netlink|protocol not supported'; then
    echo "UPOZORENJE: pravila zaštitnog zida nisu proverena (nema prava za nft u ovom okruženju): $nft_out"
  else
    echo "FAIL  pravila zaštitnog zida: $nft_out"
    exit 1
  fi
fi

echo "== provera spiska paketa (svaki mora da postoji u trixie)"
sed -i 's/^Components: main$/Components: main contrib non-free-firmware/' /etc/apt/sources.list.d/debian.sources 2> /dev/null || true
apt-get update -qq
missing=0
while read -r p; do
  [ -n "$p" ] || continue
  apt-cache show "$p" > /dev/null 2>&1 || { echo "NEMA paketa: $p"; missing=1; }
done < <(grep -hvE '^\s*(#|$)' config/package-lists/*.list.chroot)
[ "$missing" -eq 0 ] || { echo "ispravi image/config-overlay/package-lists pa ponovi"; exit 1; }
[ "${CHECK_ONLY:-0}" = "1" ] && { echo "== spisak paketa je ispravan (CHECK_ONLY)"; exit 0; }

echo "== lb build (traje 15-30 min)"
lb build 2>&1 | tee build.log
iso=$(ls ./*.iso 2> /dev/null | head -n 1)
[ -n "$iso" ] || { echo "ISO nije napravljen, vidi $work/build.log"; exit 1; }

echo "== provera: desktop, servis i ispravke u slici"
bad=0
need() { # opis, naredba koja mora da uspe
  local what=$1
  shift
  if "$@" > /dev/null 2>&1; then echo "OK    $what"; else echo "FAIL  $what"; bad=1; fi
}
need "paket cloudandbear-desktop je instaliran" grep -q '^Package: cloudandbear-desktop$' chroot/var/lib/dpkg/status
need "program desktopa" test -x chroot/opt/cloudandbear-desktop/CloudAndBear.Device
need "servis cloudandbear-desktop je uključen" test -L chroot/etc/systemd/system/multi-user.target.wants/cloudandbear-desktop.service
need "nalog cloudandbear" grep -q '^cloudandbear:' chroot/etc/passwd
for g in video input render audio; do
  need "nalog je u grupi $g" grep -qE "^$g:.*[:,]cloudandbear(,|\$)" chroot/etc/group
done
need "sistemski nalog nije u grupi docker" sh -c '! grep -qE "^docker:.*[:,]cloudandbear(,|$)" chroot/etc/group'
need "PAM za sesiju" test -f chroot/etc/pam.d/cloudandbear-desktop
need "PAM za zaključani ekran" test -f chroot/etc/pam.d/cloudandbear-lock
need "polkit pravilo" test -f chroot/usr/share/polkit-1/rules.d/49-cloudandbear-desktop.rules
need "polkit akcija za lozinku" test -f chroot/usr/share/polkit-1/actions/org.cloudandbear.setpassword.policy
need "skripta za lozinku" test -x chroot/usr/lib/cloudandbear/set-password
need "pkexec" test -x chroot/usr/bin/pkexec
need "amixer (zvuk)" test -x chroot/usr/bin/amixer
need "nmcli (mreža)" test -x chroot/usr/bin/nmcli
need "font DejaVu Sans Mono (terminal)" test -f chroot/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf
need "debian.sources za instalirani sistem" test -f chroot/usr/share/cloudandbear/debian.sources
need "cloudandbear.sources za instalirani sistem" test -f chroot/usr/share/cloudandbear/cloudandbear.sources
if [ -f "$src/config-overlay/includes.chroot/usr/share/keyrings/cloudandbear.asc" ]; then
  need "javni ključ našeg apt repozitorijuma" test -f chroot/usr/share/keyrings/cloudandbear.asc
else
  echo "UPOZORENJE: nema javnog ključa apt repozitorijuma (package/make-apt-key.sh): instalirani sistem neće imati naš apt izvor"
fi
need "console-setup je naš (Lat2)" grep -q '^CODESET="Lat2"' chroot/etc/default/console-setup
need "grub.d/cloudandbear.cfg" test -f chroot/etc/default/grub.d/cloudandbear.cfg
# zaštita sistema
need "paket cloudandbear-security je instaliran" grep -q '^Package: cloudandbear-security$' chroot/var/lib/dpkg/status
need "zaštitni zid: pravila" test -f chroot/etc/cloudandbear/firewall.nft
need "zaštitni zid je uključen" test -L chroot/etc/systemd/system/sysinit.target.wants/cloudandbear-firewall.service
need "ojačan SSH (sshd_config.d)" test -f chroot/etc/ssh/sshd_config.d/10-cloudandbear.conf
need "sysctl ojačavanje" test -f chroot/etc/sysctl.d/90-cloudandbear-hardening.conf
need "automatske zakrpe (apt.conf.d)" test -f chroot/etc/apt/apt.conf.d/52cloudandbear-security
need "dnevnik ostaje posle restarta" test -f chroot/usr/lib/systemd/journald.conf.d/50-cloudandbear.conf
need "pravila za auditd" test -f chroot/etc/audit/rules.d/50-cloudandbear.rules
need "AppArmor profili za root skripte" test -f chroot/etc/apparmor.d/cloudandbear-helpers
need "šifrovan disk se otključava pri dizanju (cryptsetup-initramfs)" grep -q "^Package: cryptsetup-initramfs$" chroot/var/lib/dpkg/status
for pkg in nftables apparmor apparmor-utils apparmor-profiles unattended-upgrades auditd lynis debsums; do
  need "paket $pkg je u slici" grep -q "^Package: $pkg\$" chroot/var/lib/dpkg/status
done
# alati (paket cloudandbear-tools)
need "paket cloudandbear-tools je instaliran" grep -q '^Package: cloudandbear-tools$' chroot/var/lib/dpkg/status
need "zram podešavanje" test -f chroot/etc/systemd/zram-generator.conf
for pkg in fwupd distrobox sosreport openscap-scanner ssg-debian systemd-zram-generator systemd-oomd tuned kdump-tools cockpit \
  cockpit-podman cockpit-storaged usbguard firewalld selinux-basics selinux-policy-default selinux-utils policycoreutils setools; do
  need "paket $pkg je u slici" grep -q "^Package: $pkg\$" chroot/var/lib/dpkg/status
done
# potpisani lanac pokretača za Secure Boot: live-build u koraku grub-efi može da ukloni ove pakete iz chroot-a posle pravljenja
# slike, pa se gleda i spisak paketa slike (binary/live/filesystem.packages); samo upozorenje, jer tačan naziv fajla nije proveren
for pkg in shim-signed grub-efi-amd64-signed; do
  if grep -q "^Package: $pkg\$" chroot/var/lib/dpkg/status || grep -qE "^$pkg(:amd64)?[[:space:]]" binary/live/filesystem.packages 2> /dev/null; then
    echo "OK    paket $pkg je u slici (Secure Boot)"
  else
    echo "UPOZORENJE: paket $pkg NIJE nađen u slici: instalirani sistem neće imati potpisan pokretač"
  fi
done
[ "$bad" -eq 0 ] || { echo "slika nije ispravna (vidi FAIL iznad)"; exit 1; }
# PowerShell i oh-my-posh su dodatak (hook 0300 ne prekida izgradnju), pa se samo javlja da li su u slici
# (pwsh je apsolutna veza u /opt, pa se proverava sama veza: ona se van chroot-a ne razrešava)
[ -L chroot/usr/bin/pwsh ] || [ -f chroot/usr/bin/pwsh ] && echo "pwsh: u slici" || echo "UPOZORENJE: pwsh NIJE u slici (vidi UPOZORENJE [0300 powershell] u logu)"
[ -x chroot/usr/local/bin/oh-my-posh ] && echo "oh-my-posh: u slici" || echo "UPOZORENJE: oh-my-posh NIJE u slici (vidi UPOZORENJE [0300 powershell] u logu)"
# preseed mora da bude u initrd-u instalatera, inače se instalacija vraća na "debian" i bez sudo grupe
if ! find binary/install -name 'initrd.gz' -exec sh -c 'zcat "$1" | cpio -t 2> /dev/null | grep -qE "^(\./)?preseed\.cfg$"' _ {} \; -print | grep -q .; then
  echo "UPOZORENJE: preseed.cfg nije nađen u initrd-u instalatera (binary/install)"
fi
cp -v "$iso" "$out/cloudandbear-debian.iso"
cp -v build.log "$out/cloudandbear-debian.build.log"
(cd "$out" && sha256sum cloudandbear-debian.iso | tee cloudandbear-debian.iso.sha256)
echo "== spisak paketa u slici (provera da nema GUI-ja)"
grep -E '^Package: ' chroot/var/lib/dpkg/status | sed 's/^Package: //' | sort > "$out/cloudandbear-debian.packages.txt" || true
wc -l "$out/cloudandbear-debian.packages.txt" 2> /dev/null || true
