# Valida e empacota o Camada Audio para distribuição.
# 1) build + testes (gate), 2) publica o exe single-file em dist/, 3) zip da release.
# Uso: powershell -ExecutionPolicy Bypass -File scripts/package.ps1 [-SkipTests] [-Installer]
param(
    [switch]$SkipTests,
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'CamadaAudio.slnx'

Write-Host '== 1/4 build =='
dotnet build $solution -v minimal
if ($LASTEXITCODE -ne 0) { throw "build falhou ($LASTEXITCODE)" }

if ($SkipTests) {
    Write-Host '== 2/4 testes (pulados por -SkipTests) =='
} else {
    Write-Host '== 2/4 testes =='
    dotnet test $solution --no-build
    if ($LASTEXITCODE -ne 0) { throw "testes falharam ($LASTEXITCODE)" }
}

Write-Host '== 3/4 publish single-file =='
& (Join-Path $root 'build-exe.ps1')
if ($LASTEXITCODE -ne 0) { throw "publish falhou ($LASTEXITCODE)" }

$uiProject = Get-Content (Join-Path $root 'src/CamadaAudio.UI/CamadaAudio.UI.csproj') -Raw
if ($uiProject -notmatch '<Version>([^<]+)</Version>') { throw 'Version nao encontrada no .csproj' }
$version = $Matches[1]
$zipPath = Join-Path $root "dist/CamadaAudio-$version-win-x64.zip"
Write-Host "== 4/4 zip: $zipPath =="
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path (Join-Path $root 'dist/CamadaAudio.exe'), (Join-Path $root 'README.md') -DestinationPath $zipPath
Write-Host "OK: $zipPath ($([math]::Round((Get-Item $zipPath).Length/1MB,1)) MB)"

if ($Installer) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) {
        Write-Warning 'Inno Setup 6 nao encontrado — instalador pulado (instale de https://jrsoftware.org/).'
    } else {
        Write-Host '== instalador Inno Setup =='
        & $iscc (Join-Path $root 'installer/CamadaAudio.iss')
        if ($LASTEXITCODE -ne 0) { throw "ISCC falhou ($LASTEXITCODE)" }
        Write-Host "OK: dist/CamadaAudio-Setup-$version.exe"
    }
}
