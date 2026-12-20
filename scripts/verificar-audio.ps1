# Verifica dispositivos de áudio e drivers necessários para o CamadaAudio.
# Uso: powershell -ExecutionPolicy Bypass -File scripts\verificar-audio.ps1
$ErrorActionPreference = 'SilentlyContinue'

Write-Host "=== CamadaAudio - verificacao de ambiente ===" -ForegroundColor Yellow

$endpoints = Get-PnpDevice -Class AudioEndpoint -Status OK
$inputs = $endpoints | Where-Object { $_.FriendlyName -match 'Microfone|Microphone|CABLE Output|Voicemeeter In|Line In' }
$outputs = $endpoints | Where-Object { $_.FriendlyName -match 'Alto-falantes|Speaker|Headphone|Fone|CABLE Input|Voicemeeter Out|SAIDA|Saída' }

Write-Host "`nEntradas de captura (microfones/retornos):" -ForegroundColor Cyan
if ($inputs) { $inputs | ForEach-Object { Write-Host "  [OK] $($_.FriendlyName)" } } else { Write-Host "  NENHUMA encontrada!" -ForegroundColor Red }

Write-Host "`nSaidas de reproducao:" -ForegroundColor Cyan
if ($outputs) { $outputs | ForEach-Object { Write-Host "  [OK] $($_.FriendlyName)" } } else { Write-Host "  NENHUMA encontrada!" -ForegroundColor Red }

Write-Host "`nDrivers virtuais (transmissao para Discord/jogos):" -ForegroundColor Cyan
$virtual = Get-PnpDevice | Where-Object { $_.FriendlyName -match 'VB-Audio|CABLE|Voicemeeter' -and $_.Status -eq 'OK' }
if ($virtual) {
    $virtual | Select-Object -First 8 | ForEach-Object { Write-Host "  [OK] $($_.FriendlyName)" }
    Write-Host "  -> VB-CABLE/Voicemeeter disponivel. Use 'CABLE Input' como saida de Transmissao." -ForegroundColor Green
} else {
    Write-Host "  [!] Nenhum cabo virtual encontrado." -ForegroundColor Yellow
    Write-Host "  -> Para enviar audio a Discord/jogos, instale o VB-CABLE:" -ForegroundColor Yellow
    Write-Host "     https://vb-audio.com/Cable/ (executar instalador como administrador + reiniciar)" -ForegroundColor Yellow
}

Write-Host "`nRuntime .NET (so necessario se NAO usar o CamadaAudio.exe self-contained):" -ForegroundColor Cyan
$runtimes = dotnet --list-runtimes 2>$null | Select-String 'WindowsDesktop.App 11'
if ($runtimes) { Write-Host "  [OK] $runtimes" } else { Write-Host "  [!] .NET Desktop Runtime 11 nao encontrado (ok se usar dist\CamadaAudio.exe)" -ForegroundColor Yellow }

Write-Host "`nFim da verificacao." -ForegroundColor Yellow
