// =======================================
// ventana / dominio — LAS ZONAS BORROSAS: las frecuencias en que un parlante zumba, y cuánto se baja cada una (puro)
// =======================================
// Las marca el usuario de oído. Son del parlante, no de la firma: se suman a su compensación.
// INVARIANTE: solo bajan. Marcar otra vez la misma zona la baja otro paso, hasta un tope.
// CRITERIO NUESTRO: pasos de 3 dB, 9 como mucho, un tercio de octava de ancho y 6 zonas. Más que eso ya no es un zumbido: es el parlante.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Ecualizador
{
    public sealed class ZonasBorrosas
    {
        public const double Paso = 3, Tope = 9, Q = 4, MismaZona = 0.2; // octavas
        public const int Maximas = 6;
        private readonly List<Banda> zonas;
        public ZonasBorrosas(IEnumerable<Banda> yaBajadas) { zonas = yaBajadas.ToList(); }
        public Banda[] Recortes { get { return zonas.OrderBy(z => z.Hz).ToArray(); } }

        // Devuelve null si se bajó, o por qué no.
        public string Marcar(double hz)
        {
            int i = zonas.FindIndex(z => Math.Abs(Math.Log(z.Hz / hz, 2)) <= MismaZona);
            if (i >= 0 && zonas[i].Db <= -Tope) return "Esa zona ya está bajada " + Tope + " dB, el máximo. Si sigue sonando mal, baja un poco Windows.";
            if (i < 0 && zonas.Count >= Maximas) return "Ya hay " + Maximas + " zonas. Quita alguna, o baja un poco Windows: con tantas, lo que se queda corto es el parlante entero.";
            if (i < 0) zonas.Add(new Banda(Forma.Campana, hz, Q, -Paso)); else zonas[i] = zonas[i].ConPunto(zonas[i].Hz, Math.Max(-Tope, zonas[i].Db - Paso));
            return null;
        }
        public void Quitar(Banda zona) { zonas.Remove(zona); }
    }
}
