# Ecualizador M30x: open-source system-wide equalizer for Windows

**A free parametric EQ for Windows 11 that shapes the sound of every program, for headphones and speakers. Built to be small enough to read: one audio filter, one window, no network, no telemetry, no plugins.**

🌐 [Español](README.es.md)

![Main window: signature curve, device compensation and live spectrum](docs/capturas/editor.png)

It started as an EQ for a pair of Audio-Technica ATH-M30x and grew into something more general. You tell it **what you are listening through** and **what you want it to sound like**, and it works out the difference. It can also measure your speakers in your room with a microphone.

> **Status:** it works, but it is very new (December 2026) and has only run on **one Windows 11 PC**. Installing on other hardware is the least tested part. The user interface, code comments and docs are in Spanish. [Help is welcome](CONTRIBUTING.md).

## Is it for you?

**Good fit if you want** a parametric EQ for all of Windows whose code you can read, that corrects your headphones or speakers, measures your speakers in your room, and adds no virtual audio device, account or telemetry.

**Choose something else if you want** a one-click signed installer, an English interface today, VST plugins, or years of testing on many sound cards. For most of those, [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) is the mature choice, and this project comes from it.

## What it does

- **Up to 24 bands** and seven shapes: bell, low/high shelf, low/high cut (6 to 48 dB/oct), notch and tilt. Drag them on the curve or use the sliders.
- **Accurate treble.** Common digital filters squash the curve near the top of the range. These are fitted to the analog shape: 0.09 dB worst case in our tests at 44.1 kHz, against almost 2 dB for the usual design.
- **No added delay.** Minimum-phase filters running inside the Windows audio engine, with no virtual device in between.
- **Signature and device kept apart.** The target sound and the correction for your headphones or speakers are two separate things, so one signature can be reused on every device you own.
- **Speaker measurement** with a sweep and a microphone, at five points around your head. It finds what the speaker can really reproduce and never boosts outside that range.
- **Blurry frequencies.** A slow tone lets you mark by ear where your speaker's cabinet buzzes, and lowers only that.
- **A/B comparison at matched loudness**, undo, solo a band, live before/after spectrum, clipping indicator and pink noise.
- **One setting per output.** Headphones and speakers each keep their own, and the window follows the Windows default output.
- **Imports** `ParametricEQ.txt` files (AutoEq / Equalizer APO) and AutoEq measurement `.csv` files.

| Measuring speakers | Marking blurry frequencies |
|---|---|
| ![Measurement result: before, target and after](docs/capturas/medir-parlantes.png) | ![Marking a blurry frequency by ear](docs/capturas/frecuencias-borrosas.png) |

*These two screenshots come from the simulated room used by the tests.*

## Before you install: the security trade-off

Windows only loads audio filters signed by Microsoft. This one is not signed, so the installer sets **`DisableProtectedAudioDG = 1`**. That means:

- Windows stops requiring a signature for **any** audio filter, not just this one. Installing one still requires administrator rights.
- Some DRM-protected video might fail. We have not tested it.
- The uninstaller puts the setting back as it was.

If you are not comfortable with that, do not install it. You can still build it and run the tests, which change nothing in Windows.

There are no prebuilt binaries: you compile what you can read.

## Requirements

