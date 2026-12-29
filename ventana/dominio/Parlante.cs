// =======================================
// ventana / dominio — EL PARLANTE EN SU SALA: de varias lecturas a una firma que se puede compensar (puro)
// =======================================
//
// Su firma es lo medido, menos la curva del micro, menos cómo suena en una sala un parlante neutro (cae suave hacia los agudos).
// INVARIANTES:
//  - No se pide al parlante lo que no da: cada firma lleva su rango útil, y fuera de él no se sube nada.
//  - Un hueco se rellena 4 dB como mucho, y menos si cambia de un punto a otro: entonces lo hace la sala, no el parlante.
//  - Fuera de donde Shure publica la curva del SM58 (50 Hz a 15 kHz) no se corrige.
// CRITERIO NUESTRO, no una norma: la caída de 0,8 dB por octava, los 4 dB y el límite útil en −10 dB.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Ecualizador
{
    public static class Sm58
    {
        public const double HzDesde = 50, HzHasta = 15000;
        // Leída de la gráfica «Typical Frequency Response» del manual de Shure, a unos 0,3 dB. Es del modelo, no de una unidad concreta.
        private static readonly double[] hz = { 50, 60, 70, 80, 100, 125, 160, 200, 300, 500, 700, 1000, 1500, 2000, 2500, 3000, 3500, 4000, 5000, 6000, 6500, 7000, 7500, 8000, 8500, 9000, 10000, 11000, 12000, 13000, 14000, 15000 };
        private static readonly double[] db = { -7.8, -6.3, -4.7, -3.4, -1.4, 0.1, 0.3, 0.3, 0.1, -0.4, -0.5, -0.2, 0.5, 1.2, 2.1, 3.1, 4, 4.4, 4.8, 4.5, 4.2, 2.7, 1.1, 1.7, 2.9, 3.5, 3.9, 2.8, 0.7, -1.6, -3.9, -6 };
        public static readonly double[] Curva = Firma.Hz.Select(f => LectorDeFirmas.Interpolar(hz, db, f)).ToArray();
    }

    public sealed class Rango
    {
        public readonly double Desde, Hasta;
        public Rango(double desde, double hasta) { Desde = desde; Hasta = hasta; }
        // 0 dentro; fuera, a cuántas octavas está.
        public double Fuera(double hz) { return Math.Max(0, Math.Max(Math.Log(Desde / hz, 2), Math.Log(hz / Hasta, 2))); }
    }

    public sealed class Parlante
    {
        public const double CaidaPorOctava = 0.8, SubidaMaxima = 4, LimiteUtil = -10, SobreRuidoMinimo = 12;
        private sealed class Toma { public int Punto, Canal; public double[] Db, SobreRuido; }
        private readonly List<Toma> tomas = new List<Toma>();
        private readonly double[] micro;

        public Parlante(double[] curvaDelMicro) { micro = curvaDelMicro; }

        // `puesta`: lo que el filtro tenía puesto al medir; se descuenta y queda el parlante solo.
        public void Anadir(int punto, int canal, Lectura l, double[] puesta)
        {
            double[] db = Limpiar(l.Db).Zip(puesta, (v, p) => v - p).ToArray();
            tomas.Add(new Toma { Punto = punto, Canal = canal, Db = Firma.Centrar(db), SobreRuido = l.SobreRuido });
        }

        // Quita el micro y la caída de una sala; lo que queda es comparable con cualquier firma.
        public double[] Limpiar(double[] db) { return Firma.Centrar(db.Select((v, i) => v - micro[i] + CaidaPorOctava * Math.Log(Firma.Hz[i] / 1000, 2)).ToArray()); }

        public void Olvidar(int ultimas) { tomas.RemoveRange(tomas.Count - ultimas, ultimas); }

        // Cómo se oye en un sitio, con las `ultimas` tomas o con todas.
        public double[] En(int punto, int ultimas = int.MaxValue)
        { return MediaDe(tomas.Where(t => t.Punto == punto).Reverse().Take(ultimas).Select(t => t.Db).ToList()); }

        // Media en potencia de los puntos, cada uno con sus repeticiones promediadas antes. `canal` < 0: los dos.
        public double[] Media(int canal = -1)
        {
            return MediaDe(Sitios(canal));
        }
        public static double[] MediaDe(ICollection<double[]> varias)
        { return Firma.Centrar(Alisar(Enumerable.Range(0, Firma.Muestras).Select(i => 10 * Math.Log10(varias.Average(s => Math.Pow(10, s[i] / 10)))).ToArray())); }

        private double[][] Sitios(int canal)
        {
            return tomas.Where(t => canal < 0 || t.Canal == canal).GroupBy(t => t.Punto * 10 + t.Canal)
                .Select(g => Enumerable.Range(0, Firma.Muestras).Select(i => g.Average(t => t.Db[i])).ToArray()).ToArray();
        }

        // Fino en graves, donde manda la sala; por encima, solo tendencias anchas.
        public static double[] Alisar(double[] db)
        {
            return Firma.Hz.Select(f =>
            {
                double ancho = f <= 200 ? 1 / 12.0 : f >= 8000 ? 0.5 : f >= 800 ? 0.25 : 1 / 12.0 + (0.25 - 1 / 12.0) * Math.Log(f / 200, 2) / 2;
                return Firma.Hz.Select((g, i) => new { d = Math.Abs(Math.Log(g / f, 2)), v = db[i] }).Where(x => x.d <= ancho + 1e-6).Average(x => x.v);
            }).ToArray();
        }

        // null, con el motivo en `pega`, si no se oye lo bastante para fiarse.
        public Rango Util(out string pega)
        {
            double[] db = Alisar(Media());
            double[] claro = Enumerable.Range(0, Firma.Muestras).Select(i => tomas.Average(t => t.SobreRuido[i])).ToArray();
            Func<int, int> hasta = paso =>
            {
                // Un hueco de menos de media octava es de la sala, no el final del parlante.
                int ultimo = Array.FindIndex(Firma.Hz, f => f >= 1000);
                for (int i = ultimo; i >= 0 && i < Firma.Muestras && Math.Abs(i - ultimo) <= 6; i += paso)
                    if (db[i] >= LimiteUtil && claro[i] >= SobreRuidoMinimo) ultimo = i;
                return ultimo;
            };
            var r = new Rango(Math.Max(Sm58.HzDesde, Firma.Hz[hasta(-1)]), Math.Min(Sm58.HzHasta, Firma.Hz[hasta(1)]));
            pega = r.Desde > 300 || r.Hasta < 5000 ? "Apenas se oye el parlante por encima del ruido. Sube un poco su volumen o acerca el micrófono." : null;
            return pega == null ? r : null;
        }

        // Lo que se compensará.
        public double[] Color(Rango util)
        {
            double[] db = Media();
            double[][] sitios = Sitios(-1).Select(Alisar).ToArray();
            for (int i = 0; i < Firma.Muestras; i++)
            {
                double media = sitios.Average(s => s[i]), desvio = Math.Sqrt(sitios.Average(s => (s[i] - media) * (s[i] - media)));
                if (db[i] < 0) db[i] = Math.Max(-SubidaMaxima, db[i] * Math.Max(0, Math.Min(1, (6 - desvio) / 3)));
                db[i] *= Math.Max(0, 1 - 3 * util.Fuera(Firma.Hz[i]));
            }
            return db;
        }
    }
}
