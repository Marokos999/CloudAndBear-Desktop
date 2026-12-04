#!/bin/bash
# build-repo.sh — pravi apt repozitorijum (običan folder, spreman za bilo koji web server) od paketa u package/out.
#   bash package/build-repo.sh [izlazni-folder]          # podrazumevano package/repo
# Potpisivanje: APT_SIGNING_KEY je ID (ili otisak) tajnog GPG ključa iz GNUPGHOME-a (ili iz ~/.gnupg).
# Bez njega repozitorijum je nepotpisan i klijent ga sme da koristi samo sa [trusted=yes] (samo za probu).
# Izlaz: pool/main/*.deb, dists/trixie/{Release,InRelease,Release.gpg,main/binary-amd64/Packages*} i cloudandbear.gpg (javni ključ).
# Treba: apt-ftparchive (paket apt-utils), gzip, xz, curl za PREVIOUS_REPO_URL, a za potpis gpg.
# Čuvaju se poslednje 3 verzije svakog paketa (KEEP): nove iz package/out, ranije iz postojećeg izlaznog foldera i, ako je
# zadato, iz već objavljenog repozitorijuma (PREVIOUS_REPO_URL, adresa njegovog korena). Na uređaju se starija verzija
# vraća sa "sudo apt install IME=VERZIJA" (verzije pokazuje "apt-cache policy IME").
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
repo=${1:-$here/repo}
in=${OUT:-$here/out}
dist=trixie
comp=main
arch=amd64

command -v apt-ftparchive > /dev/null || { echo "treba apt-ftparchive (paket apt-utils)"; exit 1; }
ls "$in"/*.deb > /dev/null 2>&1 || { echo "nema paketa u $in: prvo build-deb.sh"; exit 1; }

keep=${KEEP:-3}

# kandidati se skupljaju na jednom mestu; novi paketi se kopiraju poslednji, pa pri istom imenu fajla pobeđuju
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

if [ -n "${PREVIOUS_REPO_URL:-}" ]; then
  url=${PREVIOUS_REPO_URL%/}
  # svaka greška osim "nema ga" prekida: inače bi objava tiho obrisala ranije verzije
  code=$(curl -sSL -o "$stage/Packages" -w '%{http_code}' "$url/dists/$dist/$comp/binary-$arch/Packages") \
    || { echo "ne mogu da pročitam objavljeni repozitorijum $url"; exit 1; }
  case $code in
    200 | 000)   # 000: file:// (za probu)
      awk '/^Filename: /{f=$2} /^SHA256: /{s=$2} /^$/{if (f != "") print s, f; f = s = ""} END {if (f != "") print s, f}' \
        "$stage/Packages" > "$stage/previous"
      while read -r sum path; do
        [[ $path =~ ^pool/$comp/[A-Za-z0-9._+~-]+\.deb$ ]] || { echo "neočekivan red u objavljenom spisku: $sum $path"; exit 1; }
        curl -sSfL -o "$stage/${path##*/}" "$url/${path//+/%2B}"
        echo "$sum  $stage/${path##*/}" | sha256sum -c --quiet
        echo "preuzet iz objavljenog: ${path##*/}"
      done < "$stage/previous"
      ;;
    404) echo "objavljenog repozitorijuma još nema: $url" ;;
    *) echo "objavljeni repozitorijum $url vraća HTTP $code"; exit 1 ;;
  esac
fi

for f in "$repo/pool/$comp/"*.deb "$in"/*.deb; do
  if [ -e "$f" ]; then cp "$f" "$stage/"; fi
done

# po imenu paketa ostaju samo najnovije verzije
for name in $(cd "$stage" && printf '%s\n' *.deb | cut -d_ -f1 | sort -u); do
  printf '%s\n' "$stage/${name}_"*.deb | sort -V | head -n -"$keep" | while IFS= read -r old; do rm -f "$old"; done
done

rm -rf "$repo"
mkdir -p "$repo/pool/$comp" "$repo/dists/$dist/$comp/binary-$arch"
cp "$stage"/*.deb "$repo/pool/$comp/"

cd "$repo"
apt-ftparchive packages "pool/$comp" > "dists/$dist/$comp/binary-$arch/Packages"
gzip -9nk "dists/$dist/$comp/binary-$arch/Packages"
xz -9k "dists/$dist/$comp/binary-$arch/Packages"

apt-ftparchive \
  -o APT::FTPArchive::Release::Origin=CloudAndBear \
  -o APT::FTPArchive::Release::Label=CloudAndBear \
  -o APT::FTPArchive::Release::Suite=stable \
  -o APT::FTPArchive::Release::Codename=$dist \
  -o APT::FTPArchive::Release::Architectures=$arch \
  -o APT::FTPArchive::Release::Components=$comp \
  -o APT::FTPArchive::Release::Description="CloudAndBear Linux paketi" \
  release "dists/$dist" > "dists/$dist/Release"

if [ -n "${APT_SIGNING_KEY:-}" ]; then
  gpg --batch --yes --default-key "$APT_SIGNING_KEY" --digest-algo SHA512 --clearsign -o "dists/$dist/InRelease" "dists/$dist/Release"
  gpg --batch --yes --default-key "$APT_SIGNING_KEY" --digest-algo SHA512 --armor --detach-sign -o "dists/$dist/Release.gpg" "dists/$dist/Release"
  gpg --batch --yes --export "$APT_SIGNING_KEY" > cloudandbear.gpg   # javni ključ (binarni, za Signed-By=)
  echo "repozitorijum je POTPISAN ključem $APT_SIGNING_KEY"
else
  echo "UPOZORENJE: repozitorijum NIJE potpisan (nema APT_SIGNING_KEY); klijenti ga mogu koristiti samo sa [trusted=yes]"
fi

echo "== sadržaj"
find . -type f | sort | sed 's/^\.\///'
