# Gera CamadaAudio.exe self-contained single-file.
# Não exige .NET instalado na máquina alvo; na 1ª execução extrai o runtime para %TEMP%\.net e inicia.
# Uso: powershell -ExecutionPolicy Bypass -File build-exe.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'dist'
dotnet publish (Join-Path $root 'src/CamadaAudio.UI/CamadaAudio.UI.csproj') `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeAllContentForSelfExtract=true `
  -o $out -v m
if ($LASTEXITCODE -ne 0) { throw "publish falhou ($LASTEXITCODE)" }
$published = Join-Path $out 'CamadaAudio.UI.exe'
$exe = Join-Path $out 'CamadaAudio.exe'
if (Test-Path $exe) { Remove-Item $exe -Force }
if (-not (Test-Path $published)) { throw "esperava $published" }
Rename-Item $published $exe
$rootExe = Join-Path $root 'CamadaAudio.exe'
Copy-Item $exe $rootExe -Force
Write-Host "OK: $rootExe ($([math]::Round((Get-Item $rootExe).Length/1MB,1)) MB)"
