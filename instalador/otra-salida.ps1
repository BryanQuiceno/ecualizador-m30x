# =======================================
# instalador — PONER EL FILTRO EN OTRA SALIDA (parlantes en el monitor), con su propio ajuste
# =======================================
# Uso (administrador):  .\otra-salida.ps1 -Id "{...}" [-Simular]     la pone
#                       .\otra-salida.ps1 -Id "{...}" -Quitar        la deja como estaba
# Tiene que ser la salida que está usando Windows, para poder comprobarla. Antes hay que haber instalado y construido.
#
# INVARIANTES:
#  - Se guarda cómo estaba antes de cambiar nada (otras-salidas.json); desinstalar.ps1 también lo devuelve.
#  - Los auriculares siguen con ajuste.txt. Esta salida usa ajuste-{id}.txt y empieza sin cambiar el sonido.
#  - Se comprueba con un barrido a -90 dB, que no se oye y no abre el micrófono. Si no sale lo que dice el ajuste, se deshace solo.
# QUÉ SE PIERDE: Windows ignora nuestro punto de enganche si la salida lleva efectos SFX o MFX. En la del monitor son los
# «Home Theater Effects» de Microsoft (refuerzo de graves, sonoridad...) y en la de la placa los de Realtek y Sonic Studio; quedan fuera mientras esté el filtro.

param([Parameter(Mandatory)][string]$Id, [switch]$Quitar, [switch]$Simular)
. "$PSScriptRoot\comun.ps1"
$yo = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $Simular -and -not $yo.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Hay que abrirlo como administrador.' }

if ($Id -notmatch '^\{[0-9a-fA-F-]{36}\}$') { throw "«$Id» no es un identificador de salida." }
$Id = $Id.ToLowerInvariant()
if (-not (Test-Path $Previo)) { throw 'Primero hay que instalar el ecualizador (instalar.ps1).' }
$fx = "$Salidas\$Id\FxProperties"
if (-not (Test-Path "HKLM:\$Salidas\$Id\Properties")) { throw 'Windows no conoce esa salida.' }
$ficha = Get-ItemProperty "HKLM:\$Salidas\$Id\Properties"
$nombreSalida = "$($ficha.'{a45c254e-df1c-4efd-8020-67d146a850e0},2') ($($ficha.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6'))"
$suAjuste = "$Datos\ajuste-$Id.txt"
$otras = @(Leer-OtrasSalidas)
Write-Host "Salida: $nombreSalida  $Id"

function Guardar-Lista($Lista) { ConvertTo-Json @($Lista) -Depth 4 | Set-Content $OtrasSalidas -Encoding UTF8 }
function Deshacer {
    $esta = $otras | Where-Object id -eq $Id
    if (-not $esta) { throw 'El filtro no está puesto en esa salida.' }
    try { Stop-Service AudioEndpointBuilder -Force; Devolver-Salida $esta } finally { Reiniciar-Sonido }
    Guardar-Lista @($otras | Where-Object id -ne $Id)
    if (Test-Path $suAjuste) { Move-Item $suAjuste "$suAjuste.quitado" -Force }   # por si se vuelve a poner
}
if ($Quitar) { Hacer "Quitar el filtro de $nombreSalida y devolver lo que tenía" { Deshacer }; exit 0 }

$raiz = Split-Path $PSScriptRoot
foreach ($f in 'salida\EcualizadorM30x.dll', 'salida\Ecualizador M30x.exe', '.tmp\medicion.pruebas.exe') { if (-not (Test-Path "$raiz\$f")) { throw "Falta $f. Ejecuta antes construir.cmd." } }
$hay = Get-Item "HKLM:\$fx" -ErrorAction SilentlyContinue
if ($hay -and $hay.GetValue($ValorFiltro) -and $hay.GetValue($ValorFiltro) -ne $Clsid) { throw "Esa salida ya tiene otro filtro ($($hay.GetValue($ValorFiltro))). No lo piso." }
$estorban = @(if ($hay) { $ValoresModernos | Where-Object { $hay.GetValue($_) } })
foreach ($e in $estorban) { if ($hay.GetValueKind($e) -notin 'String', 'MultiString') { throw "El efecto $e no es de los que sé devolver. No toco nada." } }

