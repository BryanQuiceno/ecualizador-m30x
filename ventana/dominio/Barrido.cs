// =======================================
// ventana / dominio — EL BARRIDO: de lo que grabó el micro a cuánto suena cada frecuencia (puro)
// =======================================
//
// Un tono que sube de graves a agudos. Deshaciéndolo de la grabación queda la respuesta al impulso: el parlante, la sala y el micro.
// La distorsión del parlante cae ANTES de ese impulso (Farina, AES 122): `Analizar` la descarta y `Distorsionar` la mide. El ruido se mide en el mismo barrido, después
// de que la sala se apague, y así cada frecuencia dice cuánto se puede creer.
// INVARIANTE: va de 30 Hz a 18 kHz. Fuera no se manda nada al parlante ni se afirma nada.

using System;
using System.Linq;

namespace Ecualizador
{
    public sealed class Lectura
    {
        public double[] Db;       // sobre Firma.Hz; el nivel general no significa nada
        public double[] SobreRuido; // dB por encima del ruido; 0 fuera del barrido
    }

    // Cuánto ensucia el parlante, sobre Firma.Hz.
    public sealed class Distorsion
    {
        public double[] Porcentaje; // NaN donde el ruido no deja saberlo o no se mira
        public double Nivel;        // dB del sonido limpio entre 200 Hz y 5 kHz; solo sirve para comparar tomas del mismo barrido
        public double Claridad;     // dB sobre el ruido
    }

    public sealed class Barrido
    {
        public const double HzDesde = 30, HzHasta = 18000, Cola = 1.8;
        private const double PicoDesde = 200, PicoHasta = 6000; // el impulso se busca donde el parlante y el micro oyen seguro: en los bordes manda el ruido
        private const double Antes = 0.1, Despues = 0.5, DondeRuido = 0.8; // segundos alrededor del impulso
        public readonly double[] Senal; // a fondo de escala; quien la suena le pone el nivel
        private readonly double muestreo;

        public Barrido(double muestreo, double segundos)
        {
            this.muestreo = muestreo;
            int n = (int)(segundos * muestreo);
            double k = Math.Log(HzHasta / HzDesde), entra = 0.05 * muestreo, sale = 0.01 * muestreo;
            Senal = new double[n];
            for (int i = 0; i < n; i++)
            {
                double borde = Math.Min(1, Math.Min(i / entra, (n - 1 - i) / sale));
                Senal[i] = Math.Sin(2 * Math.PI * HzDesde * segundos / k * (Math.Exp(i / (double)n * k) - 1)) * (0.5 - 0.5 * Math.Cos(Math.PI * borde));
            }
        }

        // `grabado` empieza antes o a la vez que el barrido y dura al menos `Cola` más. null si no hay ningún sonido.
        // Con sonido siempre contesta: si el barrido no está, `SobreRuido` sale cerca de 0, y quien pregunta decide cuánto le basta.
        public Lectura Analizar(double[] grabado)
        {
            if (grabado.All(x => x == 0)) return null;
            int pico; double[] hr = Impulso(grabado, DondeRuido + Despues, out pico); int n = hr.Length;

            int m = Potencia2((int)muestreo);
            double[] senal = new double[m], ruido = new double[m];
            int a = (int)(Antes * muestreo), d = (int)(Despues * muestreo), salto = (int)(DondeRuido * muestreo);
            for (int i = 0; i < a + d; i++)
            {
                double v = i < a / 2 ? 0.5 - 0.5 * Math.Cos(Math.PI * i / (a / 2.0)) : i > a + d * 0.6 ? 0.5 + 0.5 * Math.Cos(Math.PI * (i - a - d * 0.6) / (d * 0.4)) : 1;
                senal[i] = hr[(pico - a + i + n) % n] * v; ruido[i] = hr[(pico - a + i + salto) % n] * v;
            }
            Analizador.Transformar(senal, ruido);
            var l = new Lectura { Db = new double[Firma.Muestras], SobreRuido = new double[Firma.Muestras] };
            double paso = muestreo / m, medio = Math.Pow(2, 1 / 24.0);
            for (int k = 0; k < Firma.Muestras; k++)
            {
                double f = Math.Max(HzDesde, Math.Min(HzHasta, Firma.Hz[k])), s = 0, r = 0; int cuantos = 0;
                for (int i = Math.Max(1, (int)Math.Round(f / medio / paso)); i <= Math.Max(Math.Round(f / medio / paso), f * medio / paso); i++, cuantos++)
                {
                    int j = m - i;
                    double sr = (senal[i] + senal[j]) / 2, si = (ruido[i] - ruido[j]) / 2, rr = (ruido[i] + ruido[j]) / 2, ri = (senal[j] - senal[i]) / 2;
                    s += sr * sr + si * si; r += rr * rr + ri * ri;
                }
                l.Db[k] = 10 * Math.Log10(Math.Max(s - r, s * 0.1) / cuantos + 1e-30);
                l.SobreRuido[k] = f != Firma.Hz[k] ? 0 : 10 * Math.Log10((s + 1e-30) / (r + 1e-30));
            }
            return l;
        }

