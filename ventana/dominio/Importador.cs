// =======================================
// ventana / dominio — IMPORTAR: perfiles de AutoEq y Equalizer APO («ParametricEQ.txt») (puro)
// =======================================
//
// Lee líneas como «Filter 1: ON PK Fc 105 Hz Gain 5.5 dB Q 0.70». Su Q es la misma que la nuestra
// (Audio EQ Cookbook), así que no se convierte. El «Preamp» se ignora: el margen lo calcula el filtro.
// INVARIANTE: lo que no se entiende se cuenta en `Saltadas` y se le dice al usuario; no se calla.

using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ecualizador
{
    public sealed class Importado
    {
        public readonly List<Banda> Bandas = new List<Banda>();
        public int Saltadas;
    }

    public static class Importador
    {
        private const RegexOptions Opciones = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        public static Importado Leer(string texto)
        {
            var salida = new Importado();
            foreach (string linea in texto.Split('\n'))
            {
                var m = Regex.Match(linea, @"^\s*Filter\s*\d*\s*:\s*(ON|OFF)\s+([A-Z]+)\b(.*)$", Opciones);
                if (!m.Success)
                {
                    if (Regex.IsMatch(linea, @"^\s*(GraphicEQ|Convolution|Include|Copy|Delay|VSTPlugin|Channel|Device)\s*:", Opciones)) salida.Saltadas++;
                    continue;
                }
                string tipo = m.Groups[2].Value.ToUpperInvariant();
                if (tipo == "NONE") continue;
                double? hz = Numero(m.Groups[3].Value, @"\bFc"), db = Numero(m.Groups[3].Value, @"\bGain"), q = Numero(m.Groups[3].Value, @"\bQ");
                Forma forma;
                switch (tipo)
                {
                    case "PK": case "PEQ": case "MODAL": forma = Forma.Campana; break;
                    case "LS": case "LSC": case "LSQ": forma = Forma.EstanteGrave; break;
                    case "HS": case "HSC": case "HSQ": forma = Forma.EstanteAgudo; break;
                    case "HP": case "HPQ": forma = Forma.CorteGrave; break;
                    case "LP": case "LPQ": forma = Forma.CorteAgudo; break;
                    case "NO": forma = Forma.Muesca; break;
                    default: salida.Saltadas++; continue;
                }
                bool faltaAlgo = hz == null || (forma <= Forma.EstanteAgudo && db == null) || (forma == Forma.Campana && q == null);
                if (faltaAlgo || salida.Bandas.Count == Ajuste.BandasMaximas) { salida.Saltadas++; continue; }
                salida.Bandas.Add(new Banda(forma, hz.Value, q ?? (forma == Forma.Muesca ? 30 : Banda.QNeutra), db ?? 0, 12, m.Groups[1].Value.ToUpperInvariant() == "ON"));
            }
            return salida;
        }

        private static double? Numero(string texto, string clave)
        {
            var m = Regex.Match(texto, clave + @"\s+([-+]?[\d.,]+)", Opciones);
            double v;
            return m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : (double?)null;
        }
    }
}
