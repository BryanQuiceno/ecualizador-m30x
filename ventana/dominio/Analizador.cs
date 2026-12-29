// =======================================
// ventana / dominio — EL ANALIZADOR: espectro y pico real de lo que suena (puro)
// =======================================
//
// Recibe el sonido YA ecualizado (así lo entrega Windows en esta máquina). El de «antes» no se mide:
// se calcula restando la curva, que es exacto porque el filtro es lineal.
// Un tono a fondo de escala marca 0 dB. El pico real busca entre muestras (x4), como BS.1770.

using System;

namespace Ecualizador
{
    public sealed class Analizador
    {
        public const int Tamano = 8192, Puntos = 240;
        public const double Suelo = -120, CaidaDbPorSegundo = 24, RetencionDelPico = 3;
        private const int Tomas = 12;
        private static readonly double[] Ventana = new double[Tamano];
        private static readonly double[,] Entre = new double[3, Tomas];

        public readonly double[] Hz = new double[Puntos], Db = new double[Puntos];
        public double PicoDb { get; private set; }
        public double Muestreo { get; private set; }

        private readonly double[] izq = new double[Tamano], der = new double[Tamano], re = new double[Tamano], im = new double[Tamano], potencia = new double[Tamano / 2 + 1];
        private int escrito;
        private double edadDelPico;

        static Analizador()
        {
            for (int i = 0; i < Tamano; i++) Ventana[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Tamano);
            for (int f = 0; f < 3; f++)
            {
                double suma = 0;
                for (int k = 0; k < Tomas; k++)
                {
                    double x = k - (Tomas / 2 - 1) - (f + 1) / 4.0;
                    suma += Entre[f, k] = Math.Sin(Math.PI * x) / (Math.PI * x) * (0.5 + 0.5 * Math.Cos(Math.PI * x / (Tomas / 2)));
                }
                for (int k = 0; k < Tomas; k++) Entre[f, k] /= suma;
            }
        }

        public Analizador(double muestreo)
        {
            Muestreo = muestreo; PicoDb = Suelo;
            for (int i = 0; i < Puntos; i++) { Hz[i] = Banda.HzMin * Math.Pow(Banda.HzMax / Banda.HzMin, i / (Puntos - 1.0)); Db[i] = Suelo; }
        }

        public void Anadir(float[] muestras, int tramas, int canales)
        {
            double pico = Math.Pow(10, PicoDb / 20) * 0.999; // lo que no llegue al pico retenido no se enseña
            int cerca = 0;
            for (int t = 0; t < tramas; t++)
            {
                double a = muestras[t * canales], b = canales > 1 ? muestras[t * canales + 1] : a;
                if (double.IsNaN(a) || double.IsInfinity(a)) a = 0;
                if (double.IsNaN(b) || double.IsInfinity(b)) b = 0;
                izq[escrito] = a; der[escrito] = b;
                double aqui = Math.Max(Math.Abs(a), Math.Abs(b));
                pico = Math.Max(pico, aqui);
                // Interpolar es caro: solo cerca de muestras que puedan esconder un pico mayor que el visto.
                if (aqui > pico * 0.6) cerca = Tomas;
                if (cerca > 0) { cerca--; pico = Math.Max(pico, Math.Max(PicoEntre(izq), PicoEntre(der))); }
                escrito = (escrito + 1) % Tamano;
            }
            double db = 20 * Math.Log10(pico + 1e-9);
            if (db >= PicoDb) { PicoDb = db; edadDelPico = 0; }
        }

        private double PicoEntre(double[] canal)
        {
            double mayor = 0;
            for (int f = 0; f < 3; f++)
            {
                double v = 0;
                for (int k = 0; k < Tomas; k++) v += Entre[f, k] * canal[(escrito - Tomas + 1 + k + Tamano) % Tamano];
                mayor = Math.Max(mayor, Math.Abs(v));
            }
            return mayor;
        }

        // Llamar unas 30 veces por segundo; `haySonido` = llegaron muestras desde la vez anterior.
        public void Calcular(double segundos, bool haySonido)
        {
            edadDelPico += segundos;
            if (edadDelPico > RetencionDelPico) PicoDb = Math.Max(Suelo, PicoDb - CaidaDbPorSegundo * segundos);
            double caida = CaidaDbPorSegundo * segundos;
            if (!haySonido) { for (int i = 0; i < Puntos; i++) Db[i] = Math.Max(Suelo, Db[i] - 2 * caida); return; }

            for (int i = 0; i < Tamano; i++) { int j = (escrito + i) % Tamano; re[i] = izq[j] * Ventana[i]; im[i] = der[j] * Ventana[i]; }
            Transformar(re, im);
            double escala = 4.0 / Tamano; // la ventana de Hann quita la mitad
            for (int k = 0; k <= Tamano / 2; k++)
            {
                int n = (Tamano - k) % Tamano; // dos canales reales en una sola transformada
                double ar = (re[k] + re[n]) / 2, ai = (im[k] - im[n]) / 2, br = (im[k] + im[n]) / 2, bi = (re[n] - re[k]) / 2;
                potencia[k] = (ar * ar + ai * ai + br * br + bi * bi) / 2 * escala * escala;
            }
            double paso = Muestreo / Tamano, medio = Math.Pow(2, 1 / 24.0);
            for (int i = 0; i < Puntos; i++)
            {
                double desde = Hz[i] / medio / paso, hasta = Hz[i] * medio / paso, v;
                if (hasta - desde < 2) { int k = (int)(Hz[i] / paso); double r = Hz[i] / paso - k; v = potencia[k] * (1 - r) + potencia[k + 1] * r; }
                else
                {
                    v = 0; int n = 0;
                    for (int k = (int)Math.Ceiling(desde); k <= hasta && k <= Tamano / 2; k++, n++) v += potencia[k];
                    v /= Math.Max(1, n);
                }
                double db = 10 * Math.Log10(v + 1e-12);
                Db[i] = db > Db[i] ? Db[i] + (db - Db[i]) * 0.6 : Math.Max(db, Db[i] - caida);
            }
        }

        internal static void Transformar(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int largo = 2; largo <= n; largo <<= 1)
            {
                double ang = -2 * Math.PI / largo, wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += largo)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < largo / 2; k++)
                    {
                        int a = i + k, b = a + largo / 2;
                        double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                        double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                    }
                }
            }
        }
    }
}
