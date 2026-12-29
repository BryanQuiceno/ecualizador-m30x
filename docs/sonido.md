# Contexto de sonido — leer antes de tocar filtros, medidas o perfiles

«Fuente» = leído en la referencia. «Criterio» = decisión nuestra para este proyecto, no un hecho.

## Medir
- **Ruido rosa:** misma energía por octava; plano en un analizador por tercios de octava, −3 dB/oct en una FFT. Es la señal para medir respuesta. *(Fuente: Doctor Pro Audio, Sweetwater)*
- El ruido blanco comparado muestra a muestra sirve para otra cosa: saber si algo altera la señal.
- Con ruido hay que alinear entrada y salida. Comparar espectros de trozos distintos dio ±2 dB falsos en graves (28/12/2026).
- **Analizador:** Pro-Q inclina el espectro 4,5 dB/oct alrededor de 1 kHz por defecto. *(Fuente: manual)* Criterio: igual, con opción de 3 dB/oct (ruido rosa plano) y 0.

## Filtros
- **Q y ancho:** 1/Q = 2·senh(ln2/2 · octavas). En una campana del *Cookbook* el Q clásico es A·Q, para que subir y bajar lo mismo se anule. **El Q no significa lo mismo en todos los programas**: al importar un perfil hay que saber su convenio. *(Fuente: Audio EQ Cookbook, W3C; manual de Pro-Q)*
- **Agudos:** el diseño digital común deforma las campanas cerca del límite de frecuencia. Se corrige con filtros ajustados al analógico. *(Fuente: Vicanek 2016)*
- **Fase:** la lineal añade eco previo y retraso (unos 70 ms ya en la resolución baja de Pro-Q) y «no es mejor, es distinta». *(Fuente: manual de Pro-Q)* Criterio: fase mínima, sin retraso.
- **Nivel:** subir una zona puede saturar, y el pico real entre muestras puede superar al de las muestras. *(Fuente: iZotope, Splice)* Criterio: margen automático y medidor de pico real; el margen por curva no garantiza por sí solo que no haya picos.

## Oír
- El oído es más sensible entre 2 y 5 kHz, y la sensibilidad a graves depende del volumen. *(Fuente: contornos de igual sonoridad, ISO 226)*
- **Comparar A/B siempre a igual sonoridad** (LUFS, ITU-R BS.1770): si no, gana lo que suena más alto.

## Auriculares
- **Curva Harman:** objetivo que prefirió la mayoría de oyentes en sus estudios; graves y agudos varían con edad, experiencia y música. *(Fuente: AES, Olive y Welti)* Criterio: ofrecerla como referencia junto a la de Bose y dejar ajustar graves y agudos.
- **Por encima de unos 8 kHz** los picos dependen del oído de cada uno y de la colocación. RTINGS evita corregir picos muy estrechos y limita Q a 10 y ganancia a 12 dB; AutoEq trata lo que pasa de 10 kHz como un promedio. Criterio: avisar, no prohibir, si se usa Q alto ahí.

## ¿Una salida virtual altera la señal? (la de Steam, medida el 28/12/2026)
Se estudió como alternativa a instalar un filtro. Se descartó: se prefirió no tener intermediarios.

| Caso | Resultado |
|---|---|
| 48 kHz, ruido blanco de 0 a −100 dBFS | 100 % de las muestras idénticas (unas 700.000 por nivel) |
| 48 kHz, ruido rosa por tercios | 0,000 dB de diferencia |
| 44,1 → 48 kHz (convierte Windows, calidad buena), ruido rosa | ≤ 0,001 dB hasta 16 kHz; −0,025 dB en 20 kHz; error bajo −104 dB hasta 19 kHz y −40 dB en 19–20 kHz |

- La salida está puesta a 16 bits, pero se recoge antes de ese paso, en coma flotante de 32 bits: a −100 dBFS no se perdió nada.
- Volumen de esa salida al 100 % durante la prueba. Sin comprobar: qué pasa con otro volumen y con el convertidor básico de Windows.
- Repetir: `investigacion/puente-sin-instalar/` (`fidelidad.cpp`, `pasar.cpp` + `ruido-rosa.py`).

## Qué frecuencia de muestreo usar
Ejemplo con una Scarlett 2i2 (3.ª gen.) y unos ATH-M30x.

| Eslabón | Límite *(fuente)* |
|---|---|
| Spotify Lossless | hasta 24 bits / 44,1 kHz *(prensa especializada)* |
| Salida de auriculares de la Scarlett | 104 dB de rango dinámico, unos 17 bits reales *(Focusrite; bits calculados)* |
| ATH-M30x | 15 Hz–22 kHz *(Audio-Technica)*; 44,1 kHz llega a 22,05 kHz |

Subir la tarjeta por encima de la frecuencia de la música no recupera nada: Windows inventa las muestras intermedias. Un metaanálisis
(Reiss, 2016) encontró una ventaja pequeña del audio de alta resolución, sobre todo en oyentes entrenados; exige material grabado así.

**Donde sí se nota la frecuencia es en el filtro.** Desviación máxima respecto a la curva analógica, sin corregir (`investigacion/muestreo.py`):

| | 44,1 kHz | 48 kHz | 96 kHz | 192 kHz |
|---|---|---|---|---|
| Bose QC Ultra | 0,50 dB | 0,42 | 0,11 | 0,03 |
| Campana en 12 kHz, +6 dB, Q 2 | 1,97 dB | 1,66 | 0,41 | 0,10 |

**Decisión:** la tarjeta a la frecuencia de la música y filtros corregidos en agudos, con una prueba que exige
≤ 0,1 dB hasta 20 kHz a 44,1 kHz. Es más limpio que subir la frecuencia para tapar el defecto. El cálculo va en 64 bits.

**En el reproductor:** modo exclusivo **apagado** (se salta el motor de Windows y, con él, el filtro), ecualizador propio y normalización apagados.
