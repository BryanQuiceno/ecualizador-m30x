// =======================================
// ventana / infraestructura — EL LABORATORIO: suena por la salida de siempre y a la vez graba el micro elegido
// =======================================
//
// PRIVACIDAD: es el ÚNICO sitio que abre un micrófono. Mientras dura cada barrido, y lo grabado vive en memoria hasta analizarlo;
// y mientras se ajusta la ganancia (`OirRuido`): de ahí solo salen la media y el pico, el sonido no se guarda ni un momento.
// Suena como cualquier programa, así que pasa por el filtro: por eso se puede medir con la compensación puesta.
// La salida y el micro pueden ser de tarjetas distintas (parlantes en el monitor, micro en la Scarlett): Windows iguala la frecuencia.
// COMPORTAMIENTO AUTOMÁTICO: antes de cada barrido manda 0,7 s de silencio, porque un monitor se come el principio al despertar. Tras cambiar el filtro espera 0,6 s para que ya suene con lo nuevo. `Parar` corta en menos de 0,1 s.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Ecualizador
{
    public sealed class Laboratorio : ILaboratorio
    {
        private const uint ConvertirMuestreo = 0x88000000, Silencio = 2; // que Windows iguale la frecuencia del micro a la de la salida
        private const uint Bucle = 0x00020000;
        private const int EsperaDelFiltroMs = 600, CadenciaMs = 100;
        private const double AntesDeSonar = 0.7, Margen = 0.2;
        private readonly string micro;
        private readonly Action<Banda[]> poner;
        private volatile bool parar;
        private bool enBucle; // pruebas: en vez del micro, lo que sale de Windows

        public double Muestreo { get; private set; }

        public Laboratorio(string idDelMicro, Action<Banda[]> poner)
        {
            micro = idDelMicro; this.poner = poner;
            Conectar(null, (cliente, formato, hz, canales) => Muestreo = hz);
        }

        public static Laboratorio SinMicro() { return new Laboratorio(null, b => { }) { enBucle = true }; }

        // Suena ruido rosa y, diez veces por segundo, da la media y el pico en dBFS de cada entrada, hasta que `sigue` diga que no.
        // Bloquea: va en su propio hilo. Al volver, ya está callado y el micro cerrado.
        public static void OirRuido(string idDelMicro, Action<double[], double[]> alOir, Func<bool> sigue)
        {
            using (var ruido = new RuidoRosa(RuidoRosa.NivelDeMedida))
            try
            {
                Conectar(idDelMicro, (entrada, formato, hz, canales) =>
                {
                    object oCaptura = null;
                    Marshal.ThrowExceptionForHR(entrada.Initialize(0, 0, 5000000, 0, formato, IntPtr.Zero));
                    Guid iCaptura = typeof(IAudioCaptureClient).GUID;
                    Marshal.ThrowExceptionForHR(entrada.GetService(ref iCaptura, out oCaptura));
                    var captura = (IAudioCaptureClient)oCaptura; var recibido = new float[0];
                    Marshal.ThrowExceptionForHR(entrada.Start());
                    try
                    {
                        if (sigue()) ruido.Sonar();
                        while (sigue())
                        {
                            Thread.Sleep(CadenciaMs);
                            var pico = new double[canales]; var suma = new double[canales]; int cuantas = 0; uint tramas;
                            Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                            while (tramas > 0)
                            {
                                IntPtr datos; uint banderas; ulong a, b;
                                Marshal.ThrowExceptionForHR(captura.GetBuffer(out datos, out tramas, out banderas, out a, out b));
                                int n = (int)tramas * canales;
                                if (recibido.Length < n) recibido = new float[n];
                                if ((banderas & Silencio) != 0) Array.Clear(recibido, 0, n); else Marshal.Copy(datos, recibido, 0, n);
                                Marshal.ThrowExceptionForHR(captura.ReleaseBuffer(tramas));
                                for (int i = 0; i < n; i++) { double x = recibido[i]; pico[i % canales] = Math.Max(pico[i % canales], Math.Abs(x)); suma[i % canales] += x * x; }
                                cuantas += (int)tramas;
                                Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                            }
                            if (cuantas > 0) alOir(suma.Select(s => 10 * Math.Log10(s / cuantas + 1e-15)).ToArray(), pico.Select(p => 20 * Math.Log10(p + 1e-7)).ToArray());
                        }
                    }
                    finally { entrada.Stop(); Array.Clear(recibido, 0, recibido.Length); Marshal.ReleaseComObject(oCaptura); }
                });
            }
            catch (Exception e) when (e is COMException || e is UnauthorizedAccessException) { } // la aguja se queda en «nada»; al medir se dice el motivo
        }

        public void Parar() { parar = true; }
        public void Reanudar() { parar = false; }
        public void Poner(Banda[] firma) { Seguir(); poner(firma); Thread.Sleep(EsperaDelFiltroMs); }
        private void Seguir() { if (parar) throw new OperationCanceledException(); }

        public double[][] Sonar(double[] senal, int canal, double cola)
        {
            Seguir();
            double[][] oido = null; double salio = double.NaN;
            using (var escucha = new EscuchaDeSalida())
            try
            {
                Conectar(micro, (entrada, formatoE, hzE, canalesE) => Conectar(null, (salida, formatoS, hz, canales) =>
                {
                    if (hz != Muestreo) throw new NoSePuedeMedir("Ha cambiado la frecuencia de la tarjeta de sonido. Empieza la medición otra vez.");
                    if (!enBucle && Registro.Destino != null) escucha.Escuchando = true; // para anotar si el barrido salió de verdad de Windows
                    oido = SonarYGrabar(salida, formatoS, canales, entrada, canalesE, senal, canal, (int)(cola * hz), hz);
                    if (escucha.Escuchando) { double nada; escucha.Leer(new double[Analizador.Puntos], out salio, out nada); }
                }));
                AnotarBarrido(senal, canal, oido, salio);
            }
            catch (UnauthorizedAccessException) { throw new NoSePuedeMedir("Windows no deja usar el micrófono. Actívalo en Configuración → Privacidad y seguridad → Micrófono, también para las aplicaciones de escritorio."); }
            catch (COMException e) { throw new NoSePuedeMedir("La tarjeta de sonido no responde (" + e.ErrorCode.ToString("X8") + "). Comprueba que sigue conectada y repite."); }
            return oido;
        }

        // Lo que ayuda a saber por qué no se oyó: si salió de Windows y cuánto llegó a cada entrada antes y durante el barrido.
        private void AnotarBarrido(double[] senal, int canal, double[][] oido, double salio)
        {
            if (Registro.Destino == null) return;
            int antes = (int)(AntesDeSonar * Muestreo);
            Func<double[], int, int, string> media = (v, desde, n) => { double s = 0; for (int i = desde; i < desde + n; i++) s += v[i] * v[i]; return Registro.N(10 * Math.Log10(s / n + 1e-15)); };
            Registro.Anotar("BARRIDO", (canal == VolumenLimpio.LosDos ? "los dos" : canal == 0 ? "izquierdo" : "derecho") + ", " + Registro.N(senal.Length / Muestreo) + " s, pico " + Registro.N(20 * Math.Log10(senal.Max(x => Math.Abs(x)) + 1e-9)) + " dB, sale de Windows a " + Registro.N(salio) + " dB; "
                + string.Join("; ", oido.Select((v, i) => "entrada " + (i + 1) + ": antes " + media(v, antes / 3, antes / 2) + ", durante por tercios " + string.Join(" ", Enumerable.Range(0, 3).Select(t => media(v, antes + t * senal.Length / 3, senal.Length / 3))) + ", pico " + Registro.N(20 * Math.Log10(v.Max(x => Math.Abs(x)) + 1e-7)))));
        }

        private double[][] SonarYGrabar(IAudioClient salida, IntPtr formatoS, int canales, IAudioClient entrada, int canalesE, double[] senal, int canal, int cola, int hz)
        {
            object oRender = null, oCaptura = null; IntPtr formatoE = Marshal.AllocCoTaskMem(18);
            try
            {
                Marshal.StructureToPtr(FormatoDeOnda.Flotante(canalesE, hz), formatoE, false);
                Marshal.ThrowExceptionForHR(entrada.Initialize(0, enBucle ? Bucle : ConvertirMuestreo, 5000000, 0, formatoE, IntPtr.Zero));
                Marshal.ThrowExceptionForHR(salida.Initialize(0, 0, 2000000, 0, formatoS, IntPtr.Zero));
                Guid iRender = typeof(IAudioRenderClient).GUID, iCaptura = typeof(IAudioCaptureClient).GUID;
                Marshal.ThrowExceptionForHR(salida.GetService(ref iRender, out oRender)); Marshal.ThrowExceptionForHR(entrada.GetService(ref iCaptura, out oCaptura));
                var render = (IAudioRenderClient)oRender; var captura = (IAudioCaptureClient)oCaptura;
                uint bufer; Marshal.ThrowExceptionForHR(salida.GetBufferSize(out bufer));

                int antes = (int)(AntesDeSonar * hz), total = antes + senal.Length + cola + (int)(Margen * hz), puesto = 0, oidas = 0;
                var grabado = Enumerable.Range(0, canalesE).Select(c => new double[total]).ToArray();
                var trozo = new float[bufer * canales]; var recibido = new float[0];
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                Marshal.ThrowExceptionForHR(entrada.Start());
                try
                {
                    bool sonando = false;
                    while (oidas < total)
                    {
                        Seguir();
                        if (reloj.Elapsed.TotalSeconds > total / (double)hz + 3) throw new NoSePuedeMedir("El micrófono no manda sonido. Comprueba que está elegida la entrada correcta.");
                        uint ocupado; Marshal.ThrowExceptionForHR(salida.GetCurrentPadding(out ocupado));
                        int libre = (int)(bufer - ocupado);
                        if (libre > 0)
                        {
                            Array.Clear(trozo, 0, libre * canales);
                            for (int i = 0; i < libre; i++, puesto++)
                            {
                                int k = puesto - antes;
                                if (k < 0 || k >= senal.Length) continue;
                                if (canal == VolumenLimpio.LosDos) for (int c = 0; c < Math.Min(2, canales); c++) trozo[i * canales + c] = (float)senal[k];
                                else trozo[i * canales + Math.Min(canal, canales - 1)] = (float)senal[k];
                            }
                            IntPtr datos; Marshal.ThrowExceptionForHR(render.GetBuffer((uint)libre, out datos));
                            Marshal.Copy(trozo, 0, datos, libre * canales);
                            Marshal.ThrowExceptionForHR(render.ReleaseBuffer((uint)libre, 0));
                        }
                        if (!sonando) { Marshal.ThrowExceptionForHR(salida.Start()); sonando = true; }
                        uint tramas; Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                        while (tramas > 0)
                        {
                            IntPtr datos; uint banderas; ulong a, b;
                            Marshal.ThrowExceptionForHR(captura.GetBuffer(out datos, out tramas, out banderas, out a, out b));
                            int n = (int)tramas * canalesE;
                            if (recibido.Length < n) recibido = new float[n];
                            if ((banderas & Silencio) != 0) Array.Clear(recibido, 0, n); else Marshal.Copy(datos, recibido, 0, n);
                            Marshal.ThrowExceptionForHR(captura.ReleaseBuffer(tramas));
                            for (int i = 0; i < tramas && oidas < total; i++, oidas++) for (int c = 0; c < canalesE; c++) grabado[c][oidas] = recibido[i * canalesE + c];
                            Marshal.ThrowExceptionForHR(captura.GetNextPacketSize(out tramas));
                        }
                        Thread.Sleep(10);
                    }
                }
                finally { salida.Stop(); entrada.Stop(); }
                return grabado;
            }
            finally
            {
                Marshal.FreeCoTaskMem(formatoE);
                foreach (object o in new[] { oRender, oCaptura }) if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        // `id` null: la salida predeterminada.
        private static void Conectar(string id, Action<IAudioClient, IntPtr, int, int> usar)
        {
            var enumerador = (IMMDeviceEnumerator)new EnumeradorDeAparatos();
            IMMDevice aparato = null; object oCliente = null; IntPtr formato = IntPtr.Zero;
            try
            {
                if (id == null) aparato = Wasapi.Predeterminado(enumerador, Wasapi.Salidas); else Marshal.ThrowExceptionForHR(enumerador.GetDevice(id, out aparato));
                Guid iCliente = typeof(IAudioClient).GUID;
                Marshal.ThrowExceptionForHR(aparato.Activate(ref iCliente, 23, IntPtr.Zero, out oCliente));
                var cliente = (IAudioClient)oCliente;
                Marshal.ThrowExceptionForHR(cliente.GetMixFormat(out formato));
                usar(cliente, formato, Marshal.ReadInt32(formato, 4), Marshal.ReadInt16(formato, 2));
            }
            finally
            {
                if (formato != IntPtr.Zero) Marshal.FreeCoTaskMem(formato);
                foreach (object o in new[] { oCliente, aparato, enumerador }) if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        public static List<Aparato> Microfonos() { return Wasapi.Microfonos(); }
    }
}
