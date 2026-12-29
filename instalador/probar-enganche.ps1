# =======================================
# instalador — PROBAR EN QUÉ PUNTO de la Focusrite carga Windows el filtro (ya instalado)
# =======================================
# Uso (administrador):  .\probar-enganche.ps1 -Reproducir <programa que hace sonar algo por la Focusrite>
#
# Prueba uno a uno los puntos posibles y se queda en el primero que el motor de sonido carga.
# INVARIANTE: nunca queda puesto en dos puntos a la vez (ecualizaría dos veces). Si ninguno
# funciona, desinstala: no se deja bajada la protección de Windows a cambio de nada.

param([Parameter(Mandatory)][string]$Reproducir, [string]$Argumentos = '')
$Simular = $false
. "$PSScriptRoot\comun.ps1"
Exigir-Administrador $PSCommandPath
$fx = "$Salidas\$(Buscar-Salida)\FxProperties"
$E = '{d04e05a6-594b-4fb6-a80d-01af5eed7d1d}'; $M = '{d3993a3f-99c2-4402-b5ec-a92a0367664b}'
$Titulo = '{b725f130-47ef-101a-a5f1-02608c9eebac},10'
$puntos = @(
    @{ que = 'EFX, salida del aparato, con titulo'; n = 7; modos = $true }
    @{ que = 'MFX, tras la mezcla';                 n = 6; modos = $true }
    @{ que = 'GFX, tras la mezcla (antiguo)';       n = 2; modos = $false }
    @{ que = 'SFX, por programa';                   n = 5; modos = $true })

function Limpiar {
    foreach ($n in 7, 6, 5, 2) {
        if ((Get-Item "HKLM:\$fx").GetValue("$E,$n") -eq $Clsid) { [ClaveProtegida]::QuitarValor($fx, "$E,$n"); if ($n -ne 2) { [ClaveProtegida]::QuitarValor($fx, "$M,$n") } }
    }
}
$bueno = $null
foreach ($p in $puntos) {
    try {
        Stop-Service AudioEndpointBuilder -Force
        Limpiar
        if ($p.modos) { [ClaveProtegida]::Escribir($fx, "$M,$($p.n)", $ModoNormal, $true) }
        [ClaveProtegida]::Escribir($fx, "$E,$($p.n)", $Clsid, $false)
        [ClaveProtegida]::Escribir($fx, $Titulo, $Nombre, $false)
    } finally { Reiniciar-Sonido }
    Start-Sleep -Milliseconds 1500
    $s = Start-Process $Reproducir $Argumentos -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 2500
    $cargado = @(Get-Process audiodg -EA SilentlyContinue | ForEach-Object { $_.Modules } | Where-Object ModuleName -eq 'EcualizadorM30x.dll').Count
    [void]$s.WaitForExit(12000)
    "$($p.que): $(if ($cargado) { 'CARGADO' } else { 'no carga' })"
    if ($cargado) { $bueno = $p; break }
}
if ($bueno) { "SE QUEDA EN: $($bueno.que)" }
else {
    'Ninguno carga: desinstalo.'
    Stop-Service AudioEndpointBuilder -Force
    try { Limpiar; [ClaveProtegida]::QuitarValor($fx, $Titulo) } finally { Reiniciar-Sonido }
    & "$PSScriptRoot\desinstalar.ps1"
}
