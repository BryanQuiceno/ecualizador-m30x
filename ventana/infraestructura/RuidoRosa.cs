// =======================================
// ventana / infraestructura — RUIDO ROSA: señal de prueba, misma energía en cada octava
// =======================================
//
// Suena por la salida predeterminada como cualquier programa, así que pasa por el filtro.
// INVARIANTE: nivel fijo: −32 dBFS de media para escuchar y −20 para ajustar el micro (algo menos que el barrido más fuerte). No sube con nada de la ventana.

using System;
using System.IO;
using System.Media;

namespace Ecualizador
{
    public sealed class RuidoRosa : IDisposable
    {
        private const int Hz = 44100, Segundos = 12;
        private const double NivelMedioDb = -32;
        public const double NivelDeMedida = -20;
        private readonly double nivel;
        private SoundPlayer reproductor;

        public RuidoRosa(double nivel = NivelMedioDb) { this.nivel = nivel; }

        public void Sonar()
        {
            if (reproductor == null) { reproductor = new SoundPlayer(new MemoryStream(EnWav(Muestras(new Random(), nivel)))); reproductor.Load(); }
            reproductor.PlayLooping();
        }
        public void Callar() { if (reproductor != null) reproductor.Stop(); }
        public void Dispose() { Callar(); if (reproductor != null) reproductor.Dispose(); }

        // Filtro de Paul Kellet sobre ruido blanco (±0,05 dB de −3 dB/oct por encima de 9 Hz), con los extremos fundidos para que no chasquee al repetir.
        public static double[] Muestras(Random azar, double nivel = NivelMedioDb)
        {
            int n = Hz * Segundos, cruce = Hz / 4;
            var v = new double[n + cruce];
            double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
            for (int i = -Hz; i < v.Length; i++)
            {
                double u1 = 1 - azar.NextDouble(), w = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * azar.NextDouble());
                b0 = 0.99886 * b0 + w * 0.0555179; b1 = 0.99332 * b1 + w * 0.0750759; b2 = 0.96900 * b2 + w * 0.1538520;
                b3 = 0.86650 * b3 + w * 0.3104856; b4 = 0.55000 * b4 + w * 0.5329522; b5 = -0.7616 * b5 - w * 0.0168980;
                if (i >= 0) v[i] = b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362;
                b6 = w * 0.115926;
            }
            for (int i = 0; i < cruce; i++) { double r = i / (double)cruce; v[i] = v[i] * Math.Sqrt(r) + v[n + i] * Math.Sqrt(1 - r); }
            Array.Resize(ref v, n);
            double suma = 0;
            foreach (double x in v) suma += x * x;
            double g = Math.Pow(10, nivel / 20) / Math.Sqrt(suma / n);
            for (int i = 0; i < n; i++) v[i] *= g;
            return v;
        }

        internal static byte[] EnWav(double[] v)
        {
            var azar = new Random(1);
            using (var m = new MemoryStream()) using (var w = new BinaryWriter(m))
            {
                w.Write("RIFF".ToCharArray()); w.Write(36 + v.Length * 4); w.Write("WAVEfmt ".ToCharArray());
                w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Hz); w.Write(Hz * 4); w.Write((short)4); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(v.Length * 4);
                foreach (double x in v)
                {
                    double tramado = x * 32767 + azar.NextDouble() - azar.NextDouble();
                    short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(tramado)));
                    w.Write(s); w.Write(s);
                }
                w.Flush();
                return m.ToArray();
            }
        }
    }
}
