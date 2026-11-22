# Pokreće sve provere (folder tests/): gradi rešenje, pa svaku proveru po redu, i ispisuje zbir.
#   .\run-checks.ps1              # gradi i pokreće
#   .\run-checks.ps1 -NoBuild     # samo pokreće (već izgrađeno)
# Izlazni kod je 0 samo kad sve prođe. Snimci ekrana provere desktopa idu u snapshots\checks.
param([switch]$NoBuild)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Set-Location $PSScriptRoot

if (-not $NoBuild) {
    dotnet build CloudAndBear.Desktop.slnx -v q --nologo
    if ($LASTEXITCODE -ne 0) { Write-Host 'Build nije uspeo.' -ForegroundColor Red; exit 1 }
}

$checks = @(
    @{ Name = 'Desktop';  Info = 'prozori, prečice, aplikacije, zaključani ekran, prvo pokretanje, podešavanja, pozadina' },
    @{ Name = 'Terminal'; Info = 'emulator terminala' },
    @{ Name = 'Services'; Info = 'Docker i kubectl servisi (lažni Docker API i kubectl)' },
    @{ Name = 'Device';   Info = 'tastatura uređaja i rasporedi' }
)

$failed = 0
$summary = @()
foreach ($check in $checks) {
    $project = "tests/CloudAndBear.Checks.$($check.Name)"
    $output = & dotnet run --no-build --project $project 2>&1 | ForEach-Object { "$_" }
    $exit = $LASTEXITCODE

    $ok = @($output | Where-Object { $_ -match '^OK ' }).Count
    $bad = @($output | Where-Object { $_ -match '^FAIL' })
    $summary += [pscustomobject]@{ Provera = $check.Name; OK = $ok; Neuspelo = $bad.Count; Izlaz = $exit; Sta = $check.Info }

    foreach ($line in $bad) { Write-Host $line -ForegroundColor Red }
    if ($exit -ne 0 -or $bad.Count -gt 0) {
        $failed++
        if ($bad.Count -eq 0) { $output | Select-Object -Last 15 | ForEach-Object { Write-Host $_ -ForegroundColor Red } }
    }
}

Write-Host ''
$summary | Format-Table -AutoSize
if ($failed -eq 0) {
    Write-Host 'SVE U REDU' -ForegroundColor Green
    exit 0
}
Write-Host "Provera koje nisu prošle: $failed" -ForegroundColor Red
exit 1
