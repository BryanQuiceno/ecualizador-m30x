// =======================================
// ventana / infraestructura — ABRIR CON WINDOWS (registro del usuario, sin administrador)
// =======================================
//
// Apagado de fábrica. Encendido, Windows abre la ventana ya escondida junto al reloj al iniciar sesión.
// NO hace falta para que suene: el filtro lo carga Windows por su cuenta.
// El Administrador de tareas puede desactivarlo sin borrar la entrada (`Aprobados`, primer byte impar):
// se tiene en cuenta para que la opción no diga «sí» cuando es «no».

using Microsoft.Win32;

namespace Ecualizador
{
    public sealed class ArranqueConWindows
    {
        public const string Opcion = "--minimizado";
        private const string Nombre = "Ecualizador M30x"; // también en instalador/desinstalar.ps1
        private readonly string entradas, aprobados, orden;

        public ArranqueConWindows(string programa, string raiz = @"Software\Microsoft\Windows\CurrentVersion")
        {
            entradas = raiz + @"\Run"; aprobados = raiz + @"\Explorer\StartupApproved\Run";
            orden = "\"" + programa + "\" " + Opcion;
        }

        public bool Activo
        {
            get
            {
                using (var e = Registry.CurrentUser.OpenSubKey(entradas)) using (var a = Registry.CurrentUser.OpenSubKey(aprobados))
                {
                    var visto = a == null ? null : a.GetValue(Nombre) as byte[];
                    bool desactivado = visto != null && visto.Length > 0 && (visto[0] & 1) == 1;
                    return e != null && string.Equals(e.GetValue(Nombre) as string, orden, System.StringComparison.OrdinalIgnoreCase) && !desactivado;
                }
            }
            set
            {
                using (var a = Registry.CurrentUser.OpenSubKey(aprobados, true)) if (a != null) a.DeleteValue(Nombre, false);
                using (var e = Registry.CurrentUser.CreateSubKey(entradas)) if (value) e.SetValue(Nombre, orden); else e.DeleteValue(Nombre, false);
            }
        }
    }
}
