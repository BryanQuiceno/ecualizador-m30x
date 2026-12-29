// =======================================
// ventana / infraestructura — WASAPI: las piezas de Windows para sonar y escuchar, sin ninguna librería ajena
// =======================================

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Ecualizador
{
    public sealed class Aparato { public string Id, Nombre; public override string ToString() { return Nombre; } }

    internal static class Wasapi
    {
        public const int Salidas = 0, Entradas = 1;
        private static readonly Guid PropiedadesDeAparato = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), DelAdaptador = new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc");

        public static IMMDevice Predeterminado(IMMDeviceEnumerator enumerador, int flujo)
        {
            IMMDevice d;
            Marshal.ThrowExceptionForHR(enumerador.GetDefaultAudioEndpoint(flujo, 1, out d));
            return d;
        }
        public static string Id(IMMDevice d) { string id; Marshal.ThrowExceptionForHR(d.GetId(out id)); return id; }

        // La salida que está usando Windows: su identificador en el registro y su nombre. Vacíos si no hay ninguna.
        public static Aparato SalidaActual()
        {
            var enumerador = (IMMDeviceEnumerator)new EnumeradorDeAparatos(); IMMDevice d = null;
            try
            {
                d = Predeterminado(enumerador, Salidas);
                string id = Id(d);
                return new Aparato { Id = id.Substring(id.LastIndexOf('{')).ToLowerInvariant(), Nombre = Propiedad(d, PropiedadesDeAparato, 14) ?? "salida desconocida" };
            }
            catch (COMException) { return new Aparato { Id = "", Nombre = "" }; }
            finally { foreach (object o in new object[] { d, enumerador }) if (o != null) Marshal.ReleaseComObject(o); }
        }

        // Las entradas conectadas, primero la que está en la misma tarjeta que la salida.
        public static List<Aparato> Microfonos()
        {
            var lista = new List<Aparato>();
            var enumerador = (IMMDeviceEnumerator)new EnumeradorDeAparatos();
            IMMDevice salida = null; IMMDeviceCollection todos = null;
            try
            {
                salida = Predeterminado(enumerador, Salidas);
                string tarjeta = Propiedad(salida, DelAdaptador, 6);
                Marshal.ThrowExceptionForHR(enumerador.EnumAudioEndpoints(Entradas, 1, out todos));
                uint n; Marshal.ThrowExceptionForHR(todos.GetCount(out n));
                for (uint i = 0; i < n; i++)
                {
                    IMMDevice d; Marshal.ThrowExceptionForHR(todos.Item(i, out d));
                    var a = new Aparato { Id = Id(d), Nombre = Propiedad(d, PropiedadesDeAparato, 14) ?? "Entrada " + (i + 1) };
                    if (tarjeta != null && Propiedad(d, DelAdaptador, 6) == tarjeta) lista.Insert(0, a); else lista.Add(a);
                    Marshal.ReleaseComObject(d);
                }
            }
            catch (COMException) { } // sin salida o sin entradas: la lista dice lo que hay
            finally { foreach (object o in new object[] { todos, salida, enumerador }) if (o != null) Marshal.ReleaseComObject(o); }
            return lista;
        }

        private static string Propiedad(IMMDevice d, Guid grupo, int numero)
        {
            IPropertyStore p; var clave = new Clave { Grupo = grupo, Numero = numero }; var v = new Valor();
            if (d.OpenPropertyStore(0, out p) != 0) return null;
            try { return p.GetValue(ref clave, out v) == 0 && v.Tipo == 31 ? Marshal.PtrToStringUni(v.Puntero) : null; }
            finally { PropVariantClear(ref v); Marshal.ReleaseComObject(p); }
        }

        [DllImport("ole32")] private static extern int PropVariantClear(ref Valor v);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] internal struct Clave { public Guid Grupo; public int Numero; }
    [StructLayout(LayoutKind.Sequential)] internal struct Valor { public ushort Tipo, A, B, C; public IntPtr Puntero, Resto; }

    // Coma flotante de 32 bits: lo que mezcla Windows.
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct FormatoDeOnda
    {
        public short Etiqueta, Canales; public int Muestreo, BytesPorSegundo; public short Bloque, Bits, Extra;
        public static FormatoDeOnda Flotante(int canales, int hz) { return new FormatoDeOnda { Etiqueta = 3, Canales = (short)canales, Muestreo = hz, BytesPorSegundo = hz * canales * 4, Bloque = (short)(canales * 4), Bits = 32 }; }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class EnumeradorDeAparatos { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flujo, int estados, out IMMDeviceCollection aparatos);
        [PreserveSig] int GetDefaultAudioEndpoint(int flujo, int papel, out IMMDevice aparato);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice aparato);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int contexto, IntPtr parametros, [MarshalAs(UnmanagedType.IUnknown)] out object salida);
        [PreserveSig] int OpenPropertyStore(int acceso, out IPropertyStore propiedades);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int modo, uint banderas, long duracion, long periodo, IntPtr formato, IntPtr sesion);
        [PreserveSig] int GetBufferSize(out uint tramas);
        [PreserveSig] int GetStreamLatency(out long latencia);
        [PreserveSig] int GetCurrentPadding(out uint tramas);
        [PreserveSig] int IsFormatSupported(int modo, IntPtr formato, out IntPtr parecido);
        [PreserveSig] int GetMixFormat(out IntPtr formato);
        [PreserveSig] int GetDevicePeriod(out long normal, out long minimo);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr evento);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object servicio);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr datos, out uint tramas, out uint banderas, out ulong posicion, out ulong hora);
        [PreserveSig] int ReleaseBuffer(uint tramas);
        [PreserveSig] int GetNextPacketSize(out uint tramas);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint cuantos);
        [PreserveSig] int Item(uint cual, out IMMDevice aparato);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cuantas);
        [PreserveSig] int GetAt(uint cual, out Clave clave);
        [PreserveSig] int GetValue(ref Clave clave, out Valor valor);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint tramas, out IntPtr datos);
        [PreserveSig] int ReleaseBuffer(uint tramas, uint banderas);
    }
}
