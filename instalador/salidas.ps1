# =======================================
# instalador — QUÉ SALIDAS DE SONIDO HAY, con el identificador que pide otra-salida.ps1 (solo lee)
# =======================================
# Uso:  .\salidas.ps1

. "$PSScriptRoot\comun.ps1"
Get-ChildItem "HKLM:\$Salidas" | Where-Object { $_.GetValue('DeviceState') -eq 1 } | ForEach-Object {
    $ficha = Get-ItemProperty "$($_.PSPath)\Properties"
    $fx = Get-Item "$($_.PSPath)\FxProperties" -ErrorAction SilentlyContinue
    $puesto = if ($fx) { $fx.GetValue($ValorFiltro) }
    [pscustomobject]@{
        Salida = "$($ficha.'{a45c254e-df1c-4efd-8020-67d146a850e0},2') ($($ficha.'{b3f8fa53-0004-438e-9003-51a46e139bfc},6'))"
        Filtro = if ($puesto -eq $Clsid) { 'puesto' } elseif ($puesto) { 'lleva otro' } else { 'no' }
        Id     = $_.PSChildName
    }
} | Format-Table -AutoSize -Wrap
