// =======================================
// ventana / infraestructura — REGISTRO EN DISCO: `registro.txt`, junto a los ajustes
// =======================================
//
// COMPORTAMIENTO AUTOMÁTICO: al pasar de medio mega pasa a `registro-anterior.txt`, y el anterior a ese desaparece. Nunca ocupa más de un mega.

using System;
using System.IO;
using System.Text;

namespace Ecualizador
{
    public sealed class RegistroEnDisco
    {
        private readonly long tope;
        private readonly string ruta, anterior;
        private readonly object cerrojo = new object();

        public RegistroEnDisco(string carpeta, long tope = 512 * 1024) { ruta = Path.Combine(carpeta, "registro.txt"); anterior = Path.Combine(carpeta, "registro-anterior.txt"); this.tope = tope; }

        public void Escribir(string linea)
        {
            lock (cerrojo)
            {
                try
                {
                    var f = new FileInfo(ruta);
                    if (f.Exists && f.Length > tope) { File.Delete(anterior); File.Move(ruta, anterior); }
                    File.AppendAllText(ruta, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + linea.Replace("\r", "").Replace("\n", " / ") + "\r\n", Encoding.UTF8);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // el registro nunca estorba
            }
        }
    }
}
