# Ecualizador M30x: ecualizador de código abierto para todo Windows

**Un ecualizador paramétrico gratuito para Windows 11 que da forma al sonido de todos los programas, con auriculares y con parlantes. Lo bastante pequeño para poder leerlo entero: un filtro de audio, una ventana, sin red, sin telemetría y sin plugins.**

🌐 [English](README.md)

![Ventana principal: curva de la firma, compensación del aparato y espectro en vivo](docs/capturas/editor.png)

Empezó como un ecualizador para unos Audio-Technica ATH-M30x y creció. Le dices **por dónde escuchas** y **cómo quieres que suene**, y él calcula la diferencia. También puede medir tus parlantes en tu habitación con un micrófono.

> **Estado:** funciona, pero es muy nuevo (diciembre de 2026) y solo ha corrido en **un PC con Windows 11**. Instalarlo en otros equipos es lo menos probado. La interfaz, los comentarios del código y los documentos están en español. [Se agradece la ayuda](CONTRIBUTING.md#español).

## ¿Es para ti?

**Te encaja si buscas** un ecualizador paramétrico para todo Windows cuyo código puedas leer, que corrija tus auriculares o parlantes, que mida los parlantes en tu habitación y que no añada dispositivos virtuales, cuentas ni telemetría.

**Elige otra cosa si buscas** un instalador firmado de un clic, plugins VST o años de pruebas en muchas tarjetas de sonido. Para casi todo eso, la opción madura es [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), del que viene este proyecto.

## Qué hace

- **Hasta 24 bandas** y siete formas: campana, estante grave y agudo, corte grave y agudo (de 6 a 48 dB/oct), muesca e inclinación. Se mueven en la curva o con barras.
- **Agudos exactos.** Los filtros digitales habituales aplastan la curva en lo más alto. Estos se ajustan a la forma analógica: 0,09 dB de error en el peor caso de nuestras pruebas a 44,1 kHz, frente a casi 2 dB del diseño habitual.
- **Sin retraso añadido.** Filtros de fase mínima dentro del motor de audio de Windows, sin dispositivos virtuales por medio.
- **La firma y el aparato van por separado.** El sonido que buscas y la corrección de tus auriculares o parlantes son dos cosas distintas, así que una misma firma sirve para todos tus aparatos.
- **Medición de parlantes** con un barrido y un micrófono, en cinco puntos alrededor de la cabeza. Averigua qué puede dar el parlante de verdad y no sube nada fuera de ese rango.
- **Frecuencias borrosas.** Un tono lento te deja marcar de oído dónde zumba la caja del parlante, y baja solo eso.
- **Comparación A/B a igual volumen**, deshacer, oír sola una banda, espectro antes y después, aviso de saturación y ruido rosa.
- **Un ajuste por salida.** Auriculares y parlantes guardan cada uno el suyo, y la ventana sigue a la salida predeterminada de Windows.
- **Importa** ficheros `ParametricEQ.txt` (AutoEq / Equalizer APO) y mediciones `.csv` de AutoEq.

| Medir parlantes | Marcar frecuencias borrosas |
|---|---|
| ![Resultado de la medición: antes, meta y después](docs/capturas/medir-parlantes.png) | ![Marcar de oído una frecuencia borrosa](docs/capturas/frecuencias-borrosas.png) |

*Estas dos capturas son de la habitación simulada que usan las pruebas.*

## Antes de instalar: lo que cuesta en seguridad

Windows solo carga filtros de audio firmados por Microsoft. Este no lo está, así que el instalador pone **`DisableProtectedAudioDG = 1`**. Eso significa que:

- Windows deja de exigir firma a **cualquier** filtro de audio, no solo a este. Instalar uno sigue pidiendo permiso de administrador.
- Puede fallar algún vídeo protegido con DRM. No lo hemos probado.
- El desinstalador deja ese ajuste como estaba.

Si no te convence, no lo instales. Puedes compilarlo y pasar las pruebas igualmente: no cambian nada en Windows.

No hay ejecutables ya hechos: compilas lo que puedes leer.

## Requisitos

- Windows 11 de 64 bits. En Windows 10 no se ha probado.
- Visual Studio o [Build Tools](https://visualstudio.microsoft.com/es/downloads/) con *Desarrollo para el escritorio con C++* y un SDK de Windows 10. Probado con Build Tools 2019; otras versiones se detectan, pero no se han probado.
- Permiso de administrador para instalar.

## Compilar

```powershell
git clone https://github.com/BryanQuiceno/ecualizador-m30x.git
cd ecualizador-m30x
.\construir.cmd
```

Compila el filtro y la ventana en `salida\` y pasa todas las pruebas. **No instala nada ni toca tu sonido.** Con `.\construir.cmd filtro` o `.\construir.cmd ventana` se hace solo una mitad.

## Instalar

Cierra lo que esté sonando; el sonido se corta unos segundos. Abre PowerShell **como administrador** en la carpeta del proyecto. Si Windows bloquea los scripts, permítelos solo en esa ventana con `Set-ExecutionPolicy -Scope Process Bypass`.

Añade `-Simular` a cualquiera de los dos scripts de instalación para ver qué haría sin cambiar nada.

**Con una interfaz Focusrite** (para la que se escribió):

```powershell
.\instalador\instalar.ps1
```

**Con cualquier otra cosa:**

```powershell
.\instalador\instalar.ps1 -SinSalida      # instala el programa, sin ponerlo en ninguna salida
.\instalador\salidas.ps1                  # enseña tus salidas y su Id
.\instalador\otra-salida.ps1 -Id "{...}"  # lo pone en una salida
```

En el último paso, esa salida tiene que ser la predeterminada de Windows y no debe sonar nada más. El script comprueba el resultado con un barrido casi inaudible y **deshace sus cambios si no suena lo que debe**.

Mientras el filtro está puesto, se quitan de esa salida los efectos de Windows y del driver (los de Realtek, «Home Theater Effects»…), porque si no Windows ignoraría este filtro. Se guardan y vuelven después.

## Desinstalar

Desde *Aplicaciones instaladas* de Windows, o así:

```powershell
.\instalador\desinstalar.ps1                       # todo
.\instalador\otra-salida.ps1 -Id "{...}" -Quitar   # solo una salida añadida
```

Deja Windows como estaba y conserva tus firmas en `C:\ProgramData\Ecualizador M30x`.

## Cómo se usa

1. **Escucho por:** elige tus auriculares o parlantes. «Sin compensar» no corrige nada.
2. **Que suene como:** elige una firma. «Neutra (Harman)» deja solo la corrección.
3. Dale forma: arrastra los puntos o las barras, usa la rueda sobre un punto para cambiar la Q y haz doble clic en la curva para añadir una banda.
4. **Guardar firma** la guarda con otro nombre.

La línea continua es la firma. La de trazos es la corrección de tu aparato. Lo que oyes es la suma de las dos.

- **BAJA** dice cuánto se ha bajado el nivel para no saturar; **SATURA**, que ahora mismo está saturando.
- **Medir mis parlantes**, **Volumen máximo limpio** y **Marcar frecuencias borrosas** están en el menú de «Escucho por».

Al cerrar la ventana, queda junto al reloj. **La ecualización sigue aunque salgas del programa**, porque el filtro vive dentro de Windows. Para oír el original, apágala con el interruptor.

## Cómo funciona

```
 música, navegador, juegos
          │
 motor de audio de Windows ──► filtro (DLL en C++) ──► tarjeta de sonido ──► tus oídos
                                   ▲
                                   │ lee un fichero de texto con números
                            ventana (C# / WPF)
```

Las dos mitades solo comparten un fichero de ajustes. La ventana lo escribe; el filtro nota el cambio y pasa a la curva nueva en 50 ms, sin chasquidos. Si el fichero está dañado, sigue con el último ajuste bueno. Para dibujar la curva, la ventana llama a las mismas funciones de C++ que procesan el sonido: el dibujo y lo que suena no pueden separarse.

El filtro baja el nivel general lo mismo que sube el punto más alto de la curva, así que de entrada ninguna frecuencia sale más fuerte que en el original. La barra VOLUMEN devuelve parte de ese nivel, bajo tu responsabilidad.

## Para qué sirve cada parte

| Carpeta | Para qué |
|---|---|
| `filtro/dominio/` | Las matemáticas: ajuste, diseño de filtros, curva y cadena de proceso. Sin código de Windows |
| `filtro/infraestructura/` | El objeto de audio (APO) que carga Windows y el vigilante del fichero de ajustes |
| `ventana/dominio/` | Firmas, parlantes, barrido, espectro e importación. Sin código de Windows |
| `ventana/aplicacion/` | Lo que se puede hacer: editar, calibrar, buscar el volumen limpio |
| `ventana/infraestructura/` | WASAPI, disco, registro y el puente con la DLL de C++ |
| `ventana/presentacion/` | Ventanas, editor de la curva e icono junto al reloj |
| `firmas/` | [Firmas adicionales](firmas/README.md) inspiradas en algunos parlantes, para añadirlas desde la ventana |
| `instalador/` | Instalar, desinstalar, ver las salidas y ponerlo en otra |
| `investigacion/` | Experimentos detrás de algunas decisiones. No hacen falta para compilar |
| `docs/` | [Sonido](docs/sonido.md), [firmas](docs/perfiles.md) y [medición de la sala](docs/calibracion-de-sala.md) |
| `*.pruebas.*` | Las pruebas, junto a lo que prueban |

## Privacidad y seguridad

- El programa no tiene código de red.
- El micrófono solo se abre al ajustar su ganancia y durante cada barrido. Nunca se guarda sonido.
- Un registro local (`registro.txt`, 1 MB como mucho) anota los botones pulsados, los cambios de ajuste y las cifras de las mediciones. No sale de tu PC.
- El fichero de ajustes solo admite números acotados y una lista cerrada de formas, nunca rutas ni programas.
- Los ejecutables van en `Program Files`, donde solo un administrador puede cambiarlos.

## Límites conocidos

- Los programas que usan **ASIO o modo exclusivo** se saltan el motor de audio de Windows y, con él, este filtro.
- Una actualización de Windows o del driver puede quitar el filtro. La ventana avisa; se arregla instalando otra vez.
- Un ecualizador cambia el equilibrio de tonos. No da graves profundos a un parlante pequeño, ni la cancelación de ruido o la sensación de espacio de otros auriculares.
- Las firmas de fábrica son aproximaciones calculadas con mediciones publicadas de otras unidades, no de la tuya.
- Medir con un micrófono de voz orienta, pero no es un laboratorio. Solo viene la curva del Shure SM58.

## Preguntas

**¿Funciona con Spotify, YouTube, el navegador y los juegos?** Con todo lo que suena por el motor de audio normal de Windows. Los programas en modo ASIO o exclusivo se lo saltan.

**¿Sirve con otros auriculares que no sean los ATH-M30x?** Sí. Importa su `ParametricEQ.txt` o su medición de AutoEq con «Añadir…». El nombre es solo por dónde empezó el proyecto.

**¿Puede corregir mis parlantes o mi habitación?** Mide los parlantes desde varios puntos con un micrófono y corrige su equilibrio de tonos. No quita ecos ni rellena cancelaciones: eso no lo hace ningún ecualizador.

**¿Es gratis?** Sí, gratuito y de código abierto con la GPL. Sin cuentas, anuncios ni versión de pago.

**¿Añade retraso?** Los filtros son de fase mínima y trabajan dentro del motor de audio de Windows, así que no hay esperas añadidas.

**¿Es seguro?** Lo compilas tú y no tiene código de red, pero necesita desactivar una protección de Windows. Lee antes [lo que cuesta en seguridad](#antes-de-instalar-lo-que-cuesta-en-seguridad).

## Colaborar

Se agradecen ideas, avisos de fallos y código, en español o en inglés. Buenos sitios para empezar: la interfaz en inglés, un instalador para cualquier aparato, pruebas en otras tarjetas de sonido, más micrófonos y bandas dinámicas. Más en [CONTRIBUTING.md](CONTRIBUTING.md#español).

## Créditos

Este programa **deriva de [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) 1.4.2, de Jonas Thedering**. De ahí vienen el objeto de audio de Windows y el punto de partida del cálculo de los filtros. Después el filtro se redujo y se reescribió en gran parte; la ventana, la medición y el instalador se escribieron para este proyecto. Es un proyecto independiente, no una versión oficial de Equalizer APO: no envíes allí sus fallos.

Los datos de auriculares vienen de [AutoEq](https://github.com/jaakkopasanen/AutoEq), de Jaakko Pasanen. Detalle en [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Licencia

[GNU GPL, versión 2](LICENSE) o, si lo prefieres, cualquier versión posterior. Puedes usarlo, estudiarlo, cambiarlo y compartirlo. Si lo distribuyes, modificado o no, tienes que ofrecer el código fuente con la misma licencia. Va **sin ninguna garantía**.

Los nombres de productos son de sus dueños y solo se usan para identificar aparatos. Este proyecto no está afiliado ni respaldado por Audio-Technica, Bose, Focusrite, Harman, Shure, Sonos ni ninguna otra marca.
