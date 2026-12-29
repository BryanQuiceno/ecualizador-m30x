# =======================================
# instalador — INSTALAR el filtro en la salida de la Focusrite
# =======================================
# Uso (PowerShell como administrador):  .\instalar.ps1            instala
#                                       .\instalar.ps1 -SinSalida  para quien no tiene una Focusrite: instala el programa sin ponerlo en ninguna
#                                                                   salida. Después, salidas.ps1 y otra-salida.ps1.
#                                       .\instalar.ps1 -Simular    dice qué haría, sin tocar nada (vale con la anterior)
#
# INVARIANTES:
#  - Antes de cambiar nada se guarda cómo estaba (estado-anterior.json). Reinstalar no lo pisa.
#  - Si algo falla a mitad, se deshace solo llamando a desinstalar.ps1.
#  - Los ejecutables quedan donde solo un administrador puede cambiarlos; los ajustes (números),
#    donde puede escribir el usuario.
# AVISO DE SEGURIDAD: pone DisableProtectedAudioDG = 1, es decir, Windows deja de exigir firma a
# los filtros de audio. Es imprescindible para un filtro sin firmar; desinstalar lo devuelve.

param([switch]$Simular, [switch]$SinSalida)
. "$PSScriptRoot\comun.ps1"
Exigir-Administrador $PSCommandPath $(if ($SinSalida) { '-SinSalida' })

$origen = Join-Path (Split-Path $PSScriptRoot) 'salida'
$ficheros = 'EcualizadorM30x.dll', "$Nombre.exe"
foreach ($f in $ficheros) { if (-not (Test-Path "$origen\$f")) { throw "Falta $f. Ejecuta antes construir.cmd." } }

$id = if (-not $SinSalida) { Buscar-Salida }
$fx = "$Salidas\$id\FxProperties"
$hayFx = $id -and (Test-Path "HKLM:\$fx")
# Lo que se devuelve al desinstalar es lo anotado la primera vez: no puede cambiar de salida después.
if ($id -and (Test-Path $Previo) -and (Get-Content $Previo -Raw -Encoding UTF8 | ConvertFrom-Json).salida -ne $id) { throw 'Ya se instaló con otra salida o sin ninguna. Para añadir esta: otra-salida.ps1.' }
$puesto = if ($hayFx) { (Get-Item "HKLM:\$fx").GetValue($ValorFiltro) }
if ($puesto -and $puesto -ne $Clsid) { throw "La Focusrite ya tiene otro filtro ($puesto). No lo piso." }
$ajenos = if ($hayFx) { @($ValoresModernos | Where-Object { (Get-Item "HKLM:\$fx").GetValue($_) }) }
if ($ajenos) { throw "El driver de la Focusrite trae filtros propios ($ajenos): Windows ignoraría el nuestro." }
Write-Host $(if ($id) { "Salida: $Aparato  $id" } else { 'Sin salida: se elige después con otra-salida.ps1.' })

