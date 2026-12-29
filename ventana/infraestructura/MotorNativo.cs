// =======================================
// ventana / infraestructura — MOTOR: usa las funciones del propio filtro
// =======================================
//
// La DLL está junto al ejecutable. Aquí se carga solo para calcular; el sonido lo procesa la
// copia que carga Windows. INVARIANTE: se carga por ruta completa, nunca buscando por el sistema.

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Ecualizador
{
    public static class MotorNativo
    {
        private const string Dll = "EcualizadorM30x.dll";

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string ruta);
        [DllImport(Dll, ExactSpelling = true)]
        private static extern int CurvaDelAjuste(byte[] texto, int largo, double muestreo, int banda, double[] hz, double[] db, int puntos, out double margen, out double sonoridad);
        [DllImport(Dll, ExactSpelling = true)]
        private static extern int LeerAjuste(byte[] texto, int largo, int capa, double[] bandas, out int activo);
        [DllImport(Dll, ExactSpelling = true)]
        private static extern int AjustarBandas(double[] hz, double[] db, int puntos, int maximas, double[] bandas);

        // La frecuencia a la que trabaja la salida; la actualiza quien escucha el sonido.
        public static double Muestreo = 44100;

        public static bool Cargar()
        {
            return LoadLibraryW(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Dll)) != IntPtr.Zero;
        }

        // `db`: lo que sube o baja cada zona, sin el margen. Con `banda` >= 0, solo la de esa banda.
        public static void Curva(Ajuste ajuste, int banda, double[] hz, double[] db, out double margen, out double sonoridad)
        {
            byte[] texto = Encoding.ASCII.GetBytes(ajuste.EnTexto());
            if (CurvaDelAjuste(texto, texto.Length, Muestreo, banda, hz, db, hz.Length, out margen, out sonoridad) == 0)
                throw new InvalidOperationException("El filtro no entiende el ajuste que escribe la ventana.");
        }

        public static double Sonoridad(Ajuste ajuste)
        {
            double margen, sonoridad;
            Curva(ajuste, -1, new double[0], new double[0], out margen, out sonoridad);
            return sonoridad;
        }

        public static Ajuste Leer(byte[] texto)
        {
            double[] d = new double[Ajuste.BandasMaximas * 6], f = new double[Ajuste.BandasMaximas * 6];
            int activo, n = LeerAjuste(texto, texto.Length, 0, d, out activo), nf = LeerAjuste(texto, texto.Length, 1, f, out activo);
            return n < 0 ? null : new Ajuste(activo == 1, Desde(d, n), Desde(f, nf));
        }

        private static Banda[] Desde(double[] d, int n)
        {
            return Enumerable.Range(0, n).Select(i => new Banda((Forma)(int)d[i * 6], d[i * 6 + 1], d[i * 6 + 2], d[i * 6 + 3], (int)d[i * 6 + 4], d[i * 6 + 5] == 1)).ToArray();
        }

        // `referencias`: el texto de referencias.csv (hz;bose;harman). Lo que lleva los M30x al neutro es, al revés, su color.
        public static TallerDeFirmas Taller(string referencias)
        {
            double[][] t = referencias.Split('\n').Where(l => l.Length > 0 && l[0] != '#')
                .Select(l => l.Split(';').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();
            double[] hz = t.Select(x => x[0]).ToArray(), color = t.Select(x => -x[2]).ToArray(), bose = t.Select(x => x[1] - x[2]).ToArray();
            return new TallerDeFirmas
            {
                ColorM30x = Firma.Hz.Select(f => LectorDeFirmas.Interpolar(hz, color, f)).ToArray(),
                ColorBose = Firma.Hz.Select(f => LectorDeFirmas.Interpolar(hz, bose, f)).ToArray(),
                Curva = (bandas, donde) => { double m, s; var db = new double[donde.Length]; Curva(new Ajuste(true, bandas), -1, donde, db, out m, out s); return db; },
                Ajustar = (donde, db, maximas) =>
                {
                    var d = new double[Ajuste.BandasMaximas * 6];
                    int n = AjustarBandas(donde, db, donde.Length, maximas, d);
                    if (n < 0) throw new InvalidOperationException("El filtro no pudo calcular la firma.");
                    return Desde(d, n);
                },
            };
        }
    }
}
