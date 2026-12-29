@echo off
rem =======================================
rem CONSTRUIR Y PROBAR el ecualizador. No instala nada ni toca el sonido del PC.
rem =======================================
rem Uso: .\construir.cmd            -> deja en salida\ la DLL y la ventana, y pasa las pruebas
rem      construir.cmd filtro     -> solo el filtro y sus pruebas
rem      construir.cmd ventana    -> solo la ventana y sus pruebas
rem Necesita Visual Studio (o Build Tools) con C++ y el SDK de Windows 10. Probado con Build Tools 2019; si no esta, usa la version mas nueva que haya.
rem Seguridad: CRT incluida (/MT, sin DLL ajenas), guardas de flujo (/guard:cf), avisos como errores.
setlocal
cd /d "%~dp0"
set "VS=%ProgramFiles(x86)%\Microsoft Visual Studio\2019\BuildTools"
if not exist "%VS%\VC\Auxiliary\Build\vcvars64.bat" for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
if not exist salida mkdir salida
if "%1"=="ventana" goto ventana
if not exist .tmp\obj mkdir .tmp\obj
if not exist .tmp\pruebas mkdir .tmp\pruebas

set "CPP=/nologo /std:c++17 /utf-8 /O2 /MT /EHsc /W4 /WX /GS /guard:cf /wd4458 /wd4815 /DUNICODE /D_UNICODE"
set "LIBS=/NODEFAULTLIB:atls.lib audioeng.lib audiobaseprocessingobject.lib audiomediatypecrt.lib legacy_stdio_definitions.lib ole32.lib advapi32.lib user32.lib uuid.lib"
set "ENLACE=/DLL /DEF:filtro\filtro.def /MANIFEST:NO /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA /guard:cf"

echo [1/4] Filtro
cl %CPP% /Fo.tmp\obj\filtro.obj filtro\infraestructura\filtro-windows.cpp /link %ENLACE% %LIBS% /IMPLIB:.tmp\obj\filtro.lib /OUT:salida\EcualizadorM30x.dll || exit /b 1
echo [2/4] Filtro de pruebas (igual, pero lee el ajuste de .tmp\pruebas)
set "RAIZ=%~dp0"
set "RAIZ=%RAIZ:\=\\%"
cl %CPP% "/DCARPETA_DEL_AJUSTE=L\"%RAIZ%.tmp\\pruebas\"" /Fo.tmp\obj\filtro-p.obj filtro\infraestructura\filtro-windows.cpp /link %ENLACE% %LIBS% /IMPLIB:.tmp\obj\filtro-p.lib /OUT:.tmp\filtro-de-pruebas.dll || exit /b 1
cl %CPP% /Fo.tmp\obj\pruebas.obj filtro\filtro.pruebas.cpp /link %LIBS% /OUT:.tmp\filtro.pruebas.exe || exit /b 1
.tmp\filtro.pruebas.exe .tmp\filtro-de-pruebas.dll "%~dp0.tmp\pruebas" || exit /b 1

if "%1"=="filtro" exit /b 0
:ventana
set "CSC=%VS%\MSBuild\Current\Bin\Roslyn\csc.exe"
set "WPF=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "CS=/nologo /utf8output /langversion:8.0 /optimize+ /warnaserror+ /platform:x64 /lib:"%WPF%" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll"
echo [3/4] Ventana
"%CSC%" %CS% /target:winexe /out:"salida\Ecualizador M30x.exe" /win32manifest:ventana\ventana.manifest /win32icon:ventana\presentacion\icono.ico /resource:ventana\presentacion\icono.ico,icono.ico /resource:ventana\presentacion\tema.xaml,tema.xaml /resource:ventana\presentacion\medida.xaml,medida.xaml /resource:ventana\presentacion\volumen.xaml,volumen.xaml /resource:ventana\presentacion\zonas.xaml,zonas.xaml /resource:ventana\presentacion\referencias.csv,referencias.csv ventana\Programa.cs ventana\dominio\*.cs ventana\aplicacion\*.cs ventana\infraestructura\*.cs ventana\presentacion\*.cs || exit /b 1
echo [4/4] Pruebas de la ventana
"%CSC%" %CS% /target:exe /out:.tmp\ventana.pruebas.exe ventana\ventana.pruebas.cs ventana\presentacion\Textos.cs ventana\dominio\*.cs ventana\aplicacion\*.cs ventana\infraestructura\*.cs || exit /b 1
copy /y salida\EcualizadorM30x.dll .tmp\ >nul
.tmp\ventana.pruebas.exe "%~dp0.tmp\pruebas-ventana" ventana\presentacion\referencias.csv || exit /b 1
"%CSC%" %CS% /target:exe /main:Ecualizador.PruebasDelEditor /out:.tmp\editor.pruebas.exe /resource:ventana\presentacion\icono.ico,icono.ico /resource:ventana\presentacion\tema.xaml,tema.xaml /resource:ventana\presentacion\medida.xaml,medida.xaml /resource:ventana\presentacion\volumen.xaml,volumen.xaml /resource:ventana\presentacion\zonas.xaml,zonas.xaml /resource:ventana\presentacion\referencias.csv,referencias.csv ventana\editor.pruebas.cs ventana\medicion.pruebas.cs ventana\dominio\*.cs ventana\aplicacion\*.cs ventana\infraestructura\*.cs ventana\presentacion\*.cs || exit /b 1
.tmp\editor.pruebas.exe "%~dp0.tmp\pruebas-ventana" || exit /b 1
"%CSC%" %CS% /target:exe /main:Ecualizador.PruebasDeMedicion /out:.tmp\medicion.pruebas.exe ventana\medicion.pruebas.cs ventana\dominio\*.cs ventana\aplicacion\*.cs ventana\infraestructura\*.cs || exit /b 1
.tmp\medicion.pruebas.exe ventana\presentacion\referencias.csv || exit /b 1
echo LISTO