try {
    Hacer "Guardar cómo estaba ($(@($estorban).Count) efectos de Windows y el título)" {
        if (-not ($otras | Where-Object id -eq $Id)) {
            $valores = @(@($ValorTitulo) + @($ValorFiltro) + $estorban | ForEach-Object { Anotar-Valor $hay $_ })
            $script:otras = @($otras) + @([pscustomobject]@{ id = $Id; nombre = $nombreSalida; valores = $valores })
            Guardar-Lista $script:otras
        }
    }
    Hacer 'Cerrar la ventana si está abierta' { Cerrar-Ventana }
    Hacer 'Parar el sonido un momento' { Stop-Service AudioEndpointBuilder -Force }
    Hacer 'Actualizar el filtro, la ventana y el desinstalador' {
        Copy-Item "$raiz\salida\EcualizadorM30x.dll", "$raiz\salida\$Nombre.exe", "$PSScriptRoot\comun.ps1", "$PSScriptRoot\desinstalar.ps1" $Programa -Force
    }
    Hacer 'Darle su propio ajuste, que empieza sin cambiar el sonido' {
        if (Test-Path "$suAjuste.quitado") { Move-Item "$suAjuste.quitado" $suAjuste }
        if (-not (Test-Path $suAjuste)) { [IO.File]::WriteAllText($suAjuste, "version=3`nnombre-firma=Sin firma`naparato=Sin compensar`nactivo=1`natenuacion=0.00`nsolo=-1`nbandas=0`nfirmas=0`n") }
    }
    Hacer 'Quitar los efectos de Windows en esa salida y poner el filtro' {
        foreach ($e in $estorban) { [ClaveProtegida]::QuitarValor($fx, $e) }
        [ClaveProtegida]::Escribir($fx, $ValorTitulo, $Nombre, $false)
        [ClaveProtegida]::Escribir($fx, $ValorFiltro, $Clsid, $false)
    }
    Hacer 'Volver a encender el sonido' { Reiniciar-Sonido; Start-Sleep -Milliseconds 1500 }
    Hacer 'Comprobar que suena lo que dice SU ajuste, y no el de los auriculares' {
        $dejado = [IO.File]::ReadAllText($suAjuste)
        try {
            [IO.File]::WriteAllText($suAjuste, "version=3`nactivo=1`natenuacion=0.00`nsolo=-1`nbandas=2`nbanda=campana;400.0;1.00;-9.0;12;1`nbanda=campana;3000.0;1.00;5.0;12;1`nfirmas=0`n")
            Start-Sleep -Milliseconds 500
            & "$raiz\.tmp\medicion.pruebas.exe" "$raiz\ventana\presentacion\referencias.csv" $suAjuste $Id | Out-Host
            if ($LASTEXITCODE -eq 2) { throw 'No se pudo comprobar: hay algo sonando, o Windows está usando otra salida.' }
            if ($LASTEXITCODE) {
                Write-Host "  ¿Lo tiene cargado Windows?  $((tasklist /m EcualizadorM30x.dll) -join ' ')"
                throw 'No sale lo que dice el ajuste de esa salida.'
            }
        } finally { [IO.File]::WriteAllText($suAjuste, $dejado) }
        Write-Host "  FUNCIONA en $nombreSalida." -ForegroundColor Green
    }
} catch {
    Write-Warning "Ha fallado: $($_.Exception.Message)"
    if (-not $Simular) { Write-Warning 'Deshago los cambios en esa salida.'; Deshacer }
    exit 1
} finally { if (-not $Simular) { Start-Service Audiosrv -ErrorAction SilentlyContinue } }
if ($Simular) { Write-Host 'Simulacro terminado: no se ha cambiado nada.' }
