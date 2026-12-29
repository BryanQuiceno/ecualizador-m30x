# De dónde salen los perfiles

Se comparó la respuesta medida de los ATH-M30x con la de varios auriculares Bose (mediciones publicadas por AutoEq).
Los M30x tienen un pico en 2 kHz, una caída fuerte en 5 kHz y les sobra energía entre 8 y 12 kHz.

| Zona | Filtro | Bose QC Ultra | Hi-Fi Crystal | Bose Bass+ |
|---|---|---|---|---|
| Graves | estante, 80 Hz, Q 0,7 | +4,5 | +2 | +7,5 |
| Cuerpo | campana, 290 Hz, Q 1,6 | +2,5 | +2 | +1,5 |
| Voces | campana, 2 kHz, Q 1,4 | −2 | −2 | −1,5 |
| Detalle | campana, 5 kHz, Q 2,4 | +6 | +7 | +6 |
| Brillo | estante, 9 kHz, Q 0,7 | −4 | −2 | −4 |

Con «Bose QC Ultra» la distancia media a Bose baja de 3,6 a 1,9 dB. **Límites:** es un cálculo sobre mediciones de otras
unidades, no sobre los auriculares de quien escucha. Un ecualizador acerca el tono; no imita la cancelación de ruido ni el espacio.
Hi-Fi Crystal y Bose Bass+ se calcularon con el estante grave en 60 y 85 Hz; aquí los tres usan 80 Hz para que el mismo
control valga para todos. La primera versión, para Equalizer APO, está en `investigacion/perfiles-equalizer-apo/`.

## Firmas

Estas tres son **firmas**, y sus bandas son los puntos que se mueven en la curva, con los mismos números en los M30x. Una firma guarda cuánto se aparta un auricular del sonido neutro
(curva Harman); restar cada medición de su propio objetivo permite comparar las hechas con aparatos distintos.

- **Lo que suena:** puntos de la firma + compensación del aparato por el que se escucha. En los M30x, las de fábrica conservan sus cinco bandas exactas, que se afinaron con
  ellos puestos y ya llevan la compensación dentro: no se suma otra vez (sumarla, medido, cambiaba el sonido hasta 5 dB). La línea de trazos la enseña igualmente. En cualquier otro aparato
  parten del Bose medido: las cinco bandas no tapan del todo el hueco de los M30x en 5 kHz y lo llevarían allí.
- **Neutra (Harman):** en los M30x son las diez bandas que publica AutoEq (licencia MIT). Con «Sin compensar» no toca nada.
- **Añadir un auricular:** «Añadir…» con su `ParametricEQ.txt` o su medición `.csv` de AutoEq. Se imita con hasta 12 bandas anchas y ±12 dB.
  Con cuatro mediciones reales de Bose: error medio de 0,2 dB o menos frente a la medición suavizada, y 1,2 dB como mucho, en torno a 10 kHz.
- **Una medición sin objetivo se rechaza:** no se sabría qué parte es del auricular y qué parte del aparato de medida.
- Las mediciones van suavizadas y con 0 dB en la media de 300 Hz a 3 kHz (`ventana/presentacion/referencias.csv`).