        // El armónico N (el doble, el triple... de la frecuencia que sonaba) cae `segundos * ln N / k` antes del impulso limpio. Lo que apareció en
        // Nf se compara con cómo suena el parlante en esa misma Nf, y no en f: así la sala y el micro se cancelan (distorsión referida a la entrada).
        // Se descuenta el ruido; `limite` dice qué hay que poder distinguir.
        public const double ColaCorta = 1;
        public Distorsion Distorsionar(double[] grabado, double hzDesde, Func<double, double> limite)
        {
            const int Armonicos = 5; const double HzMax = 5000, Techo = 16000, Quieto = 0.55, LargoQuieto = 0.2, LargoLimpio = 0.3, Previo = 0.01;
            var d = new Distorsion { Porcentaje = Enumerable.Repeat(double.NaN, Firma.Muestras).ToArray(), Nivel = -300 };
            if (grabado.All(x => x == 0)) return d;
            int pico; double[] h = Impulso(grabado, Quieto + LargoQuieto, out pico);
            double k = Math.Log(HzHasta / HzDesde), segundos = Senal.Length / muestreo;
            Func<int, double> adelanto = v => segundos * Math.Log(v) / k;
            var trozos = Enumerable.Range(1, Armonicos).Select(v => Trozo(h, pico - (int)((adelanto(v) + Previo) * muestreo), Previo + (v == 1 ? LargoLimpio : 0.8 * (adelanto(v) - adelanto(v - 1))))).ToArray();
            Espectro ruido = Trozo(h, pico + (int)(Quieto * muestreo), LargoQuieto);
            double suma = 0, sumaRuido = 0; int cuantos = 0;
            for (int i = 0; i < Firma.Muestras; i++)
            {
                double f = Firma.Hz[i]; if (f < Math.Max(hzDesde, HzDesde * 1.3) || f > HzMax) continue;
                double sucio = 0, duda = 0;
                for (int v = 2; v <= Armonicos && v * f <= Techo; v++)
                {
                    double r = ruido.En(v * f) * trozos[v - 1].Peso / ruido.Peso, m = trozos[0].En(v * f);
                    sucio += Math.Max(0, trozos[v - 1].En(v * f) - r) / m; duda += r / m;
                }
                if (f >= 200) { suma += trozos[0].En(f); sumaRuido += ruido.En(f) * trozos[0].Peso / ruido.Peso; cuantos++; }
                double tope = limite(f) / 100;
                if (duda < tope * tope / 4) d.Porcentaje[i] = 100 * Math.Sqrt(sucio);
            }
            d.Nivel = 10 * Math.Log10(suma / cuantos + 1e-30); d.Claridad = d.Nivel - 10 * Math.Log10(sumaRuido / cuantos + 1e-30);
            return d;
        }

        // La energía de un trozo del impulso, por tercios de octava.
        private sealed class Espectro
        {
            public double[] Potencia; public double Paso, Peso;
            public double En(double f)
            {
                double medio = Math.Pow(2, 1 / 6.0), s = 0; int a = Math.Max(1, (int)(f / medio / Paso)), b = Math.Min(Potencia.Length - 1, (int)(f * medio / Paso));
                for (int i = a; i <= b; i++) s += Potencia[i];
                return s / Math.Max(1, b - a + 1);
            }
        }
        private Espectro Trozo(double[] h, int desde, double segundos)
        {
            int n = h.Length, m = Potencia2((int)(muestreo / 2)), largo = (int)(segundos * muestreo), borde = (int)(0.005 * muestreo); double peso = 0;
            double[] re = new double[m], im = new double[m];
            for (int i = 0; i < largo; i++)
            {
                double v = i < borde ? 0.5 - 0.5 * Math.Cos(Math.PI * i / borde) : i > largo * 0.7 ? 0.5 + 0.5 * Math.Cos(Math.PI * (i - largo * 0.7) / (largo * 0.3)) : 1;
                re[i] = h[((desde + i) % n + n) % n] * v; peso += v * v;
            }
            Analizador.Transformar(re, im);
            return new Espectro { Potencia = Enumerable.Range(0, m / 2).Select(i => re[i] * re[i] + im[i] * im[i]).ToArray(), Paso = muestreo / m, Peso = peso };
        }

        // Deshace el barrido. `detras`: segundos de grabación que tienen que quedar tras el impulso.
        private double[] Impulso(double[] grabado, double detras, out int pico)
        {
            int n = Potencia2(Math.Max(grabado.Length, Senal.Length) + (int)muestreo);
            double[] re = new double[n], im = new double[n];
            Array.Copy(grabado, re, grabado.Length); Array.Copy(Senal, im, Senal.Length);
            Analizador.Transformar(re, im);
            double[] hr = new double[n], hi = new double[n], cr = new double[n], ci = new double[n];
            for (int i = 0; i <= n / 2; i++)
            {
                double f = i * muestreo / n;
                if (f < HzDesde / 1.1 || f > Math.Min(HzHasta * 1.05, muestreo * 0.49)) continue;
                int j = (n - i) % n; // dos señales reales en una sola transformada
                double ar = (re[i] + re[j]) / 2, ai = (im[i] - im[j]) / 2, br = (im[i] + im[j]) / 2, bi = (re[j] - re[i]) / 2, p = br * br + bi * bi + 1e-9 * n;
                hr[i] = (ar * br + ai * bi) / p; hi[i] = (ai * br - ar * bi) / p;
                if (j != i) { hr[j] = hr[i]; hi[j] = -hi[i]; }
                if (f >= PicoDesde && f <= PicoHasta) { cr[i] = cr[j] = hr[i]; ci[i] = -hi[i]; ci[j] = hi[i]; }
            }
            for (int i = 0; i < n; i++) hi[i] = -hi[i]; // la inversa es la directa del conjugado
            Analizador.Transformar(hr, hi); Analizador.Transformar(cr, ci);

            // Solo donde cabe detrás la ventana del ruido: más allá la grabación se acaba, el ruido valdría cero y cualquier cosa parecería clara.
            pico = 0; int hasta = Math.Max(1, grabado.Length - Senal.Length - (int)(detras * muestreo));
            for (int i = 0; i < hasta; i++) if (Math.Abs(cr[i]) > Math.Abs(cr[pico])) pico = i;

            return hr;
        }

        private static int Potencia2(int minimo) { int n = 1; while (n < minimo) n <<= 1; return n; }
    }
}
