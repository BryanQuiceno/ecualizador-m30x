// =======================================
// ventana / infraestructura — TONO DE PRUEBA: un tono limpio que recorre las frecuencias, para oír si algo ensucia o vibra
// =======================================
// En un tono puro se nota enseguida un zumbido o un traqueteo que la música taparía. Suena como cualquier programa, así que pasa por el filtro.
// INVARIANTE: −6 dBFS y de 60 Hz a 2 kHz. Los agudos fuertes no se mandan: molestan y pueden dañar el parlante y el oído.

using System;
using System.IO;
using System.Media;

namespace Ecualizador
{
    // Por qué frecuencia va el tono en cada momento.
    public sealed class Recorrido
    {
        public const double HzMinima = 60, HzMaxima = 2000, NivelDb = -6;
        private const int Muestreo = 44100;
        public readonly double Desde, Hasta, Ida; public readonly bool Vuelve; // `Ida`: segundos hasta llegar; con `Vuelve` tarda lo mismo en volver y se repite
        public double Dura { get { return Vuelve ? 2 * Ida : Ida; } }

        public Recorrido(double desde, double hasta, double ida, bool vuelve)
        { Desde = Math.Max(HzMinima, desde); Hasta = Math.Min(HzMaxima, hasta); Ida = ida; Vuelve = vuelve; }

        public double HzEn(double segundos)
        {
            double t = Vuelve ? (segundos % Dura + Dura) % Dura / Ida : Math.Max(0, Math.Min(1, segundos / Ida));
            return Desde * Math.Pow(Hasta / Desde, t <= 1 ? t : 2 - t);
        }

        public double[] Muestras()
        {
            int n = (int)(Muestreo * Dura), borde = Muestreo / 50; double fase = 0, g = Math.Pow(10, NivelDb / 20); var v = new double[n];
            for (int i = 0; i < n; i++)
            {
                fase += 2 * Math.PI * HzEn(i / (double)Muestreo) / Muestreo;
                v[i] = g * Math.Sin(fase) * Math.Min(1, Math.Min(i, n - 1 - i) / (double)borde); // al empezar, acabar o repetir no chasquea
            }
            return v;
        }
    }

    public sealed class TonoDePrueba : IDisposable
    {
        private readonly Recorrido recorrido; private SoundPlayer reproductor;
        public TonoDePrueba(Recorrido recorrido = null) { this.recorrido = recorrido ?? new Recorrido(60, 1500, 6, true); }

        public void Sonar()
        {
            if (reproductor == null) { reproductor = new SoundPlayer(new MemoryStream(RuidoRosa.EnWav(recorrido.Muestras()))); reproductor.Load(); }
            if (recorrido.Vuelve) reproductor.PlayLooping(); else reproductor.Play();
        }
        public void Callar() { if (reproductor != null) reproductor.Stop(); }
        public void Dispose() { Callar(); if (reproductor != null) reproductor.Dispose(); }
    }
}
