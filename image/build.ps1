# build.ps1 — pravi ISO na PC-u: image/build.sh u Debian 13 kontejneru (Docker Desktop mora da radi); ISO izlazi u image\out.
# Pre toga objavljuje desktop (dotnet publish, linux-x64) u publish\, jer on ulazi u sliku. Na GitHubu isto radi workflow ISO.
# Upotreba (PowerShell, iz korena repozitorijuma):
#   .\image\build.ps1               # pun ISO (15-30 min)
#   .\image\build.ps1 -CheckOnly    # samo provera spiska paketa
param([string]$Out, [switch]$CheckOnly)
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if (-not $Out) { $Out = Join-Path $PSScriptRoot "out" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
docker info --format "{{.ServerVersion}}" 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Docker ne radi: pokreni Docker Desktop" }
if (-not $CheckOnly) {
  Remove-Item -Recurse -Force (Join-Path $root "publish") -ErrorAction SilentlyContinue
  dotnet publish (Join-Path $root "src\CloudAndBear.Device") -c Release -r linux-x64 --self-contained -o (Join-Path $root "publish")
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish nije uspeo (vidi ispis iznad)" }
}
$check = if ($CheckOnly) { "1" } else { "0" }
# --privileged: live-build koristi chroot i mount; radni folder (/build) ostaje u kontejneru, van Windows fajl-sistema
docker run --rm --privileged --name cab-iso-build -e CHECK_ONLY=$check `
  -v "$($PSScriptRoot):/src:ro" -v "$($root):/repo:ro" -v "$($Out):/out" `
  debian:trixie bash /src/build.sh
if ($LASTEXITCODE -ne 0) { throw "izgradnja nije uspela (vidi ispis iznad)" }
Get-ChildItem $Out | Select-Object Name, @{n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
