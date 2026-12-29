// =======================================
// ventana / dominio — LEER LA FIRMA de un auricular desde un fichero de AutoEq (puro)
// =======================================
//
// Dos ficheros sirven, y de los dos sale lo mismo, cuánto se aparta del neutro:
//   · la medición (.csv) con la columna «error», o con «raw» y «target»
//   · el «ParametricEQ.txt»: es lo que llevaría ese auricular al neutro, así que su firma es justo lo contrario
// INVARIANTE: una medición sin objetivo se rechaza. Cada aparato de medida tiene el suyo, y sin él la firma sería falsa.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Ecualizador
{
    public static class LectorDeFirmas
    {
        // Devuelve el color sobre Firma.Hz, o null con el motivo en `pega`.
        public static double[] Leer(string texto, Func<Banda[], double[], double[]> curva, out string pega)
        {
            pega = null;
            var bandas = Importador.Leer(texto).Bandas;
            if (bandas.Count > 0) return curva(bandas.ToArray(), Firma.Hz).Select(v => -v).ToArray();

            string[] lineas = texto.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            if (lineas.Length < 2) { pega = "Ese fichero está vacío."; return null; }
            char separador = lineas[0].Contains(';') ? ';' : ',';
            string[] titulos = lineas[0].ToLowerInvariant().Split(separador).Select(t => t.Trim(' ', '"', '\uFEFF')).ToArray();
            int hz = Array.IndexOf(titulos, "frequency"), error = Array.IndexOf(titulos, "error"), crudo = Array.IndexOf(titulos, "raw"), meta = Array.IndexOf(titulos, "target");
            if (hz < 0) { pega = "No reconozco ese fichero. Sirven el «ParametricEQ.txt» y la medición .csv de AutoEq."; return null; }
            if (error < 0 && (crudo < 0 || meta < 0)) { pega = "Esa medición no trae su objetivo, así que no se sabe qué parte es del auricular. Usa el «ParametricEQ.txt» de ese modelo."; return null; }

            var puntos = new SortedDictionary<double, double>();
            foreach (string linea in lineas.Skip(1))
            {
                string[] c = linea.Split(separador);
                double f, a, b = 0;
                if (!Numero(c, hz, out f) || !Numero(c, error >= 0 ? error : crudo, out a) || (error < 0 && !Numero(c, meta, out b)) || f <= 0) continue;
                puntos[f] = a - b;
            }
            if (puntos.Count < 20 || puntos.Keys.First() > 60 || puntos.Keys.Last() < 12000) { pega = "La medición es demasiado corta: hace falta de 60 Hz a 12 kHz como mínimo."; return null; }
            double[] x = puntos.Keys.ToArray(), y = puntos.Values.ToArray();
            return Firma.Hz.Select(f => Interpolar(x, y, f)).ToArray();
        }

        public static string NombreDesde(string fichero)
        {
            string n = Regex.Replace(Path.GetFileNameWithoutExtension(fichero), @"[\s_-]*(ParametricEQ|FixedBandEQ)$", "", RegexOptions.IgnoreCase).Replace("=", " ").Trim();
            return n.Length <= Firma.LargoMaximoDelNombre ? n : n.Substring(0, Firma.LargoMaximoDelNombre).Trim();
        }

        public static double Interpolar(double[] x, double[] y, double f)
        {
            int i = Array.BinarySearch(x, f);
            if (i >= 0) return y[i];
            i = ~i;
            if (i == 0) return y[0];
            if (i == x.Length) return y[y.Length - 1];
            return y[i - 1] + (y[i] - y[i - 1]) * Math.Log(f / x[i - 1]) / Math.Log(x[i] / x[i - 1]);
        }

        private static bool Numero(string[] c, int i, out double v)
        {
            v = 0;
            return i < c.Length && double.TryParse(c[i].Trim(' ', '"'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && Math.Abs(v) < 1e6;
        }
    }
}
