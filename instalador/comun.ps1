# =======================================
# instalador — LO COMÚN a instalar y desinstalar
# =======================================
#
# INVARIANTE: todo cambio pasa por `Hacer`; con -Simular se dice y no se hace.
# Los permisos de la clave de audio de Windows NO se cambian: se escribe con el privilegio de
# restauración de administrador (Equalizer APO, en cambio, se queda con la propiedad de la clave).

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$Nombre    = 'Ecualizador M30x'
$Clsid     = '{5B0E6C0D-7C39-4B5E-9C59-6D3A30D1E2F7}'   # el mismo que filtro-windows.cpp
$Aparato   = 'Focusrite USB Audio'
$Programa  = Join-Path $env:ProgramFiles $Nombre
$Datos     = Join-Path $env:ProgramData $Nombre
$Previo    = Join-Path $Programa 'estado-anterior.json'
$OtrasSalidas = Join-Path $Programa 'otras-salidas.json'      # cómo estaban las que se añadieron con otra-salida.ps1
$Audio     = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Audio'
$Salidas   = 'SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render'
$Desinst   = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\$Nombre"
$Acceso    = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\$Nombre.lnk"
# Punto de enganche: GFX, tras la mezcla. Medido el 28/12/2026 en esta Focusrite: en EFX (,7) y MFX (,6)
# Windows no llegaba a cargarlo (probar-enganche.ps1). Windows ignora GFX si el driver trae efectos modernos,
# de cualquier clase: sueltos (5-7), de voz (8-10), por hardware (11, 12) o en lista (13-20). Con solo el 20 puesto, en la placa no cargó (28/12/2026).
$ValorFiltro = '{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},2'
$ValorTitulo = '{b725f130-47ef-101a-a5f1-02608c9eebac},10'
$ValoresModernos = 5..20 | ForEach-Object { "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},$_" }
$ModoNormal  = '{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}'

function Hacer([string]$Que, [scriptblock]$Accion) {
    if ($Simular) { Write-Host "  [simulacro] $Que"; return }
    Write-Host "  $Que"
    & $Accion
}

