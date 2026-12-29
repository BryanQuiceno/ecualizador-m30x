# =======================================
# instalador — DESINSTALAR y dejar Windows como estaba
# =======================================
# Uso (PowerShell como administrador):  .\desinstalar.ps1 [-Simular]
#
# INVARIANTE: devuelve lo que dice estado-anterior.json, incluida la exigencia de firma. Cada paso
# va por su cuenta: si uno falla se avisa y se sigue, para no dejar el PC sin sonido a medias.
# Conserva los ajustes y perfiles de la carpeta de datos.

param([switch]$Simular)
. "$PSScriptRoot\comun.ps1"
Exigir-Administrador $PSCommandPath

if (-not (Test-Path $Previo)) {
    if ($Simular) { Write-Host 'No está instalado: no hay nada que deshacer.'; exit 0 }
    throw "No encuentro $Previo. Sin él no sé cómo estaba antes."
}
$antes = Get-Content $Previo -Raw -Encoding UTF8 | ConvertFrom-Json
$fx = "$Salidas\$($antes.salida)\FxProperties"
$script:fallos = 0
function Intentar([string]$Que, [scriptblock]$Accion) {
    try { Hacer $Que $Accion } catch { $script:fallos++; Write-Warning "${Que}: $($_.Exception.Message)" }
}

Intentar 'Quitar el filtro de la Focusrite' {
    if (-not (Test-Path "HKLM:\$fx")) { return }
    $clave = Get-Item "HKLM:\$fx"
    if ($clave.GetValue($ValorFiltro) -eq $Clsid) { [ClaveProtegida]::QuitarValor($fx, $ValorFiltro) }
    if ($clave.GetValue($ValorTitulo) -eq $Nombre) {
        if ($antes.titulo) { [ClaveProtegida]::Escribir($fx, $ValorTitulo, $antes.titulo, $false) } else { [ClaveProtegida]::QuitarValor($fx, $ValorTitulo) }
    }
    $clave = Get-Item "HKLM:\$fx"
    if (-not $antes.habiaFx -and $clave.ValueCount -eq 0 -and $clave.SubKeyCount -eq 0) { [ClaveProtegida]::QuitarClave($fx) }
}
foreach ($otra in Leer-OtrasSalidas) { Intentar "Quitar el filtro de $($otra.nombre)" { Devolver-Salida $otra } }
Intentar 'Devolver la exigencia de firma para filtros de audio' {
    if ($null -eq $antes.proteccion) { Remove-ItemProperty "HKLM:\$Audio" DisableProtectedAudioDG -ErrorAction SilentlyContinue }
    else { Set-ItemProperty "HKLM:\$Audio" DisableProtectedAudioDG $antes.proteccion -Type DWord }
}
Intentar 'Cerrar la ventana si está abierta' { Cerrar-Ventana }
Intentar 'Quitar «Abrir con Windows»' {
    foreach ($k in 'Run', 'Explorer\StartupApproved\Run') { Remove-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\$k" $Nombre -ErrorAction SilentlyContinue }
}
Intentar 'Parar el sonido un momento' { Stop-Service AudioEndpointBuilder -Force }
Intentar 'Borrar el registro del filtro' {
    if (Test-Path "$Programa\EcualizadorM30x.dll") {
        $p = Start-Process regsvr32.exe -ArgumentList '/u', '/s', "`"$Programa\EcualizadorM30x.dll`"" -Wait -PassThru
        if ($p.ExitCode) { throw "regsvr32 devolvió $($p.ExitCode)." }
    }
}
Intentar 'Volver a encender el sonido' { Reiniciar-Sonido }
Intentar 'Quitar el acceso del menú Inicio y la entrada de Aplicaciones' {
    if (Test-Path $Acceso) { Remove-Item $Acceso }
    if (Test-Path $Desinst) { Remove-Item $Desinst }
}
if ($script:fallos) { Write-Warning "$script:fallos pasos fallaron; conservo $Programa para poder repetirlo."; exit 1 }
Intentar "Borrar los programas de $Programa" {
    foreach ($f in 'EcualizadorM30x.dll', "$Nombre.exe", 'LICENSE', 'comun.ps1', 'desinstalar.ps1', 'estado-anterior.json', 'otras-salidas.json') {
        if (Test-Path "$Programa\$f") { Remove-Item "$Programa\$f" }
    }
    if (-not (Get-ChildItem $Programa)) { Remove-Item $Programa }
}
if (-not $Simular) { Write-Host "Desinstalado. Tus perfiles siguen en $Datos." }
