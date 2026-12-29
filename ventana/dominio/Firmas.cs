// =======================================
// ventana / dominio — LAS FIRMAS: el carácter de un auricular, aparte de la ecualización (puro)
// =======================================
//
// La firma de un auricular o parlante es su `color`: cuánto se aparta de un sonido neutro (la curva Harman), en dB sobre `Hz`.
// La misma firma sirve para las dos cosas que elige el usuario (salvo un parlante medido con el micro, que solo es aparato):
//   · la META: «quiero que suene como…»   · el APARATO: «escucho por…», lo que hay que compensar
// De la meta salen los PUNTOS que el usuario mueve en la curva; del aparato, la COMPENSACIÓN. Suenan sumados.
// INVARIANTE: las de fábrica conservan en los M30x los puntos exactos de la primera versión. Se afinaron con ellos puestos, así que ya
// llevan dentro su compensación, y sumarla otra vez la aplicaría dos veces. Lo mismo las que guarde a partir de ellas.
// Restar cada medición de SU objetivo permite comparar las hechas con aparatos distintos.
// Las medidas en una sala llevan además su rango útil: fuera de él no se sube nada, tampoco lo que pida la meta.
// Una línea de firmas.txt es «nombre=dB;dB;...» con un valor por cada punto de `Hz`, y «|desde;hasta» si tiene rango útil, seguido de «|banda|banda» si se le bajan zonas borrosas;
// o «nombre=@m30x|banda|banda» si son puntos guardados por el usuario (@neutro: se compensan aparte; @nada: no se compensan).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Ecualizador
{
    // Lo que una firma necesita del filtro y de las mediciones; lo pone la infraestructura.
    public sealed class TallerDeFirmas
    {
        public Func<double[], double[], int, Banda[]> Ajustar; // Hz, dB, bandas como mucho
        public Func<Banda[], double[], double[]> Curva;        // bandas, Hz -> dB
        public double[] ColorM30x, ColorBose;                  // medidos, sobre Firma.Hz
    }

    public sealed class Firma
    {
        public const int Muestras = 121, BandasMaximas = 12;
        public static readonly double[] Hz = Enumerable.Range(0, Muestras).Select(i => 20 * Math.Pow(1000, i / (Muestras - 1.0))).ToArray();

        // Sobre qué se afinaron los puntos: con los M30x puestos, sobre un aparato ya compensado, o sin compensar nada.
        public enum Base { M30x, Neutro, Nada }
        private static readonly string[] Claves = { "@m30x", "@neutro", "@nada" };

        public readonly string Nombre;
        public readonly bool DeFabrica;
        public readonly Rango Util;            // null: sin límite, es un auricular
        public readonly Banda[] Recortes = new Banda[0]; // zonas borrosas de un parlante medido: se suman a su compensación
        private readonly double[] color;       // null si nace de unos puntos
        private readonly Banda[] puntos;       // null si nace de una medición: se calculan
        private readonly Base afinada = Base.Neutro;
        private readonly Dictionary<Firma, Banda[]> compensaciones = new Dictionary<Firma, Banda[]>();
        private Banda[] calculados;

        private Firma(string nombre, Banda[] puntos, Base afinada, bool deFabrica) { Nombre = nombre; DeFabrica = deFabrica; this.puntos = puntos; this.afinada = afinada; }
        public Firma(string nombre, Banda[] puntos, Base afinada) : this(nombre, puntos, afinada, false) { }
        // A centésimas, como se guarda: así al reabrir salen las mismas bandas.
        public Firma(string nombre, double[] color, bool centrada = false, Rango util = null, Banda[] recortes = null)
        { Nombre = nombre; Util = util; if (recortes != null) Recortes = recortes; this.color = centrada ? color : Centrar(color).Select(v => Math.Round(v, 2)).ToArray(); }

        // Aparatos de fábrica. «Sin compensar» trata lo que haya conectado como si fuera neutro.
        public static readonly Firma M30x = new Firma("ATH-M30x", new Banda[0], Base.Nada, true);
        public static readonly Firma SinCompensar = new Firma("Sin compensar", new Banda[0], Base.Nada, true);

        public static readonly Firma Ninguna = new Firma("Sin firma", new Banda[0], Base.Nada, true);
        public static readonly Firma Neutra = new Firma("Neutra (Harman)", new Banda[0], Base.Neutro, true);
        // Lo que lleva unos M30x al neutro: las diez bandas de AutoEq (licencia MIT). Las demás firmas se compensan desde la misma medición con la
        // que se comparan, que no coincide del todo con ellas.
        private static readonly Banda[] CompensacionM30x =
        {
            new Banda(Forma.EstanteGrave, 105, 0.7, 13.4), new Banda(Forma.Campana, 2062, 1.2, -4), new Banda(Forma.Campana, 4872, 2.56, 7.4),
            new Banda(Forma.Campana, 255, 1.72, 6.6), new Banda(Forma.Campana, 44, 0.36, -13.9), new Banda(Forma.EstanteAgudo, 10000, 0.7, -5.4),
            new Banda(Forma.Campana, 9775, 2.11, -4.9), new Banda(Forma.Campana, 6125, 4.59, 3), new Banda(Forma.Campana, 3430, 6, 2),
            new Banda(Forma.Campana, 2998, 5.73, -1.1),
        };
        public static readonly Firma[] Fabrica =
        {
            new Firma("Bose QC Ultra", Cinco(4.5, 2.5, -2, 6, -4), Base.M30x, true),
            new Firma("Hi-Fi Crystal", Cinco(2, 2, -2, 7, -2), Base.M30x, true),
            new Firma("Bose Bass+", Cinco(7.5, 1.5, -1.5, 6, -4), Base.M30x, true),
            Neutra, Ninguna,
        };

        private static Banda[] Cinco(double graves, double cuerpo, double voces, double detalle, double brillo)
        {
            return new[]
            {
                new Banda(Forma.EstanteGrave, 80, 0.7, graves), new Banda(Forma.Campana, 290, 1.6, cuerpo),
                new Banda(Forma.Campana, 2000, 1.4, voces), new Banda(Forma.Campana, 5000, 2.4, detalle),
                new Banda(Forma.EstanteAgudo, 9000, 0.7, brillo),
            };
        }

        public Firma ConRecortes(string nombre, Banda[] recortes) { return new Firma(nombre, color, true, Util, recortes); }

        public bool EsMedida { get { return color != null; } }                       // vale como aparato
        // Medido en una sala: solo dice por dónde se escucha. Nadie quiere que otra cosa suene como su propio parlante.
        public bool SoloAparato { get { return Util != null; } }
        public bool SinCompensacion { get { return afinada == Base.Nada; } }
        public bool LlevaDentro(Firma aparato) { return afinada == Base.M30x && aparato == M30x; }
        // Con qué base se guardan los puntos que el usuario retoque a partir de esta.
        public Base BaseEn(Firma aparato) { return afinada == Base.Nada ? Base.Nada : LlevaDentro(aparato) ? Base.M30x : Base.Neutro; }

        // Todo lo que suena.
        public Banda[] Bandas(Firma aparato, TallerDeFirmas t) { return Puntos(aparato, t).Concat(Compensacion(aparato, t)).ToArray(); }

        // Los que se ven y se mueven en la curva.
        public Banda[] Puntos(Firma aparato, TallerDeFirmas t)
        {
            if (aparato == this) return new Banda[0]; // ya suena así
            if (puntos != null && (afinada != Base.M30x || aparato == M30x)) return puntos;
            // Calcularlos cuesta décimas de segundo como mucho; se guardan para no repetirlo. Al medir se piden también desde otro hilo.
            lock (compensaciones) return calculados ?? (calculados = t.Ajustar(Hz, Suavizar(Centrar(Color(t))), BandasMaximas));
        }

        // Lo que se añade por el aparato. Vacía si los puntos ya la llevan dentro.
        public Banda[] Compensacion(Firma aparato, TallerDeFirmas t)
        {
            if (afinada == Base.Nada || aparato == SinCompensar || aparato == this || LlevaDentro(aparato)) return new Banda[0];
            return CompensacionALaVista(aparato, t); // aquí ya no puede ir dentro
        }

        // Lo que se le corrige al aparato, vaya aparte o dentro de los puntos: para enseñarlo.
        public Banda[] CompensacionALaVista(Firma aparato, TallerDeFirmas t)
        {
            if (afinada == Base.Nada || aparato == SinCompensar || aparato == this) return new Banda[0];
            if (aparato == M30x && (this == Neutra || LlevaDentro(aparato))) return CompensacionM30x;
            Banda[] mios = Puntos(aparato, t), b;
            lock (compensaciones)
            {
                if (!compensaciones.TryGetValue(aparato, out b)) compensaciones[aparato] = b = Calcular(aparato, mios, t).Concat(aparato.Recortes).ToArray();
                return b;
            }
        }

        private Banda[] Calcular(Firma aparato, Banda[] mios, TallerDeFirmas t)
        {
            if (aparato.Util == null) return t.Ajustar(Hz, Suavizar(Centrar(aparato == M30x ? t.ColorM30x : aparato.color)).Select(v => -v).ToArray(), BandasMaximas);

            // Un parlante medido ya viene alisado, más fino en graves. Lo que suena en total, meta incluida, no puede subir nada fuera de su
            // rango útil: se mira lo que sale y se pide menos hasta que no lo haga.
            double[] meta = t.Curva(mios, Hz), total = Centrar(Sumar(Suavizar(Color(t)), aparato.color, -1)).Select((v, i) => Math.Min(v, Tope(aparato.Util, Hz[i]))).ToArray();
            double[] pedido = Sumar(total, Centrar(meta), -1);
            double nivel = meta[60] - Centrar(meta)[60];
            Banda[] b = new Banda[0];
            for (int vuelta = 0; vuelta < 5; vuelta++)
            {
                b = t.Ajustar(Hz, pedido, BandasMaximas);
                double[] sale = Sumar(t.Curva(b, Hz), meta, 1);
                bool pasa = false;
                for (int i = 0; i < Muestras; i++)
                {
                    double exceso = aparato.Util.Fuera(Hz[i]) == 0 ? 0 : sale[i] - nivel - Tope(aparato.Util, Hz[i]);
                    if (exceso > 0.5) { pedido[i] = Math.Max(-24, pedido[i] - 2 * exceso); pasa = true; }
                }
                if (!pasa) break;
            }
            return b;
        }

        // En el último tercio de octava antes del límite se va cerrando, para que las bandas lleguen a tiempo.
        private static double Tope(Rango r, double hz)
        {
            double dentro = Math.Min(Math.Log(hz / r.Desde, 2), Math.Log(r.Hasta / hz, 2));
            return dentro >= 1 / 3.0 ? 99 : Math.Max(0, dentro * 3 * 6);
        }

        // Cuánto se aparta del neutro, sobre `Hz`. Las afinadas con los M30x no tapan del todo su hueco en 5 kHz, y deducirlas de sus puntos
        // llevaría ese hueco a otros aparatos: se parte del Bose medido y se añade lo que cada una cambia respecto a él.
        public double[] Color(TallerDeFirmas t)
        {
            return color ?? (puntos.Length == 0 && afinada != Base.M30x ? new double[Muestras] : afinada != Base.M30x ? t.Curva(puntos, Hz)
                : Sumar(t.ColorBose, Sumar(t.Curva(puntos, Hz), t.Curva(Fabrica[0].puntos, Hz), -1), 1));
        }

        private static double[] Sumar(double[] a, double[] b, double signo) { return a.Zip(b, (x, y) => x + signo * y).ToArray(); }

        // El nivel general no es parte del carácter: 0 dB en la media de 300 Hz a 3 kHz.
        public static double[] Centrar(double[] db)
        {
            double media = Hz.Select((f, i) => new { f, i }).Where(x => x.f >= 300 && x.f <= 3000).Average(x => db[x.i]);
            return db.Select(v => v - media).ToArray();
        }

        // Un tercio de octava; una octava por encima de 8 kHz, donde los picos cambian de una oreja a otra.
        public static double[] Suavizar(double[] db)
        {
            return Hz.Select(f =>
            {
                double ancho = f > 8000 ? 0.5 : 1 / 6.0;
                return Hz.Select((g, i) => new { d = Math.Abs(Math.Log(g / f, 2)), v = db[i] }).Where(x => x.d <= ancho).Average(x => x.v);
            }).ToArray();
        }

        // ---------- guardar y leer ----------

        public const int LargoMaximoDelNombre = 28;
        public static bool Mismo(string a, string b) { return string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase); }

        // Devuelve null si el nombre vale, o qué hay que corregir.
        public static string PegaDelNombre(string nombre)
        {
            nombre = (nombre ?? "").Trim();
            if (nombre.Length == 0) return "Escribe un nombre.";
            if (nombre.Length > LargoMaximoDelNombre) return "Usa " + LargoMaximoDelNombre + " letras como máximo.";
            if (nombre.Any(c => c == '=' || char.IsControl(c))) return "Quita el signo = del nombre.";
            return Fabrica.Concat(new[] { M30x, SinCompensar }).Any(f => Mismo(f.Nombre, nombre)) ? "Ese nombre es de una firma de fábrica. Elige otro." : null;
        }

        public string EnLinea()
        {
            if (color == null) return Nombre + "=" + string.Join("|", new[] { Claves[(int)afinada] }.Concat(puntos.Select(b => b.EnTexto())));
            return Nombre + "=" + string.Join(";", color.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture)))
            + (Util == null ? "" : "|" + Util.Desde.ToString("0.0", CultureInfo.InvariantCulture) + ";" + Util.Hasta.ToString("0.0", CultureInfo.InvariantCulture) + string.Concat(Recortes.Select(b => "|" + b.EnTexto())));
        }

        // `leer` es la lectura del propio filtro. Las líneas ilegibles se saltan: una firma rota no impide abrir las demás.
        public static List<Firma> DesdeLineas(IEnumerable<string> lineas, Func<string, Ajuste> leer)
        {
            var firmas = new List<Firma>();
            foreach (string linea in lineas)
            {
                int igual = linea.IndexOf('=');
                if (igual < 0) continue;
                string nombre = linea.Substring(0, igual).Trim();
                double v = 0;
                string[] partes = linea.Substring(igual + 1).Split('|'), r = partes.Length > 1 ? partes[1].Split(';') : null;
                if (PegaDelNombre(nombre) != null || firmas.Any(f => Mismo(f.Nombre, nombre))) continue;
                int clave = Array.IndexOf(Claves, partes[0]);
                if (clave >= 0)
                {
                    Ajuste leido = leer("activo=1\nbandas=" + (partes.Length - 1) + "\n" + string.Concat(partes.Skip(1).Select(b => "banda=" + b + "\n")));
                    if (leido != null) firmas.Add(new Firma(nombre, leido.Bandas, (Base)clave));
                    continue;
                }
                double desde = 0, hasta = 0;
                bool conRango = r != null && r.Length == 2 && double.TryParse(r[0], NumberStyles.Float, CultureInfo.InvariantCulture, out desde) && double.TryParse(r[1], NumberStyles.Float, CultureInfo.InvariantCulture, out hasta) && desde >= 20 && desde < 1000 && hasta > 1000 && hasta <= 20000;
                if (r != null && !conRango) continue; // sin su límite podría subir lo que el parlante no da
                var valores = partes[0].Split(';').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && Math.Abs(v) < 100 ? v : double.NaN).ToArray();
                Ajuste bajadas = partes.Length > 2 ? leer("activo=1\nbandas=" + (partes.Length - 2) + "\n" + string.Concat(partes.Skip(2).Select(b => "banda=" + b + "\n"))) : null;
                if (partes.Length > 2 && bajadas == null) continue;
                if (valores.Length == Muestras && !valores.Any(double.IsNaN)) firmas.Add(new Firma(nombre, valores, true, conRango ? new Rango(desde, hasta) : null, bajadas == null ? null : bajadas.Bandas));
            }
            return firmas;
        }
    }
}
