# Proverava paket cloudandbear-desktop pravim "apt install" u kontejneru debian:trixie (Docker Desktop mora da radi).
#   .\tests\linux\probe-package-docker.ps1            # iz korena repozitorijuma, posle package/build-deb.sh
# Skida sliku debian:trixie i pakete iz Debianovog repozitorijuma (zavisnosti paketa, lintian).
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

if (-not (Get-ChildItem (Join-Path $root 'package\out') -Filter *.deb -ErrorAction SilentlyContinue)) {
    throw 'nema paketa u package\out: prvo package/build-deb.sh'
}
docker version --format '{{.Server.Version}}' | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Docker ne radi: pokreni Docker Desktop' }

docker run --rm `
    -v "$($root)\package\out:/pkg:ro" `
    -v "$($root)\tests\linux:/probe:ro" `
    debian:trixie bash /probe/package-in-container.sh
exit $LASTEXITCODE
