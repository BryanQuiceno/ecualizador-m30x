# =======================================
# ventana — PRUEBA DE MANEJO: usa la ventana real como una persona, con el filtro escuchando al lado
# =======================================
# Uso: powershell -File ventana\manejo.pruebas.ps1   (después de construir.cmd; no instala nada)
# La ventana escribe en .tmp\pruebas y `filtro.pruebas.exe --escuchar` mide el sonido que saldría.
# Espera a que nadie toque el PC (10 s) y abre la ventana fuera de la pantalla: un clic o una tecla del usuario en ella estropearía la prueba.
# Los gestos del ratón se prueban en editor.pruebas.cs, para no mover el puntero de quien esté usando el PC.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Name Foto -Namespace W -MemberDefinition @'
[DllImport("user32")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint modo);
[DllImport("user32")] public static extern bool SetProcessDPIAware();
[StructLayout(LayoutKind.Sequential)] public struct Ultima { public uint Tam, Hora; }
[DllImport("user32")] public static extern bool GetLastInputInfo(ref Ultima u);
public static double Quieto() { var u = new Ultima { Tam = 8 }; GetLastInputInfo(ref u); return unchecked((uint)Environment.TickCount - u.Hora) / 1000.0; }
'@ -ReferencedAssemblies System.Drawing
[void][W.Foto]::SetProcessDPIAware()
for ($i = 0; $i -lt 45 -and [W.Foto]::Quieto() -lt 10; $i++) { Start-Sleep 1 }
if ([W.Foto]::Quieto() -lt 10) { 'SIN HACER  alguien está usando el PC'; exit 2 }
$raiz = Split-Path $PSScriptRoot
$carpeta = "$raiz\.tmp\pruebas"
$medidas = "$raiz\.tmp\medidas.txt"
$script:fallos = 0
function Comprobar($bien, $regla) { if ($bien) { "  ok   $regla" } else { $script:fallos++; "FALLO  $regla" } }