try {
    Hacer "Crear $Programa y guardar el estado anterior" {
        New-Item -ItemType Directory -Force $Programa | Out-Null
        if (-not (Test-Path $Previo)) {
            [ordered]@{
                salida = $id; habiaFx = $hayFx
                titulo = if ($hayFx) { (Get-Item "HKLM:\$fx").GetValue($ValorTitulo) } else { $null }
                proteccion = (Get-Item "HKLM:\$Audio").GetValue('DisableProtectedAudioDG')
            } | ConvertTo-Json | Set-Content $Previo -Encoding UTF8
        }
    }
    Hacer 'Cerrar la ventana si está abierta' { Cerrar-Ventana }
    Hacer 'Parar el sonido un momento' { Stop-Service AudioEndpointBuilder -Force }
    Hacer 'Copiar el filtro, la ventana y el desinstalador' {
        foreach ($f in $ficheros) { Copy-Item "$origen\$f" $Programa -Force }
        Copy-Item "$PSScriptRoot\comun.ps1", "$PSScriptRoot\desinstalar.ps1", "$PSScriptRoot\..\LICENSE" $Programa -Force
    }
    Hacer "Crear $Datos, donde el usuario puede cambiar los ajustes" {
        New-Item -ItemType Directory -Force $Datos | Out-Null
        & icacls.exe $Datos /grant '*S-1-5-32-545:(OI)(CI)M' /q | Out-Null
        if ($LASTEXITCODE) { throw 'icacls no pudo dar permiso a la carpeta de ajustes.' }
        if (-not (Test-Path "$Datos\ajuste.txt")) { Copy-Item "$PSScriptRoot\ajuste-inicial.txt" "$Datos\ajuste.txt" }
    }
    Hacer 'Registrar el filtro en Windows' {
        $p = Start-Process regsvr32.exe -ArgumentList '/s', "`"$Programa\EcualizadorM30x.dll`"" -Wait -PassThru
        if ($p.ExitCode) { throw "regsvr32 devolvió $($p.ExitCode)." }
    }
    Hacer 'Desactivar la exigencia de firma para filtros de audio (DisableProtectedAudioDG = 1)' {
        Set-ItemProperty "HKLM:\$Audio" DisableProtectedAudioDG 1 -Type DWord
    }
    if ($id) { Hacer 'Asignar el filtro a la salida de la Focusrite' {
        [ClaveProtegida]::Escribir($fx, $ValorTitulo, $Nombre, $false)
        [ClaveProtegida]::Escribir($fx, $ValorFiltro, $Clsid, $false)
    } }
    Hacer 'Crear el acceso del menú Inicio y la entrada en Aplicaciones instaladas' {
        $enlace = (New-Object -ComObject WScript.Shell).CreateShortcut($Acceso)
        $enlace.TargetPath = "$Programa\$Nombre.exe"; $enlace.WorkingDirectory = $Programa; $enlace.Save()
        New-Item $Desinst -Force | Out-Null
        Set-ItemProperty $Desinst DisplayName $Nombre
        Set-ItemProperty $Desinst DisplayVersion '1.0'
        Set-ItemProperty $Desinst UninstallString "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$Programa\desinstalar.ps1`""
        Set-ItemProperty $Desinst NoModify 1 -Type DWord
        Set-ItemProperty $Desinst NoRepair 1 -Type DWord
    }
    Hacer 'Volver a encender el sonido' { Reiniciar-Sonido }
    if ($id) { Hacer 'Comprobar que el motor de sonido carga el filtro' {
        if ((Get-Service Audiosrv).Status -ne 'Running') { throw 'El servicio de sonido no arrancó.' }
        # Solo lo carga mientras suena algo: suena un aviso de Windows y se mira varias veces.
        $aviso = New-Object Media.SoundPlayer "$env:windir\Media\Alarm01.wav"
        $aviso.Play()
        $cargado = $false
        for ($i = 0; $i -lt 20 -and -not $cargado; $i++) {
            Start-Sleep -Milliseconds 250
            $cargado = [bool](Get-Process audiodg -ErrorAction SilentlyContinue | ForEach-Object { $_.Modules } | Where-Object ModuleName -eq 'EcualizadorM30x.dll')
        }
        $aviso.Stop()
        if (-not $cargado) { throw 'Windows no carga el filtro. ¿Es la Focusrite la salida predeterminada?' }
        Write-Host '  CARGADO: el filtro está funcionando.' -ForegroundColor Green
    } } else { Write-Host '  Falta ponerlo en una salida: .\salidas.ps1 dice cuáles hay.' }
} catch {
    Write-Warning "Ha fallado: $($_.Exception.Message)"
    if (-not $Simular -and (Test-Path $Previo)) { Write-Warning 'Deshago los cambios.'; & "$PSScriptRoot\desinstalar.ps1" }
    exit 1
}
if ($Simular) { Write-Host 'Simulacro terminado: no se ha cambiado nada.' }
