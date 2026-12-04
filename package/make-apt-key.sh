#!/bin/bash
# make-apt-key.sh: jednom pravi GPG ključ za potpis apt repozitorijuma. Pokreće se u WSL-u ili na Linuxu:
#   bash package/make-apt-key.sh /mnt/d/CloudAndBear-kljuc
# Javni ključ ide u repo (image/.../usr/share/keyrings/cloudandbear.asc, sme i treba da se commituje).
# Tajni ključ ide u zadati folder VAN repoa: sadržaj se unosi u GitHub tajnu APT_SIGNING_KEY_PRIVATE. Nema lozinku
# (workflow potpisuje bez nje), pa ga čuvaj kao lozinku i posle unosa ga obriši sa diska (kopija u menadžer lozinki).
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/.." && pwd)
public=$root/image/config-overlay/includes.chroot/usr/share/keyrings/cloudandbear.asc

dir=${1:?"zadaj folder VAN repoa za tajni ključ, npr. /mnt/d/CloudAndBear-kljuc"}
command -v gpg > /dev/null || { echo "treba gpg (paket gnupg)"; exit 1; }
[ ! -e "$public" ] || { echo "javni ključ već postoji: $public (novi ključ bi pokvario nadogradnje na uređajima)"; exit 1; }
mkdir -p "$dir"
dir=$(cd "$dir" && pwd)
case "$dir/" in "$root"/*) echo "folder $dir je unutar repoa: tajni ključ ne sme tamo"; exit 1 ;; esac
private=$dir/cloudandbear-apt-TAJNI.asc
[ ! -e "$private" ] || { echo "već postoji $private"; exit 1; }

# privremeni privezak: ključ ne ostaje u ~/.gnupg
GNUPGHOME=$(mktemp -d)
export GNUPGHOME
trap 'gpgconf --kill all > /dev/null 2>&1 || true; rm -rf "$GNUPGHOME"' EXIT

gpg --batch --quiet --pinentry-mode loopback --passphrase '' \
  --quick-generate-key "CloudAndBear apt repozitorijum <Marokos999@users.noreply.github.com>" ed25519 sign never

(umask 022; mkdir -p "$(dirname "$public")"; gpg --batch --armor --export > "$public")
(umask 077; gpg --batch --pinentry-mode loopback --passphrase '' --armor --export-secret-keys > "$private")

gpg --batch --show-keys --with-fingerprint "$public"
echo "javni ključ (commituj ga):        $public"
echo "tajni ključ (NIKAD u git):        $private"