[IO.File]::WriteAllText("$carpeta\firmas.txt", '')
[IO.File]::WriteAllText("$carpeta\ajuste.txt", "perfil=Bose QC Ultra`nactivo=1`ngraves=4.5`ncuerpo=2.5`nvoces=-2`ndetalle=6`nbrillo=-4`n")
$oido = Start-Process "$raiz\.tmp\filtro.pruebas.exe" "--escuchar `"$carpeta`" 60" -RedirectStandardOutput $medidas -WindowStyle Hidden -PassThru
$app = Start-Process "$raiz\salida\Ecualizador M30x.exe" "--carpeta `"$carpeta`"" -PassThru
try {
    for ($i = 0; $i -lt 50 -and $app.MainWindowHandle -eq [IntPtr]::Zero; $i++) { Start-Sleep -Milliseconds 200; $app.Refresh() }
    $h = $app.MainWindowHandle
    $v = [Windows.Automation.AutomationElement]::FromHandle($h)
    $v.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Move(-6000, 50)
    $E = [Windows.Automation.AutomationElement]
    function Buscar($texto) {
        $c = New-Object Windows.Automation.PropertyCondition($E::NameProperty, $texto)
        $v.FindAll('Descendants', $c) | Where-Object { $_.Current.ControlType.ProgrammaticName -ne 'ControlType.Text' } | Select-Object -First 1
    }
    function Pulsar($texto) { (Buscar $texto).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 150 }
    function Elegir($texto) { (Buscar $texto).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 150 }
    function Conmutar($texto) { (Buscar $texto).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 150 }
    function Escribir($campo, $valor) { $c = Buscar $campo; $c.SetFocus(); $c.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($valor); (Buscar 'Encendido').SetFocus(); Start-Sleep -Milliseconds 200 }
    function Valor($campo) { (Buscar $campo).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value }
    function Oido { Start-Sleep -Milliseconds 800; $n = (Get-Content $medidas | Select-Object -Last 1) -split ';'; , @([double]::Parse($n[0], [cultureinfo]::InvariantCulture), [double]::Parse($n[1], [cultureinfo]::InvariantCulture)) }
    function Foto($nombre) {
        Start-Sleep -Milliseconds 400
        $r = $v.Current.BoundingRectangle
        $foto = New-Object Drawing.Bitmap([int]$r.Width, [int]$r.Height)
        $g = [Drawing.Graphics]::FromImage($foto); $dc = $g.GetHdc()
        [void][W.Foto]::PrintWindow($h, $dc, 2)
        $g.ReleaseHdc($dc); $foto.Save("$raiz\.tmp\$nombre.png")
    }
    $a = Oido
    Comprobar ([math]::Abs($a[1] - $a[0] - 6) -lt 1) "abre el ajuste de la primera versión como firma y suena Bose: $([math]::Round($a[1]-$a[0],1)) dB"
    Foto 'manejo-inicio'
    Conmutar 'Encendido'; $a = Oido
    Comprobar ([math]::Abs($a[0]) -lt 0.01 -and [math]::Abs($a[1]) -lt 0.01) 'el interruptor apaga: sale el sonido original'
    Conmutar 'Apagado'

    Elegir 'Sin firma'; $a = Oido
    Comprobar ([math]::Abs($a[0]) -lt 0.01 -and [math]::Abs($a[1]) -lt 0.01) 'sin firma suena el original'
    Pulsar 'Añadir banda'
    Escribir 'Frecuencia' '5k'; Escribir 'Ganancia' '8,5'; Escribir 'Q' '2'
    $a = Oido
    Comprobar ([math]::Abs($a[1] - $a[0] - 8.4) -lt 0.5) "escribir 5k, 8,5 y Q 2 se oye: $([math]::Round($a[1]-$a[0],1)) dB"
    Comprobar ((Valor 'Frecuencia') -match '^5[.,]00 kHz$') "la casilla enseña $(Valor 'Frecuencia')"
    Conmutar 'Activa'; $a = Oido
    Comprobar ([math]::Abs($a[1] - $a[0]) -lt 0.05) 'desactivar la banda la quita del sonido'
    Conmutar 'Activa'
    Pulsar 'Añadir banda'; Escribir 'Frecuencia' '1000'; Conmutar 'Oír sola'; $a = Oido
    Comprobar ($a[1] - $a[0] -lt -12) "oír sola deja solo su zona: 5 kHz queda $([math]::Round($a[1]-$a[0],1)) dB por debajo"
    Conmutar 'Oír sola'
    Elegir 'Forma: Corte agudos'; Elegir 'Pendiente: 48'; Escribir 'Frecuencia' '2000'; $a = Oido
    Comprobar ($a[1] - $a[0] -lt -40) "un corte de 48 dB/oct corta: $([math]::Round($a[1]-$a[0],1)) dB"
    Foto 'manejo-corte'
    Pulsar 'Quitar banda'
    Comprobar (@([IO.File]::ReadAllLines("$carpeta\ajuste.txt") -like 'banda=*').Count -eq 1) 'quitar deja una banda'

    Pulsar 'Copiar a B'; Elegir 'Comparar: B'; Pulsar 'Volver a la firma original'; Conmutar 'Igualar volumen'; $enB = Oido
    Elegir 'Comparar: A'; $enA = Oido
    Comprobar ([math]::Abs($enB[1] - $enB[0]) -lt 0.05 -and $enA[1] - $enA[0] -gt 7 -and $enB[0] -lt -1) "A y B con el volumen igualado: B plano a $([math]::Round($enB[0],1)) dB (5k-1k: $([math]::Round($enB[1]-$enB[0],2))); A 5k-1k: $([math]::Round($enA[1]-$enA[0],1))"
    Conmutar 'Igualar volumen'
    $v.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($E::AutomationIdProperty, 'CampoNombre')))[0].GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Mi música')
    Pulsar 'Guardar firma'
    Comprobar ([IO.File]::ReadAllText("$carpeta\firmas.txt") -match 'Mi música=@nada\|campana;5000.0;2.00;8.5' -and [bool](Buscar 'Mi música')) 'guarda una firma propia y aparece en la lista'

    Elegir 'Bose QC Ultra'; $a = Oido
    Comprobar ([math]::Abs($a[1] - $a[0] - 6) -lt 1 -and [bool](Buscar 'Banda 5')) "elegir una firma pone sus puntos en la curva: 5 kHz a $([math]::Round($a[1]-$a[0],1)) dB"
    Foto 'manejo-firma'
    (Buscar 'Ganancia de la banda 4').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(-3); $b = Oido
    Comprobar ([math]::Abs(($a[1] - $a[0]) - ($b[1] - $b[0]) - 9) -lt 1) "bajar la barra de 5 kHz de +6 a -3 se oye: de $([math]::Round($a[1]-$a[0],1)) a $([math]::Round($b[1]-$b[0],1)) dB"
    Foto 'manejo-barras'; Pulsar 'Volver a la firma original'
    function Aparato($nombre) {
        Pulsar 'Escucho por'; Start-Sleep -Milliseconds 300
        $c = New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($E::NameProperty, $nombre)), (New-Object Windows.Automation.PropertyCondition($E::ProcessIdProperty, $app.Id)), (New-Object Windows.Automation.PropertyCondition($E::ControlTypeProperty, [Windows.Automation.ControlType]::MenuItem)))
        $m = $E::RootElement.FindFirst('Descendants', $c); $r = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($m).Current.BoundingRectangle
        $foto = New-Object Drawing.Bitmap([int]$r.Width, [int]$r.Height); [Drawing.Graphics]::FromImage($foto).CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $foto.Size); $foto.Save("$raiz\.tmp\manejo-menu.png")
        $m.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 200
    }
    Aparato 'Sin compensar'; $p = Oido
    Comprobar ([math]::Abs(($p[1] - $p[0]) - ($a[1] - $a[0])) -gt 3) "sin compensar los M30x la corrección es otra: 5 kHz a $([math]::Round($p[1]-$p[0],1)) dB"
    Foto 'manejo-aparato'
    Aparato 'ATH-M30x'; Elegir 'Neutra (Harman)'; Elegir 'Ver también: Compensación'
    $v.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Resize(1240, 740)
    Foto 'manejo-minima'
    "         sin tocar el PC desde hace $([math]::Round([W.Foto]::Quieto())) s"
    $app.Refresh(); $cpu = $app.TotalProcessorTime.TotalSeconds; Start-Sleep 3; $app.Refresh()
    Comprobar (-not $app.HasExited -and $app.Responding) "sigue viva; consume $([math]::Round(($app.TotalProcessorTime.TotalSeconds - $cpu) / 3 * 100, 0)) % de un núcleo con el espectro en marcha"
} finally {
    if (-not $app.HasExited) { [void]$app.CloseMainWindow(); if (-not $app.WaitForExit(3000)) { $app.Kill() } }
    if (-not $oido.HasExited) { $oido.Kill() }
}
"$($script:fallos) fallos"
exit $script:fallos
