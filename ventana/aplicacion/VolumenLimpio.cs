// =======================================
// ventana / aplicacion — VOLUMEN MÁXIMO LIMPIO: hasta dónde se puede subir Windows antes de que los parlantes ensucien el sonido
// =======================================
//
// Toca el mismo barrido cada vez más fuerte, subiendo el volumen de Windows, y mira cuánto distorsiona. Suena con la firma y la compensación que
// tenga puestas el usuario, y con la barra VOLUMEN a 0 (la pone quien llama). Vale para la perilla de los parlantes como esté.
// INVARIANTES (va a sonar fuerte):
//  - Empieza muy bajo y sube de 6 en 6 dB, y de 3 en 3 desde -24. En cuanto algo se pasa, para. Nunca se salta un escalón.
//  - Un golpe de ruido no cuenta: si un escalón sale sucio, se repite sin subir, y solo para si sale sucio dos veces seguidas.
//  - Lo mismo con la fuerza: solo se cree que el parlante ya no da más si dos escalones seguidos suenan bastante menos fuerte de lo que toca.
//  - El volumen del usuario vuelve después de CADA barrido, no al final: si el programa se corta entre dos, no se queda alto.
//  - No sube si hay otra cosa sonando ni si Windows ha cambiado de salida (podrían ser los auriculares).
// CRITERIO NUESTRO, no un hecho: ensucia con más del 3 % de distorsión, o del 10 % en graves, donde se nota menos. El 3 % puede no oírse, y una taza que
// vibre en la mesa cuenta como distorsión: por eso es orientativa y la que manda es la prueba a mano.

using System;
using System.Linq;

namespace Ecualizador
{
    // El volumen de la salida que está usando Windows.
    public interface IMandoDeVolumen
    {
        double Db { get; set; }          // 0 es el máximo
        double Porcentaje { get; set; }  // el número que enseña Windows
        bool MismaSalida { get; }
        double Sonando();                // pico de lo que suena ahora, en dBFS
    }

    public enum FinDeSubida { Distorsion, NoSubeMas, SaturaElMicro, Maximo, Parado }

    public sealed class VolumenLimpio
    {
        public const int LosDos = -1;
        public const double NivelDelBarrido = -6; // dBFS: de media, tan fuerte como música muy comprimida
        public static readonly double[] Escalones = { -42, -36, -30, -24, -21, -18, -15, -12, -9, -6, -3, 0 };
        private const double Largo = 2.5, SaturaElMicro = 0.89, Callado = -70, ClaridadParaCreer = 30, SePierde = 0.8;
        private const int Seguidos = 3; // puntos vecinos, un cuarto de octava: uno suelto puede ser un hueco de la sala
        private readonly ILaboratorio lab; private readonly IMandoDeVolumen mando; private readonly double hzDesde, barra;
        private readonly Barrido barrido; private readonly double[] senal;

        public event Action<double, double> Sube = delegate { };  // porcentaje de Windows y dB del escalón que va a sonar
        public double? LimpioPorcentaje { get; private set; }     // null: no hubo ninguno limpio y comprobado
        public double LimpioDb { get; private set; }
        public double LimpioConBarra { get; private set; }        // el mismo tope, si se deja la barra VOLUMEN como la tiene
        public FinDeSubida Fin { get; private set; }
        public double RotoPorcentaje { get; private set; }        // dónde se paró
        public double HzRoto { get; private set; }
        public double CuantoRoto { get; private set; }            // % de distorsión, o dB que subió de verdad si no sube más
        public double DebiaSubir { get; private set; }

        public VolumenLimpio(ILaboratorio lab, IMandoDeVolumen mando, Rango util, double barra = 0)
        {
            this.lab = lab; this.barra = barra; this.mando = mando; hzDesde = util == null ? 80 : util.Desde;
            barrido = new Barrido(lab.Muestreo, Largo); double g = Math.Pow(10, NivelDelBarrido / 20); senal = barrido.Senal.Select(x => x * g).ToArray();
        }

        public static double Limite(double hz) { return hz < 200 ? 10 : 3; }

        public void Buscar()
        {
            Subir();
            if (LimpioPorcentaje != null) LimpioConBarra = barra > 0 ? Con(LimpioDb - barra, () => mando.Porcentaje) : LimpioPorcentaje.Value;
        }

        private T Con<T>(double db, Func<T> hacer) { double suyo = mando.Db; try { mando.Db = db; return hacer(); } finally { mando.Db = suyo; } }

