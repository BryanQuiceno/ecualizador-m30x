// =======================================
// ventana — ARRANQUE: el único sitio que junta la sesión con el disco y la pantalla
// =======================================
//
// Opciones para probar sin tocar lo instalado:
//   --carpeta <ruta>   usa esa carpeta en vez de la del sistema; sin icono junto al reloj y cerrar termina
//   --minimizado       empieza escondida junto al reloj (así la abre Windows)
//   --captura <png>    pinta la ventana en un fichero y sale
// COMPORTAMIENTO AUTOMÁTICO: si ya hay una abierta, enseña esa en vez de abrir otra.

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Ecualizador M30x")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyCopyright("GPL v2 o posterior")]

namespace Ecualizador
{
    static class Programa
    {
        [DllImport("user32")] private static extern bool AllowSetForegroundWindow(int proceso);
        private const int CualquierProceso = -1;

        [STAThread]
        static int Main(string[] arg)
        {
            string carpeta = Opcion(arg, "--carpeta"), captura = Opcion(arg, "--captura");
            string nombre = "Ecualizador M30x" + (carpeta == null ? "" : " pruebas");
            bool primera, seQueda = carpeta == null && captura == null;
            using (new Mutex(true, nombre, out primera))
            using (var llamada = new EventWaitHandle(false, EventResetMode.AutoReset, nombre + " mostrar"))
            {
                bool minimizado = seQueda && Array.IndexOf(arg, ArranqueConWindows.Opcion) >= 0;
                if (!primera && captura == null)
                {
                    if (minimizado) return 0;
                    AllowSetForegroundWindow(CualquierProceso); // para que la otra pueda ponerse delante
                    llamada.Set();
                    return 0;
                }
                if (!MotorNativo.Cargar()) return Fallo("Falta EcualizadorM30x.dll junto al programa. Vuelve a instalarlo.");
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    if (captura == null) Registro.Destino = new RegistroEnDisco(carpeta ?? AlmacenEnDisco.CarpetaDelSistema).Escribir;
                    Registro.Anotar("ABRE", "programa del " + File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("yyyy-MM-dd HH:mm") + (minimizado ? ", escondido" : ""));
                    app.DispatcherUnhandledException += (s, e) => Registro.Anotar("ERROR", e.Exception.ToString());
                    app.Exit += delegate { Registro.Anotar("CIERRA"); };
                    var arranque = new ArranqueConWindows(Assembly.GetExecutingAssembly().Location);
                    var taller = VentanaPrincipal.TallerDeSerie();
                    var sesion = new SesionDeAjuste(new AlmacenEnDisco(carpeta ?? AlmacenEnDisco.CarpetaDelSistema), MotorNativo.Sonoridad, taller);
                    var ventana = new VentanaPrincipal(sesion, taller, arranque, seQueda);
                    if (captura != null)
                        ventana.ContentRendered += delegate { Capturar(ventana, captura); ventana.Close(); };
                    RegisteredWaitHandle espera = captura != null ? null : ThreadPool.RegisterWaitForSingleObject(llamada,
                        delegate { ventana.Dispatcher.BeginInvoke(new Action(ventana.Mostrar)); }, null, Timeout.Infinite, false);
                    using (seQueda ? new IconoDeBandeja(sesion, () => ventana.Filtro, arranque, ventana.AbrirConWindows, ventana.Mostrar, ventana.Salir) : null)
                    {
                        int salida = minimizado ? Escondida(app, ventana) : app.Run(ventana);
                        if (espera != null) espera.Unregister(null);
                        return salida;
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return Fallo("No se pueden abrir los ajustes: " + e.Message); }
            }
        }

        private static int Escondida(Application app, Window ventana) { app.MainWindow = ventana; return app.Run(); }

        private static string Opcion(string[] arg, string nombre)
        {
            int i = Array.IndexOf(arg, nombre);
            return i >= 0 && i + 1 < arg.Length ? arg[i + 1] : null;
        }

        private static int Fallo(string mensaje) { MessageBox.Show(mensaje, "Ecualizador M30x"); return 1; }

        private static void Capturar(Window ventana, string ruta)
        {
            ventana.Dispatcher.Invoke(delegate { }, DispatcherPriority.ApplicationIdle);
            var contenido = (FrameworkElement)ventana.Content;
            var imagen = new RenderTargetBitmap((int)contenido.ActualWidth, (int)contenido.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            imagen.Render(contenido);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(imagen));
            using (var f = File.Create(ruta)) png.Save(f);
        }
    }
}
