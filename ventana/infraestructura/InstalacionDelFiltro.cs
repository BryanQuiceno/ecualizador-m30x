// =======================================
// ventana / infraestructura — ¿ESTÁ PUESTO EL FILTRO? (solo lee el registro)
// =======================================
//
// Dice si Windows tiene el filtro asignado a la salida que está sonando. NO demuestra que esté sonando: una
// actualización de Windows puede quitar piezas, y por eso existe el estado «incompleto».

using Microsoft.Win32;

namespace Ecualizador
{
    public enum EstadoDelFiltro { SinInstalar, Incompleto, Instalado, OtraSalida } // OtraSalida: funciona, pero no en la que suena ahora

    public static class InstalacionDelFiltro
    {
        private const string Clsid = "{5B0E6C0D-7C39-4B5E-9C59-6D3A30D1E2F7}";
        private const string Salidas = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
        private const string FiltroDeSalida = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},2"; // el mismo que instalador/comun.ps1

        public static EstadoDelFiltro Consultar(string idDeSalida)
        {
            using (var raiz = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                bool registrado = Existe(raiz, @"SOFTWARE\Classes\CLSID\" + Clsid + @"\InprocServer32"), alguna = false, esta = false;
                using (var salidas = raiz.OpenSubKey(Salidas))
                    foreach (string id in salidas == null ? new string[0] : salidas.GetSubKeyNames())
                    {
                        string puesto = Valor(raiz, Salidas + "\\" + id + @"\FxProperties", FiltroDeSalida) as string;
                        if (!string.Equals(puesto, Clsid, System.StringComparison.OrdinalIgnoreCase)) continue;
                        alguna = true;
                        esta |= string.Equals(id, idDeSalida, System.StringComparison.OrdinalIgnoreCase);
                    }
                bool admitido = Equals(Valor(raiz, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Audio", "DisableProtectedAudioDG"), 1);
                if (registrado && alguna && admitido) return esta ? EstadoDelFiltro.Instalado : EstadoDelFiltro.OtraSalida;
                return registrado || alguna ? EstadoDelFiltro.Incompleto : EstadoDelFiltro.SinInstalar;
            }
        }

        private static bool Existe(RegistryKey raiz, string clave) { using (var k = raiz.OpenSubKey(clave)) return k != null; }
        private static object Valor(RegistryKey raiz, string clave, string nombre)
        {
            using (var k = raiz.OpenSubKey(clave)) return k == null ? null : k.GetValue(nombre);
        }
    }
}
