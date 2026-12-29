// =======================================
// ventana / aplicacion — EL REGISTRO: qué hizo el usuario y qué midió el programa, para poder ver después por qué falló algo
// =======================================
//
// INVARIANTE: solo textos y cifras. Nunca sonido, ni nada que salga del PC. Anotar no falla ni frena: si no se puede escribir, se pierde la línea.
// Sin `Destino` (las pruebas, las capturas) no se guarda nada.

using System;
using System.Globalization;

namespace Ecualizador
{
    public static class Registro
    {
        public static Action<string> Destino;
        public static void Anotar(string que, string detalle = "") { Action<string> d = Destino; if (d != null) d(que + (detalle.Length > 0 ? ": " + detalle : "")); }
        public static string N(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
    }
}
