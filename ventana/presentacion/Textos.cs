// =======================================
// ventana / presentacion — CIFRAS: cómo se escriben y se leen Hz, dB y Q (puro)
// =======================================
// Al leer se admite coma o punto, «k» de kilo y las unidades: «1,2k», «1200 Hz», «+3.5 dB».

using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ecualizador
{
    public static class Textos
    {
        private static CultureInfo Aqui { get { return CultureInfo.CurrentCulture; } }
        public static string Hz(double hz)
        {
            return hz >= 1000 ? (hz / 1000).ToString(hz >= 10000 ? "0.0" : "0.00", Aqui) + " kHz" : hz.ToString(hz < 100 ? "0.0" : "0", Aqui) + " Hz";
        }
        public static string Db(double db) { return (db > 0.04 ? "+" : db < -0.04 ? "−" : "") + Math.Abs(db).ToString("0.0", Aqui) + " dB"; }
        public static string Q(double q) { return q.ToString("0.00", Aqui); }

        public static bool Leer(string texto, out double valor)
        {
            valor = 0;
            var m = Regex.Match((texto ?? "").Trim().Replace('−', '-'), @"^([-+]?\d+(?:[.,]\d+)?)\s*(k?)\s*(hz|db)?$", RegexOptions.IgnoreCase);
            if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor)) return false;
            if (m.Groups[2].Length > 0) valor *= 1000;
            return true;
        }
    }
}
