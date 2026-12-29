// =======================================
// ventana / infraestructura — ESCUCHA: copia lo que suena por la salida predeterminada (WASAPI loopback)
// =======================================
//
// PRIVACIDAD: solo mira la SALIDA (nunca un micrófono), no graba ni guarda nada: las muestras pasan al
// analizador y se pierden. Solo trabaja con la ventana a la vista.
// COMPORTAMIENTO AUTOMÁTICO: si cambia la salida predeterminada o se reinicia el sonido, vuelve a
// engancharse sola en menos de 2 s. En modo exclusivo no hay nada que copiar y el espectro se queda vacío.
// Medido el 28/12/2026: en este PC la copia se toma DESPUÉS del filtro.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ecualizador
{
    public sealed class EscuchaDeSalida : IDisposable
    {
        private const int CadenciaMs = 33, RepasoMs = 2000;
        private const uint Loopback = 0x00020000, Silencio = 2;
        private readonly object cerrojo = new object();
        private readonly AutoResetEvent despierta = new AutoResetEvent(false);
        private Thread hilo;
        private volatile bool fin, escuchando;
        private readonly double[] espectro = new double[Analizador.Puntos];
        private double pico = Analizador.Suelo, muestreo;

        public bool Escuchando
        {
            get { return escuchando; }
            set
            {
                escuchando = value;
                if (value && hilo == null) { hilo = new Thread(Trabajar) { IsBackground = true, Name = "Escucha de la salida" }; hilo.SetApartmentState(ApartmentState.MTA); hilo.Start(); }
                despierta.Set();
            }
        }

        // Copia la última lectura. `muestreoDeSalida` es 0 si todavía no se ha podido enganchar.
        public void Leer(double[] db, out double picoDb, out double muestreoDeSalida)
        {
            lock (cerrojo) { Array.Copy(espectro, db, db.Length); picoDb = pico; muestreoDeSalida = muestreo; }
        }

        public void Dispose() { fin = true; despierta.Set(); if (hilo != null) hilo.Join(1000); }

        private void Trabajar()
        {
            while (!fin)
            {
                if (!escuchando) { despierta.WaitOne(); continue; }
                try { Enganchar(); }
                catch (COMException) { }
                catch (InvalidCastException) { }
                if (!fin && escuchando) despierta.WaitOne(RepasoMs);
            }
        }

        private void Enganchar()
        {
            var enumerador = (IMMDeviceEnumerator)new EnumeradorDeAparatos();
            IMMDevice aparato = null; object oCliente = null, oCaptura = null; IntPtr formato = IntPtr.Zero;
            try
            {
                aparato = Wasapi.Predeterminado(enumerador, Wasapi.Salidas);
                string id = Wasapi.Id(aparato);
                Guid iCliente = typeof(IAudioClient).GUID, iCaptura = typeof(IAudioCaptureClient).GUID;
                Marshal.ThrowExceptionForHR(aparato.Activate(ref iCliente, 23, IntPtr.Zero, out oCliente));
                var cliente = (IAudioClient)oCliente;
                Marshal.ThrowExceptionForHR(cliente.GetMixFormat(out formato));
                int canales = Marshal.ReadInt16(formato, 2), hz = Marshal.ReadInt32(formato, 4), bits = Marshal.ReadInt16(formato, 14);
                if (bits != 32) return; // la mezcla de Windows es siempre coma flotante de 32 bits
                Marshal.ThrowExceptionForHR(cliente.Initialize(0, Loopback, 2000000, 0, formato, IntPtr.Zero));
                Marshal.ThrowExceptionForHR(cliente.GetService(ref iCaptura, out oCaptura));
                Marshal.ThrowExceptionForHR(cliente.Start());
                try { Copiar((IAudioCaptureClient)oCaptura, enumerador, id, canales, hz); }
                finally { cliente.Stop(); }
            }
            finally
            {
                if (formato != IntPtr.Zero) Marshal.FreeCoTaskMem(formato);
                foreach (object o in new[] { oCaptura, oCliente, aparato, enumerador }) if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        private void Copiar(IAudioCaptureClient captura, IMMDeviceEnumerator enumerador, string id, int canales, int hz)
        {
            var analizador = new Analizador(hz);
            var muestras = new float[0];
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            double antes = 0, repaso = 0;
            while (!fin && escuchando)
            {
                Thread.Sleep(CadenciaMs);
                bool hay = false;
                uint tramas;
                Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                while (tramas > 0)
                {
                    IntPtr datos; uint banderas; ulong a, b;
                    Marshal.ThrowExceptionForHR(captura.GetBuffer(out datos, out tramas, out banderas, out a, out b));
                    int n = (int)tramas * canales;
                    if (muestras.Length < n) muestras = new float[n];
                    if ((banderas & Silencio) != 0) Array.Clear(muestras, 0, n); else Marshal.Copy(datos, muestras, 0, n);
                    Marshal.ThrowExceptionForHR(captura.ReleaseBuffer(tramas));
                    analizador.Anadir(muestras, (int)tramas, canales);
                    hay = true;
                    Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                }
                double ahora = reloj.Elapsed.TotalSeconds;
                analizador.Calcular(ahora - antes, hay);
                antes = ahora;
                lock (cerrojo) { Array.Copy(analizador.Db, espectro, espectro.Length); pico = analizador.PicoDb; muestreo = hz; }
                if (ahora - repaso < RepasoMs / 1000.0) continue;
                repaso = ahora;
                IMMDevice actual = Wasapi.Predeterminado(enumerador, Wasapi.Salidas);
                bool otro = Wasapi.Id(actual) != id;
                Marshal.ReleaseComObject(actual);
                if (otro) return;
            }
        }
    }
}