function Exigir-Administrador([string]$Guion, [string[]]$Mas = @()) {
    $yo = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $Simular -and -not $yo.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        # Se vuelve a abrir pidiendo permiso (la ventana queda abierta para leer el resultado).
        $argumentos = @('-NoProfile', '-NoExit', '-ExecutionPolicy', 'Bypass', '-File', "`"$Guion`"") + @($Mas | Where-Object { $_ })
        Start-Process powershell.exe -Verb RunAs -ArgumentList $argumentos
        exit 0
    }
}

function Buscar-Salida {
    $encontradas = @(Get-ChildItem "HKLM:\$Salidas" | Where-Object {
        $_.GetValue('DeviceState') -eq 1 -and
        (Get-ItemProperty "$($_.PSPath)\Properties").'{b3f8fa53-0004-438e-9003-51a46e139bfc},6' -eq $Aparato })
    if ($encontradas.Count -ne 1) { throw "Esperaba una salida activa «$Aparato» y hay $($encontradas.Count). ¿Está conectada? Para otro aparato: instalar.ps1 -SinSalida y luego otra-salida.ps1." }
    $encontradas[0].PSChildName
}

function Reiniciar-Sonido {
    Restart-Service AudioEndpointBuilder -Force   # arrastra a Audiosrv
    Start-Service Audiosrv
}

Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class ClaveProtegida {
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilegio { public int Cuantos; public long Luid; public int Atributos; }
    [DllImport("advapi32", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, int acceso, out IntPtr t);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValueW(string s, string n, out long luid);
    [DllImport("advapi32", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool todos, ref Privilegio n, int l, IntPtr a, IntPtr r);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int RegCreateKeyExW(UIntPtr raiz, string sub, int r, string c, int opciones, int acceso, IntPtr s, out IntPtr clave, out int disp);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int RegSetValueExW(IntPtr k, string n, int r, int tipo, byte[] d, int l);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern int RegDeleteValueW(IntPtr k, string n);
    [DllImport("advapi32")] static extern int RegCloseKey(IntPtr k);
    [DllImport("ntdll")] static extern int NtDeleteKey(IntPtr k);
    static readonly UIntPtr HKLM = new UIntPtr(0x80000002u);

    static void Activar(string nombre) {
        IntPtr t; if (!OpenProcessToken(GetCurrentProcess(), 0x28, out t)) throw new Win32Exception();
        try {
            var p = new Privilegio { Cuantos = 1, Atributos = 2 };
            if (!LookupPrivilegeValueW(null, nombre, out p.Luid)) throw new Win32Exception();
            if (!AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) throw new Win32Exception();
        } finally { CloseHandle(t); }
    }
    static IntPtr Abrir(string clave) {
        Activar("SeBackupPrivilege"); Activar("SeRestorePrivilege");
        IntPtr k; int d; int e = RegCreateKeyExW(HKLM, clave, 0, null, 4 /* REG_OPTION_BACKUP_RESTORE */, 0, IntPtr.Zero, out k, out d);
        if (e != 0) throw new Win32Exception(e);
        return k;
    }
    static void Comprobar(int e) { if (e != 0) throw new Win32Exception(e); }
    public static void Escribir(string clave, string nombre, string valor, bool lista) {
        IntPtr k = Abrir(clave);
        try { byte[] d = Encoding.Unicode.GetBytes(valor + (lista ? "\0\0" : "\0")); Comprobar(RegSetValueExW(k, nombre, 0, lista ? 7 : 1, d, d.Length)); }
        finally { RegCloseKey(k); }
    }
    public static void QuitarValor(string clave, string nombre) {
        IntPtr k = Abrir(clave);
        try { int e = RegDeleteValueW(k, nombre); if (e != 2) Comprobar(e); } finally { RegCloseKey(k); }
    }
    public static void QuitarClave(string clave) {
        IntPtr k = Abrir(clave);
        try { int e = NtDeleteKey(k); if (e != 0) throw new Exception("NtDeleteKey 0x" + e.ToString("X8")); } finally { RegCloseKey(k); }
    }
}
'@

# La ventana vive junto al reloj y tiene sus ficheros abiertos. Cerrarla no pierde nada: cada cambio ya está guardado.
function Cerrar-Ventana {
    Get-Process $Nombre -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Programa\*" } | ForEach-Object { $_.Kill(); [void]$_.WaitForExit(5000) }
}

# Lista de { id, nombre, valores: [{ nombre, valor, lista }] }. Un valor nulo es que no existía. Con `lista`, son varios textos, uno por línea (así los guarda Realtek).
function Anotar-Valor($Clave, [string]$Cual) {
    $v = if ($Clave) { $Clave.GetValue($Cual) } else { $null }
    $lista = $null -ne $v -and $Clave.GetValueKind($Cual) -eq 'MultiString'
    [ordered]@{ nombre = $Cual; valor = if ($lista) { @($v) -join "`n" } else { $v }; lista = $lista }
}
function Leer-OtrasSalidas { if (Test-Path $OtrasSalidas) { @(Get-Content $OtrasSalidas -Raw -Encoding UTF8 | ConvertFrom-Json | ForEach-Object { $_ }) } else { @() } }

# Deja una salida añadida como estaba. Solo toca lo que se cambió, y solo si sigue siendo nuestro.
function Devolver-Salida($Otra) {
    $clave = "$Salidas\$($Otra.id)\FxProperties"
    if (-not (Test-Path "HKLM:\$clave")) { return }   # Windows ya no conoce esa salida
    if ((Get-Item "HKLM:\$clave").GetValue($ValorFiltro) -ne $Clsid) { return }
    foreach ($v in $Otra.valores) {
        if ($null -eq $v.valor) { [ClaveProtegida]::QuitarValor($clave, $v.nombre) } else { [ClaveProtegida]::Escribir($clave, $v.nombre, "$($v.valor)".Replace("`n", "`0"), [bool]$v.lista) }
    }
}