        private void Subir()
        {
            LimpioPorcentaje = null; Fin = FinDeSubida.Maximo; bool seOyo = false;
            bool dudoso = false; var pasos = new System.Collections.Generic.List<Paso>();
            for (int e = 0; e < Escalones.Length; e++)
            {
                double db = Escalones[e];
                double porcentaje; double[][] oido;
                try { oido = Sonar(db, out porcentaje); }
                catch (OperationCanceledException) { Fin = FinDeSubida.Parado; return; }
                double pico = oido.Max(o => o.Max(x => Math.Abs(x)));
                if (pico > SaturaElMicro) { Acabar(FinDeSubida.SaturaElMicro, porcentaje, 0, 0); return; }
                Distorsion d = oido.Select(o => barrido.Distorsionar(o, hzDesde, Limite)).OrderByDescending(x => x.Claridad).First();
                int peor = Peor(d.Porcentaje);
                Registro.Anotar("VOLUMEN", "Windows " + Registro.N(porcentaje) + " % (" + Registro.N(db) + " dB): claridad " + Registro.N(d.Claridad) + ", nivel " + Registro.N(d.Nivel) + ", peor distorsión "
                    + (peor < 0 ? "sin datos" : Registro.N(d.Porcentaje[peor]) + " % en " + Registro.N(Firma.Hz[peor]) + " Hz") + ", se ve en " + d.Porcentaje.Count(x => !double.IsNaN(x)) + " puntos, micro " + Registro.N(20 * Math.Log10(pico + 1e-9)));
                if (d.Claridad < ClaridadParaCreer) continue; // aún no se oye bastante para juzgar
                int roto = Rota(d.Porcentaje);
                if (roto >= 0 && !dudoso) { dudoso = true; e--; continue; }
                dudoso = false; pasos.Add(new Paso { Db = db, Nivel = d.Nivel, Porcentaje = porcentaje, SeVe = peor >= 0 });
                int tope = DondeSeQueda(pasos.Select(x => x.Db).ToArray(), pasos.Select(x => x.Nivel).ToArray());
                if (tope >= 0)
                {
                    Paso bueno = pasos[tope], ultimo = pasos[pasos.Count - 1]; Acabar(FinDeSubida.NoSubeMas, ultimo.Porcentaje, 0, ultimo.Nivel - bueno.Nivel); DebiaSubir = ultimo.Db - bueno.Db;
                    LimpioPorcentaje = bueno.SeVe ? bueno.Porcentaje : (double?)null; LimpioDb = bueno.Db; return;
                }
                if (roto >= 0) { Acabar(FinDeSubida.Distorsion, porcentaje, Firma.Hz[roto], d.Porcentaje[roto]); return; }
                seOyo = true;
                if (peor >= 0) { LimpioPorcentaje = porcentaje; LimpioDb = db; }
            }
            if (!seOyo) throw new NoSePuedeMedir("El micrófono casi no oye los parlantes ni al máximo. Mira que esté encendido, conectado y con la perilla de los parlantes subida.");
            RotoPorcentaje = 100;
        }

        private struct Paso { public double Db, Nivel, Porcentaje; public bool SeVe; }

        // El último escalón que aún sonó tan fuerte como tocaba, si los dos últimos se quedaron cortos; si no, -1.
        public static int DondeSeQueda(double[] db, double[] nivel)
        {
            Func<int, bool> corto = i => db[i] - db[i - 1] - (nivel[i] - nivel[i - 1]) >= SePierde; int n = db.Length;
            return n >= 3 && corto(n - 1) && corto(n - 2) ? n - 3 : -1;
        }

        private void Acabar(FinDeSubida fin, double porcentaje, double hz, double cuanto) { Fin = fin; RotoPorcentaje = porcentaje; HzRoto = hz; CuantoRoto = cuanto; }

        private double[][] Sonar(double db, out double porcentaje)
        {
            if (!mando.MismaSalida) throw new NoSePuedeMedir("Windows ha cambiado de salida de sonido. Lo dejo aquí para no sonar fuerte donde no toca.");
            if (mando.Sonando() > Callado) throw new NoSePuedeMedir("Hay otra cosa sonando y al subir el volumen sonaría muy fuerte. Pausa la música y los vídeos, y repite.");
            double p = 0; double[][] oido = Con(db, () => { p = mando.Porcentaje; Sube(p, db); return lab.Sonar(senal, LosDos, Barrido.ColaCorta); });
            porcentaje = p; return oido;
        }

        private static int Peor(double[] p) { int m = -1; for (int i = 0; i < p.Length; i++) if (!double.IsNaN(p[i]) && (m < 0 || p[i] / Limite(Firma.Hz[i]) > p[m] / Limite(Firma.Hz[m]))) m = i; return m; }

        // El peor punto de los tramos que se pasan de verdad, o -1.
        private static int Rota(double[] p)
        {
            int m = -1;
            for (int i = 0; i + Seguidos <= p.Length; i++)
            {
                if (!Enumerable.Range(i, Seguidos).All(j => p[j] > Limite(Firma.Hz[j]))) continue; // con NaN también es falso
                for (int j = i; j < i + Seguidos; j++) if (m < 0 || p[j] / Limite(Firma.Hz[j]) > p[m] / Limite(Firma.Hz[m])) m = j;
            }
            return m;
        }
    }
}
