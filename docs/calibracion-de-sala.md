# Medir y compensar los parlantes en la habitación

Un barrido enseña cómo reproduce cada frecuencia el parlante en la sala; con eso se calcula la compensación, se vuelve a medir y se afina.
Encima van la firma y los retoques. **No es para auriculares.** Se abre desde «Escucho por» → «Medir mis parlantes con el micrófono…».
Código: `ventana/dominio/Barrido.cs`, `Parlante.cs` y `ventana/aplicacion/Calibracion.cs`.

**Qué produce:** la **firma** de ese parlante en esa sala, con su rango útil, que entra en «Escucho por» como la de cualquier auricular.
No se aplana como paso aparte: se compensa la diferencia entre esa firma y la meta elegida. La capa `sala` del filtro queda sin usar.

**En la habitación simulada** (resonancia, rebotes distintos en cada punto, distorsión y ruido): encuentra el parlante con 0,6 dB de error medio, y la
diferencia con la meta baja de 2,3 a 0,2 dB. Es el caso ideal: allí el micro es exactamente el de la gráfica del fabricante.
**En una habitación real** (parlantes pequeños y un SM58): de 1,8 a 0,6 dB de diferencia media, y al volver a medir salió lo calculado con 0,2 dB de diferencia.

## Reglas (criterio nuestro, salvo donde se cita)

1. **No se pide al parlante lo que no puede dar.** El primer barrido marca su rango útil; fuera de él no se sube nada.
2. **Los huecos no se rellenan.** Si un hueco cambia al mover el micro, es una cancelación: subirlo gasta potencia y no lo arregla.
3. **Cortar más que subir.** Hasta −12 dB y +4 dB.
4. **Fino en graves, suave en el resto.** Por debajo de la frecuencia de transición de la sala se corrige de verdad; por encima, solo tendencias anchas.
   La respuesta de una sala no es de fase mínima en todas partes, y donde no lo es ecualizar no la arregla (ayuda de REW, «Minimum Phase»).
5. **Neutro en una sala no es una línea plana**, sino una caída suave hacia los agudos: contra ella se calcula la firma del parlante.
6. **Si una vuelta empeora, se descarta** y se conserva la mejor.

## El ciclo

1. **Preparación:** elegir entrada del micro, comprobar ruido de fondo, subir el volumen poco a poco hasta un nivel útil y parar si algo satura.
2. **Barrido exponencial** con la sala, la firma y la ecualización quitadas: izquierdo y derecho por separado, en 5 o más puntos alrededor de la cabeza.
   Separa la distorsión de la respuesta (Farina, AES 122). Salida y micro pueden ir por aparatos distintos, cada uno con su reloj:
   en la simulación, 200 ppm de diferencia cambian el resultado 0,2 dB de media. Antes de cada barrido van 0,7 s de silencio, por si el monitor se come el principio.
3. **Restar la curva del micro** y promediar los puntos. Donde el ruido o la diferencia entre puntos sea grande, no se corrige.
4. **Calcular su firma** y la compensación hacia la meta, con las reglas de arriba. La firma tiene que guardar también su rango útil.
5. **Medir otra vez con ella puesta** y corregir una parte de lo que falte. Parar al mejorar menos de 0,3 dB o a las 4 vueltas:
   después solo se perseguiría el error de la medición.
6. **Enseñar antes y después**, y comprobar con ruido rosa. La firma y el ecualizador se suman encima.

## El micro

SM58: vale para construir y probar. Respuesta publicada de 50 Hz a 15 kHz, de modelo y no de su unidad, y es cardioide: capta la sala distinta de un micro
de medición. Por debajo de 50 Hz no se debe corregir con él. Repetir el ciclo NO quita el error del micro: se afinaría hacia su error.
Para el resultado final, uno de medición omnidireccional con calibración individual.

Su curva sale de la gráfica del manual de Shure («Typical Frequency Response»), leída a unos 0,3 dB. Solo se corrige de 50 Hz a 15 kHz.
En la interfaz de audio, la escucha directa y los realces de agudos (en Focusrite, DIRECT MONITOR y AIR) tienen que estar apagados.

## Criterio nuestro, para revisar de oído

Un parlante neutro en una sala cae 0,8 dB por octava. Si todo suena apagado o chillón por igual, es este número (`Parlante.CaidaPorOctava`).

## Mejoras posibles

- Compensación distinta en izquierdo y derecho. Hoy es la misma, y la ventana avisa si suenan distinto.
- Otros micrófonos, con su propio fichero de calibración.