- Windows 11, 64-bit. Windows 10 is untested.
- Visual Studio or [Build Tools](https://visualstudio.microsoft.com/downloads/) with *Desktop development with C++*, plus a Windows 10 SDK. Tested with Build Tools 2019; other versions are detected but untested.
- Administrator rights to install.

## Build

```powershell
git clone https://github.com/BryanQuiceno/ecualizador-m30x.git
cd ecualizador-m30x
.\construir.cmd
```

This compiles the filter and the window into `salida\` and runs every test. **It installs nothing and does not touch your sound.** Use `.\construir.cmd filtro` or `.\construir.cmd ventana` for only one half.

## Install

Close anything that is playing; sound stops for a few seconds. Open PowerShell **as administrator** in the project folder. If Windows blocks the scripts, allow them for that window only with `Set-ExecutionPolicy -Scope Process Bypass`.

Add `-Simular` to either install script to see what it would do without changing anything.

**With a Focusrite interface** (the device it was written for):

```powershell
.\instalador\instalar.ps1
```

**With anything else:**

```powershell
.\instalador\instalar.ps1 -SinSalida      # installs the program, attached to nothing
.\instalador\salidas.ps1                  # lists your outputs and their Id
.\instalador\otra-salida.ps1 -Id "{...}"  # attaches it to one output
```

For the last step, that output must be the Windows default and nothing else should be playing. The script checks the result with a very quiet sweep and **undoes its changes if the sound is not what it should be**.

While the filter is attached, Windows' and the driver's own effects are removed from that output (Realtek effects, "Home Theater Effects"...), because Windows would otherwise ignore this filter. They are saved and restored later.

## Uninstall

From *Installed apps* in Windows, or:

```powershell
.\instalador\desinstalar.ps1                       # everything
.\instalador\otra-salida.ps1 -Id "{...}" -Quitar   # only one added output
```

It restores the previous Windows settings and keeps your signatures in `C:\ProgramData\Ecualizador M30x`.

## How to use it

1. **Escucho por** ("I'm listening through"): pick your headphones or speakers. *Sin compensar* applies no correction.
2. **Que suene como** ("Make it sound like"): pick a signature. *Neutra (Harman)* applies only the correction.
3. Shape it: drag points or sliders, use the wheel over a point to change Q, and double-click the curve to add a band.
4. **Guardar firma** saves it under a new name.

The solid line is the signature. The dashed line is the correction for your device. You hear the sum of both.

| In the window | Meaning |
|---|---|
| Encendido | On / off |
| Añadir… | Import headphones or a signature |
| Igualar volumen | Match loudness between A, B and the original |
| Ruido rosa | Pink noise |
| BAJA / SATURA | Level reduced to avoid clipping / clipping now |
| Medir mis parlantes con el micrófono… | Measure my speakers |
| Volumen máximo limpio… | Find the loudest clean volume |
| Marcar frecuencias borrosas… | Mark blurry frequencies |

Closing the window leaves it next to the clock. **The EQ keeps working even if you exit the program**, because the filter lives in Windows. To hear the original sound, switch it off.

## How it works

```
 music, browser, games
          │
 Windows audio engine ──► filter (C++ DLL) ──► sound card ──► your ears
                               ▲
                               │ reads a small text file with numbers
                        window (C# / WPF)
```

The two halves only share a settings file. The window writes it; the filter notices the change and fades to the new curve in 50 ms, without clicks. If the file is damaged, the filter keeps the last good settings. To draw the curve, the window calls the same C++ functions that process the sound, so the picture and the sound cannot drift apart.

The filter lowers the overall level by as much as the highest point of the curve rises, so by default no frequency comes out louder than in the original. The VOLUMEN slider gives some of that back, at your own risk.

## What each part is for

| Folder | Purpose |
|---|---|
| `filtro/dominio/` | The maths: settings, filter design, curve and processing chain. No Windows code |
| `filtro/infraestructura/` | The audio object (APO) that Windows loads, and the settings-file watcher |
| `ventana/dominio/` | Signatures, speakers, sweep, spectrum, import. No Windows code |
| `ventana/aplicacion/` | What you can do: edit, calibrate, find the clean volume |
| `ventana/infraestructura/` | WASAPI, disk, registry and the bridge to the C++ DLL |
| `ventana/presentacion/` | Windows, curve editor and tray icon |
| `firmas/` | [Extra signatures](firmas/README.md) inspired by some speakers, to add from the window |
| `instalador/` | Install, uninstall, list outputs, attach to another output |
| `investigacion/` | Experiments behind some decisions. Not needed to build |
| `docs/` | [Sound notes](docs/sonido.md), [signatures](docs/perfiles.md), [room measurement](docs/calibracion-de-sala.md) (Spanish) |
| `*.pruebas.*` | Tests, next to what they test |

## Privacy and safety

- The program contains no network code.
- The microphone opens only while you set its gain and during each sweep. No sound is ever saved.
- A local log (`registro.txt`, 1 MB at most) records button presses, setting changes and measurement figures. It stays on your PC.
- The settings file accepts only bounded numbers and a fixed list of shapes, never paths or programs.
- Executables go in `Program Files`, where only administrators can change them.

## Known limits

- Programs using **ASIO or exclusive mode** bypass the Windows audio engine, and so this filter.
- A Windows or driver update may detach the filter. The window warns you; install again.
- An equalizer changes tonal balance. It will not give small speakers deep bass, or headphones another model's noise cancelling or sense of space.
- Factory signatures are approximations calculated from published measurements of other units, not of yours.
- Measuring with a vocal microphone gives a guide, not laboratory accuracy. Only the Shure SM58 curve is included.

## Questions

**Does it work with Spotify, YouTube, browsers and games?** It works on everything that plays through the normal Windows audio engine. Programs in ASIO or exclusive mode bypass it.

**Does it work with headphones other than the ATH-M30x?** Yes. Import their `ParametricEQ.txt` or measurement from AutoEq with *Añadir…*. The name is only where the project started.

**Can it correct my speakers or my room?** It measures your speakers from several positions with a microphone and corrects their tonal balance. It does not fix echoes or fill cancellations, which no equalizer can.

**Is it free?** Yes, free and open source under the GPL. No accounts, ads or paid version.

**Does it add latency?** The filters are minimum-phase and run inside the Windows audio engine, so there is no extra buffering.

**Is it safe?** You compile it yourself and it has no network code, but it needs a Windows protection turned off. Read [the security trade-off](#before-you-install-the-security-trade-off) first.

## Contributing

Ideas, bug reports and code are welcome, in English or Spanish. Good places to start: an English interface, an installer for any device, testing on other sound cards, more microphones, dynamic bands. See [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits

This program is **derived from [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) 1.4.2 by Jonas Thedering**. The Windows audio object and the starting point of the filter maths come from it. The filter was then heavily reduced and rewritten; the window, the measurement tools and the installer were written for this project. It is an independent project, not an official version of Equalizer APO: please do not report its bugs there.

Headphone data comes from [AutoEq](https://github.com/jaakkopasanen/AutoEq) by Jaakko Pasanen. Details in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

[GNU GPL, version 2](LICENSE) or, at your option, any later version. You may use, study, change and share it. If you distribute it, modified or not, you must provide the source code under the same license. It comes with **no warranty**.

Product names belong to their owners and are used only to identify devices. This project is not affiliated with or endorsed by Audio-Technica, Bose, Focusrite, Harman, Shure, Sonos or any other brand.
