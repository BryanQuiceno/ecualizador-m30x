// =======================================
// ventana / infraestructura — EL VOLUMEN DE WINDOWS de la salida actual, y si hay algo sonando por ella
// =======================================
// Queda atado a la salida que había al crearlo: `MismaSalida` avisa si Windows ha pasado a otra.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ecualizador
{
    public sealed class VolumenDeWindows : IMandoDeVolumen, IDisposable
    {
        private const int EscuchaMs = 400, EsperaDeEngancheMs = 3000;
        private readonly string salida; private readonly IAudioEndpointVolume volumen;

        public VolumenDeWindows()
        {
            salida = Wasapi.SalidaActual().Id;
            var enumerador = (IMMDeviceEnumerator)new EnumeradorDeAparatos(); IMMDevice d = null;
            try
            {
                d = Wasapi.Predeterminado(enumerador, Wasapi.Salidas); object o; Guid i = typeof(IAudioEndpointVolume).GUID;
                Marshal.ThrowExceptionForHR(d.Activate(ref i, 23, IntPtr.Zero, out o)); volumen = (IAudioEndpointVolume)o;
            }
            finally { foreach (object o in new object[] { d, enumerador }) if (o != null) Marshal.ReleaseComObject(o); }
        }

        public double Db
        {
            get { float x; Marshal.ThrowExceptionForHR(volumen.GetMasterVolumeLevel(out x)); return x; }
            set { Marshal.ThrowExceptionForHR(volumen.SetMasterVolumeLevel((float)value, IntPtr.Zero)); }
        }
        public double Porcentaje { get { float x; Marshal.ThrowExceptionForHR(volumen.GetMasterVolumeLevelScalar(out x)); return x * 100; } set { Marshal.ThrowExceptionForHR(volumen.SetMasterVolumeLevelScalar((float)(Math.Max(0, Math.Min(100, value)) / 100), IntPtr.Zero)); } }
        public bool MismaSalida { get { return Wasapi.SalidaActual().Id == salida; } }

        // Si no se puede escuchar la salida, se contesta que suena: ante la duda no se sube.
        public double Sonando()
        {
            // Una escucha nueva cada vez: la anterior aún retendría el pico del último barrido.
            using (var escucha = new EscuchaDeSalida { Escuchando = true })
            {
            var nada = new double[Analizador.Puntos]; double pico, hz = 0, mayor = Analizador.Suelo;
            for (int t = 0; t < EsperaDeEngancheMs && hz == 0; t += 50) { escucha.Leer(nada, out pico, out hz); if (hz == 0) Thread.Sleep(50); }
            if (hz == 0) return 0;
            for (int t = 0; t < EscuchaMs; t += 40) { Thread.Sleep(40); escucha.Leer(nada, out pico, out hz); mayor = Math.Max(mayor, pico); }
            return mayor;
            }
        }

        public void Dispose() { Marshal.ReleaseComObject(volumen); }
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr aviso);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr aviso);
        [PreserveSig] int GetChannelCount(out uint canales);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr contexto);
        [PreserveSig] int SetMasterVolumeLevelScalar(float nivel, IntPtr contexto);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float nivel);
    }
}
