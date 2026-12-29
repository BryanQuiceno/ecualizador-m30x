# Contributing

🌐 [Español más abajo](#español)

Issues and pull requests are welcome in English or Spanish. For a big change, open an issue first so nobody works for nothing.

## Where help is most useful

- **English interface.** Texts are currently inside the code, in Spanish. They need extracting first.
- **Installer for any device.** `instalar.ps1` is written around a Focusrite; choosing the output should be a single step.
- **Testing on other hardware**, with other drivers, on Windows 10 and with DRM video. "It works on my card" is a useful report.
- **More microphones**, including loading individual calibration files.
- **Separate left/right correction** for speakers.
- **Dynamic bands** that act only when a region gets loud.

## Reporting a problem

Say your Windows version, sound card and the output of `.\instalador\salidas.ps1`. If you attach `C:\ProgramData\Ecualizador M30x\registro.txt`, read it first: it contains device names and what you clicked.

## Changing code

1. Run `.\construir.cmd`. It builds everything and must end with `LISTO`. It never touches the installed version.
2. If you change behaviour, add or adjust a test. They sit next to the code (`*.pruebas.*`).
3. Keep the layers: `dominio` knows nothing about Windows, files or screens.
4. Each file starts with a comment listing its invariants. Please keep them true, or explain why one should change.

Not accepted: network access, telemetry, bundled binaries, or reading paths or programs from the settings file. Third-party measurements need a license that allows sharing them.

By contributing you agree to license your work under the GPL, version 2 or later. Do not paste code with an incompatible license, and credit whatever you adapt.

---

## Español

Se aceptan avisos y cambios en español o en inglés. Para un cambio grande, abre antes un issue y así nadie trabaja en balde.

**Dónde más ayuda hace falta**

- **Interfaz en inglés.** Los textos están dentro del código, en español. Primero hay que sacarlos de ahí.
- **Instalador para cualquier aparato.** `instalar.ps1` está pensado para una Focusrite; elegir la salida debería ser un solo paso.
- **Pruebas en otros equipos**, con otros drivers, en Windows 10 y con vídeo con DRM. Un «en mi tarjeta funciona» también sirve.
- **Más micrófonos**, incluida la carga de ficheros de calibración propios.
- **Corrección distinta para el parlante izquierdo y el derecho.**
- **Bandas dinámicas**, que actúen solo cuando una zona suena fuerte.

**Avisar de un fallo.** Di tu versión de Windows, tu tarjeta de sonido y lo que enseña `.\instalador\salidas.ps1`. Si adjuntas `C:\ProgramData\Ecualizador M30x\registro.txt`, léelo antes: lleva nombres de aparatos y lo que has pulsado.

**Cambiar código**

1. Pasa `.\construir.cmd`. Lo compila todo y tiene que acabar en `LISTO`. Nunca toca la versión instalada.
2. Si cambias un comportamiento, añade o ajusta una prueba. Están junto al código (`*.pruebas.*`).
3. Respeta las capas: `dominio` no sabe nada de Windows, ficheros ni pantallas.
4. Cada fichero empieza con sus invariantes. Mantenlas, o explica por qué una debe cambiar.

No se acepta: acceso a la red, telemetría, binarios incluidos ni leer rutas o programas desde el fichero de ajustes. Las mediciones de terceros necesitan una licencia que permita compartirlas.

Al colaborar aceptas que tu trabajo se publique con la GPL, versión 2 o posterior. No pegues código con una licencia incompatible y cita lo que adaptes.
