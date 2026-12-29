// =======================================
// ventana / dominio — EL AJUSTE que se escribe para el filtro: ecualización y firma (puro)
// =======================================
//
// INVARIANTE: `EnTexto` escribe las claves que lee filtro/dominio/ajuste.h, con punto decimal
// aunque Windows esté en español (una coma haría que el filtro rechazara el fichero). La lectura
// NO se repite aquí: la hace el propio filtro (MotorNativo), para que haya una sola regla.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Ecualizador
{
    // Mismo orden que Forma en filtro/dominio/ajuste.h.
    public enum Forma { Campana, EstanteGrave, EstanteAgudo, CorteGrave, CorteAgudo, Muesca, Inclinacion }

    public sealed class Banda
    {
        public const double HzMin = 20, HzMax = 20000, QMin = 0.2, QMax = 16, DbMax = 18, QNeutra = 0.71;
        private static readonly string[] Claves = { "campana", "estante-grave", "estante-agudo", "corte-grave", "corte-agudo", "muesca", "inclinacion" };
        public static readonly string[] Nombres = { "Campana", "Estante grave", "Estante agudo", "Corte de graves", "Corte de agudos", "Muesca", "Inclinación" };
        public static readonly int[] Pendientes = { 6, 12, 18, 24, 36, 48 };

        public readonly Forma Forma;
        public readonly double Hz, Q, Db;
        public readonly int Pendiente;
        public readonly bool Activa;

        public Banda(Forma forma, double hz, double q, double db, int pendiente = 12, bool activa = true)
        {
            Forma = forma;
            Hz = Math.Round(Acotar(hz, HzMin, HzMax, 1000), 1);
            Q = Math.Round(Acotar(q, QMin, QMax, 1), 2);
            Db = Math.Round(Acotar(db, -DbMax, DbMax, 0), 1);
            Pendiente = Pendientes.OrderBy(p => Math.Abs(p - pendiente)).First();
            Activa = activa;
        }

        public bool TieneGanancia { get { return Forma <= Forma.EstanteAgudo || Forma == Forma.Inclinacion; } }
        public bool TienePendiente { get { return Forma == Forma.CorteGrave || Forma == Forma.CorteAgudo; } }
        public bool TieneQ { get { return Forma != Forma.Inclinacion && !(TienePendiente && Pendiente == 6); } }
        public string Nombre { get { return Nombres[(int)Forma]; } }
        // El realce exacto en los agudos cambia de una oreja a otra y con la colocación (docs/sonido.md).
        public bool Quisquillosa { get { return Activa && Forma == Forma.Campana && Hz > 8000 && Q > 4 && Db != 0; } }

        public Banda ConPunto(double hz, double db) { return new Banda(Forma, hz, Q, TieneGanancia ? db : Db, Pendiente, Activa); }
        public Banda ConQ(double q) { return new Banda(Forma, Hz, q, Db, Pendiente, Activa); }
        public Banda ConPendiente(int p) { return new Banda(Forma, Hz, Q, Db, p, Activa); }
        public Banda ConActiva(bool activa) { return new Banda(Forma, Hz, Q, Db, Pendiente, activa); }
        public Banda ConForma(Forma forma)
        {
            // Una campana estrecha convertida en estante o corte resonaría: se vuelve a la Q sin realce.
            bool estrecha = forma != Forma.Campana && forma != Forma.Muesca && Q > 1.5;
            return new Banda(forma, Hz, estrecha ? QNeutra : Q, Db, Pendiente, Activa);
        }

        public string EnTexto()
        {
            Func<double, string, string> n = (v, f) => v.ToString(f, CultureInfo.InvariantCulture);
            return Claves[(int)Forma] + ";" + n(Hz, "0.0") + ";" + n(Q, "0.00") + ";" + n(Db, "0.0") + ";" + Pendiente + ";" + (Activa ? "1" : "0");
        }

        private static double Acotar(double v, double min, double max, double siNoEsNumero)
        {
            return double.IsNaN(v) ? siNoEsNumero : Math.Max(min, Math.Min(max, v));
        }
    }

    public sealed class Ajuste
    {
        public const int BandasMaximas = 24;
        public readonly bool Activo;
        public readonly Banda[] Bandas, Firma;

        public Ajuste(bool activo, IEnumerable<Banda> bandas, IEnumerable<Banda> firma = null)
        {
            Activo = activo;
            Firma = (firma ?? new Banda[0]).ToArray();
            Bandas = bandas.ToArray();
            if (Bandas.Length > BandasMaximas) throw new ArgumentException("Un ajuste admite 24 bandas.");
        }

        public static bool Iguales(IEnumerable<Banda> a, IEnumerable<Banda> b)
        {
            return a.Select(x => x.EnTexto()).SequenceEqual(b.Select(x => x.EnTexto()));
        }

        // `cabecera`: líneas «clave=valor» que solo lee la ventana.
        public string EnTexto(string cabecera = "", double atenuacion = 0, int solo = -1, double volumen = 0)
        {
            return "version=3\n" + cabecera + "activo=" + (Activo ? "1" : "0")
                + "\natenuacion=" + atenuacion.ToString("0.00", CultureInfo.InvariantCulture) + (volumen > 0 ? "\nvolumen=" + volumen.ToString("0.0", CultureInfo.InvariantCulture) : "") + "\nsolo=" + solo
                + "\nbandas=" + Bandas.Length + "\n" + string.Concat(Bandas.Select(b => "banda=" + b.EnTexto() + "\n"))
                + "firmas=" + Firma.Length + "\n" + string.Concat(Firma.Select(b => "firma=" + b.EnTexto() + "\n"));
        }
    }
}
