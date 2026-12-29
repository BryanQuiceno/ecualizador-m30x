// =======================================
// ventana / infraestructura — ALMACÉN: ajuste.txt (lo lee el filtro) y firmas.txt (solo la ventana)
// =======================================
//
// INVARIANTE: se escribe en un fichero aparte y se cambia de golpe; el filtro nunca ve uno a medias.
// Una salida con ajuste propio usa «ajuste-{id}.txt», que crea el instalador; las demás, «ajuste.txt». El filtro sigue la MISMA regla.
// Reintenta 5 veces en 100 ms porque el filtro puede tenerlo abierto justo en ese instante.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Ecualizador
{
    public sealed class AlmacenEnDisco : IAlmacen
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private readonly string carpeta, firmas;
        private string ajuste, apartado;

        public static string CarpetaDelSistema
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Ecualizador M30x"); }
        }

        public AlmacenEnDisco(string carpeta)
        {
            Directory.CreateDirectory(carpeta);
            this.carpeta = carpeta;
            CambiarDeSalida(null);
            firmas = Path.Combine(carpeta, "firmas.txt");
        }

        public bool CambiarDeSalida(string id)
        {
            string antes = ajuste, propio = id == null ? null : Path.Combine(carpeta, "ajuste-" + id + ".txt");
            ajuste = propio != null && File.Exists(propio) ? propio : Path.Combine(carpeta, "ajuste.txt");
            apartado = ajuste.Substring(0, ajuste.Length - 4) + "-apartado.txt";
            return antes != ajuste;
        }

        public Guardado LeerAjuste()
        {
            Devolver(); // si el programa se cortó midiendo un parlante
            if (!File.Exists(ajuste)) return null;
            byte[] texto = File.ReadAllBytes(ajuste);
            Ajuste leido = MotorNativo.Leer(texto);
            if (leido == null) return null;
            string[] lineas = Utf8.GetString(texto).Split('\n');
            Func<string, string> valor = clave => { string l = lineas.FirstOrDefault(x => x.StartsWith(clave + "=", StringComparison.Ordinal)); return l == null ? null : l.Substring(clave.Length + 1).Trim(); };
            double volumen; double.TryParse(valor("volumen"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out volumen);
            return new Guardado { Ajuste = leido, Volumen = volumen, ConEcualizacion = valor("perfil") != null, Firma = valor("nombre-firma"), Aparato = valor("aparato") ?? (valor("salida") == "parlantes" ? Firma.SinCompensar.Nombre : "") }; // `salida`: así se guardó unas horas el 28/12/2026
        }

        public List<Firma> LeerFirmas() { return File.Exists(firmas) ? Firma.DesdeLineas(File.ReadAllLines(firmas, Utf8), t => MotorNativo.Leer(Utf8.GetBytes(t))) : new List<Firma>(); }
        public void GuardarFirmas(IEnumerable<Firma> lista) { Cambiar(firmas, string.Concat(lista.Select(f => f.EnLinea() + "\n"))); }

        public void Apartar() { if (File.Exists(ajuste)) Cambiar(apartado, File.ReadAllText(ajuste, Utf8)); }
        public void Devolver()
        {
            if (!File.Exists(apartado)) return;
            Cambiar(ajuste, File.ReadAllText(apartado, Utf8));
            File.Delete(apartado);
        }

        public void GuardarAjuste(string texto) { Cambiar(ajuste, texto); }

        private static void Cambiar(string ruta, string texto)
        {
            string nuevo = ruta + ".nuevo";
            for (int intento = 1; ; intento++)
            {
                try
                {
                    File.WriteAllText(nuevo, texto, Utf8);
                    if (File.Exists(ruta)) File.Replace(nuevo, ruta, null); else File.Move(nuevo, ruta);
                    return;
                }
                catch (IOException) { if (intento == 5) throw; Thread.Sleep(20); }
            }
        }
    }
}
