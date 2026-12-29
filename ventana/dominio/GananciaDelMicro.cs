// =======================================
// ventana / dominio — LA GANANCIA DEL MICRO: con el ruido rosa sonando, a cuánto está la perilla de su punto bueno (puro)
// =======================================
//
// 0 es el punto bueno. Con ±12 dB se mide igual de bien: por debajo se pierde entre el ruido, por encima puede saturar con el barrido.
// Medido con el SM58 (28/12/2026): en −12 el barrido quedaba 40 dB sobre el ruido, y hacen falta 20.
// INVARIANTE: esto solo sirve para oír. Lo medido se centra, así que la ganancia no cambia ni la compensación ni el volumen de los parlantes.
// COMPORTAMIENTO AUTOMÁTICO: mira la entrada que más recibe, y promedia algo más de medio segundo para que la aguja no baile.

using System;
using System.Linq;

namespace Ecualizador
{
    public enum EstadoDeGanancia { Nada, Floja, Bien, Alta, Satura }

    public sealed class GananciaDelMicro
    {
        public const double Bueno = -58, Margen = 12; // dBFS de media con el ruido de RuidoRosa.NivelDeMedida
        private const double SinSenal = -92, Tope = -3, Peso = 0.18;
        private const int LecturasSaturado = 10;
        private double[] potencia;
        private int saturado;

        public int Entrada { get; private set; } // 1, 2…
        public double Aguja { get; private set; } // dB desde el punto bueno
        public EstadoDeGanancia Estado { get; private set; }

        // Una lectura de una décima de segundo: media y pico de cada entrada, en dBFS.
        public void Anadir(double[] medio, double[] pico)
        {
            double[] ahora = medio.Select(m => Math.Pow(10, m / 10)).ToArray();
            potencia = potencia == null || potencia.Length != ahora.Length ? ahora : potencia.Zip(ahora, (a, b) => a + (b - a) * Peso).ToArray();
            int i = Array.IndexOf(potencia, potencia.Max());
            Entrada = i + 1;
            double nivel = 10 * Math.Log10(potencia[i] + 1e-15);
            Aguja = nivel - Bueno;
            saturado = pico[i] > Tope ? LecturasSaturado : Math.Max(0, saturado - 1);
            Estado = saturado > 0 ? EstadoDeGanancia.Satura : nivel < SinSenal ? EstadoDeGanancia.Nada : Aguja < -Margen ? EstadoDeGanancia.Floja : Aguja > Margen ? EstadoDeGanancia.Alta : EstadoDeGanancia.Bien;
        }
    }
}
