// =======================================
// ventana — PRUEBAS DEL EDITOR: los gestos del ratón sobre la ventana real, sin mover el puntero de nadie
// =======================================
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Ecualizador
{
    static class PruebasDelEditor
    {
        const string ClaveDePruebas = @"Software\Ecualizador M30x pruebas";
        static int fallos;
        static void Comprobar(bool bien, string regla) { if (!bien) fallos++; Console.WriteLine((bien ? "  ok   " : "FALLO  ") + regla); }

        // Marcar frecuencias borrosas, de principio a fin, con un reloj que se mueve a mano.
        static void ProbarZonas(SesionDeAjuste s, TallerDeFirmas taller, ResourceDictionary tema, string ajuste, string carpeta, string fotos, Action respirar)
        {
            s.Volumen = 9; string mio = File.ReadAllText(ajuste); Firma original = s.Aparato; double hora = 0; var mando = new ParlanteForzado { Db = 0 };
            Func<VentanaDeZonas> abrir = () => { var w = new VentanaDeZonas(s, tema, "Altavoces (prueba)", () => mando, () => hora) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000, ShowActivated = false }; w.Show(); respirar(); return w; };
            Func<VentanaDeZonas, string, string> dice = (w, donde) => ((TextBlock)((FrameworkElement)w.Content).FindName(donde)).Text;
            Action<VentanaDeZonas, string> pulsa = (w, b) => { ((Button)((FrameworkElement)w.Content).FindName(b)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); respirar(); };
            Action<VentanaDeZonas, string> foto = (w, nombre) => { var c = (FrameworkElement)w.Content; var i = new System.Windows.Media.Imaging.RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); i.Render(c); var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(i)); using (var f = File.Create(Path.Combine(fotos, nombre + ".png"))) png.Save(f); };
            Func<int> bajadas = () => File.ReadAllLines(ajuste).Count(l => l.StartsWith("firma=campana") && l.Contains(";4.00;-3.0;"));
            // Con 6 s por octava desde D, a 283 Hz se llega en 6·log2(283/D); más los 0,4 s de tardar en pulsar.
            double D = Math.Max(80, original.Util.Desde); Func<double, double, double> cuando = (desde, hz) => 6 * Math.Log(hz / desde, 2) + 0.4;
            var z = abrir(); foto(z, "zonas-1"); pulsa(z, "Principal");
            Comprobar(Math.Abs(mando.Porcentaje - 10) < 0.01 && !File.ReadAllText(ajuste).Contains("volumen=9"), "zonas: empieza al 10 % aunque Windows esté al 100, y con la barra a 0");
            for (int i = 0; i < 12; i++) pulsa(z, "Mas5"); Comprobar(Math.Abs(mando.Porcentaje - 45) < 0.01, "y con los botones no pasa del 45 %");
            hora += cuando(D, 283); pulsa(z, "Principal"); foto(z, "zonas-2");
            Comprobar(dice(z, "Orden").Contains("283 Hz") && bajadas() == 0, "«Aquí» acierta la frecuencia y no baja nada sin confirmar");
            hora += 2 + 0.4; pulsa(z, "Principal"); // a mitad de la ida corta está otra vez en el centro
            Comprobar(bajadas() == 1 && File.ReadAllText(ajuste).Contains("firma=campana;283."), "al confirmar se baja solo esa zona, 3 dB: " + dice(z, "Estado"));
            pulsa(z, "Comparar"); int sin = bajadas(); pulsa(z, "Comparar"); Comprobar(sin == 0 && bajadas() == 1, "se puede oír sin el cambio y con él");
            hora += cuando(283 * Math.Pow(2, 0.25), 700); pulsa(z, "Principal"); pulsa(z, "Segundo"); Comprobar(bajadas() == 1 && dice(z, "Estado").StartsWith("Descartada"), "«No era» no baja nada");
            foto(z, "zonas-3"); z.Close(); respirar();
            Comprobar(File.ReadAllText(ajuste) == mio && mando.Db == 0 && s.Aparato == original, "cerrar sin guardar deja su ajuste y su volumen como estaban");
            z = abrir(); pulsa(z, "Principal"); hora += cuando(D, 250); pulsa(z, "Principal"); hora += 2.4; pulsa(z, "Principal"); pulsa(z, "Segundo"); respirar();
            Comprobar(z.Guardada && s.Aparato.Nombre == "Mis parlantes limpio" && s.Aparatos.Contains(original) && original.Recortes.Length == 0 && bajadas() == 1 && s.Volumen == 9 && mando.Db == 0, "guardar crea «" + s.Aparato.Nombre + "» y conserva el original");
            var otra = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(otra.Aparato.Nombre == "Mis parlantes limpio" && Ajuste.Iguales(otra.Aparato.Recortes, s.Aparato.Recortes), "al reabrir el programa siguen bajadas");
            Firma copia = s.Aparato; z = abrir(); pulsa(z, "Principal"); hora += cuando(D, 250); pulsa(z, "Principal"); hora += 2.4; pulsa(z, "Principal"); pulsa(z, "Segundo"); respirar();
            Comprobar(s.Aparato.Nombre == copia.Nombre && s.Aparato.Recortes.Length == 1 && s.Aparato.Recortes[0].Db == -6, "marcar otra vez la misma zona baja 3 dB más, en la misma copia");
            z = abrir(); pulsa(z, "Principal"); mando.CambiaEn = mando.Sonidos; pulsa(z, "Mas1"); Comprobar(dice(z, "Estado").StartsWith("Windows ha cambiado de salida") && mando.Db == 0, "si Windows cambia de salida se calla y vuelve todo"); z.Close(); respirar();
            s.QuitarFirma(s.Aparato); s.EscucharPor(original); s.Volumen = 0;
            var lleno = new ZonasBorrosas(new Banda[0]); for (int i = 0; i < 6; i++) lleno.Marcar(100 * Math.Pow(2, i * 0.6)); string septima = lleno.Marcar(5000); lleno.Marcar(100); lleno.Marcar(100);
            Comprobar(septima != null && lleno.Marcar(100) != null && lleno.Recortes.Length == 6 && lleno.Recortes.All(b => b.Db >= -9), "seis zonas y 9 dB como mucho");
        }

        [STAThread]
        static int Main(string[] arg)
        {
            string carpeta = Path.Combine(arg[0], DateTime.Now.Ticks.ToString());
            MotorNativo.Cargar();
            var taller = VentanaPrincipal.TallerDeSerie();
            var s = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            var arranque = new ArranqueConWindows(@"C:\Con espacios\e.exe", ClaveDePruebas);
            var v = new VentanaPrincipal(s, taller, arranque, false) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false, ShowInTaskbar = false };
            v.Show();
            Action respirar = () => v.Dispatcher.Invoke(delegate { }, DispatcherPriority.ApplicationIdle);
            respirar();
            var e = (EditorDeCurva)((ContentControl)((FrameworkElement)v.Content).FindName("HuecoCurva")).Content;
            double an = e.ActualWidth, al = e.ActualHeight;
            Func<double, double, Point> P = (x, y) => new Point(an * x, al * y);
            Action<Point, Point, bool, bool> arrastrar = (a, b, fino, solo) => { e.Mover(a, false, false); e.Apretar(a, 1); for (int i = 1; i <= 20; i++) e.Mover(a + (b - a) * (i / 20.0), fino, solo); e.Soltar(); respirar(); };

            Comprobar(s.Bandas.Length == 5 && e.Apoyo == LineaDeApoyo.Compensacion, "abre con los cinco puntos de Bose para tocarlos, y la compensación en trazos");
            // Las barras: el mismo punto, por otro camino.
            var barras = ((StackPanel)((FrameworkElement)v.Content).FindName("ListaBandas")).Children.Cast<BarraDeBanda>().ToArray();
            var barra = barras[3].Barra; Banda era = s.Bandas[3];
            Comprobar(barras.Length == 5 && barra.Value == era.Db, "hay una barra por cada punto de la firma, en su sitio");
            var tirador = ((System.Windows.Controls.Primitives.Track)barra.Template.FindName("PART_Track", barra)).Thumb;
            tirador.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0, 0));
            for (int i = 0; i < 20; i++) { tirador.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(0, 1)); respirar(); }
            tirador.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(0, 20, false)); respirar();
            Comprobar(s.Bandas[3].Db < era.Db - 3 && s.Bandas[3].Hz == era.Hz && s.Bandas[3].Q == era.Q && s.Modificado && File.ReadAllText(Path.Combine(carpeta, "ajuste.txt")).Contains(s.Bandas[3].EnTexto()), "bajar una barra baja su punto y nada más, y se guarda: " + s.Bandas[3].Db + " dB");
            s.Deshacer(); respirar();
            Comprobar(s.Bandas[3].Db == era.Db && barra.Value == era.Db && !s.PuedeDeshacer, "un arrastre de barra se deshace de una vez, y la barra vuelve");
            s.CambiarBanda(3, era.ConPunto(era.Hz, -7)); respirar();
            Comprobar(barra.Value == -7, "mover el punto en la curva mueve la barra");
            s.CambiarBanda(3, s.Bandas[3].ConForma(Forma.Muesca)); respirar();
            Comprobar(!barra.IsEnabled, "una muesca no tiene ganancia: su barra se apaga");
            var mando = (Slider)((FrameworkElement)v.Content).FindName("Volumen"); var letrero = (TextBlock)((FrameworkElement)v.Content).FindName("Margen");
            s.ElegirFirma(Firma.Fabrica[0]); respirar(); string antesDeSubir = letrero.Text; mando.Value = 3; respirar();
            Comprobar(s.Volumen == 3 && antesDeSubir.StartsWith("BAJA") && letrero.Text.StartsWith("BAJA") && letrero.Text != antesDeSubir, "la barra de volumen devuelve lo que se baja: " + antesDeSubir + " -> " + letrero.Text);
            mando.Value = 12; respirar(); Comprobar(letrero.Text.StartsWith("SUBE") && File.ReadAllText(Path.Combine(carpeta, "ajuste.txt")).Contains("volumen=12.0"), "y deja pasarse si se quiere: " + letrero.Text); mando.Value = 0; respirar();
            s.ElegirFirma(Firma.Ninguna); respirar();
            e.Apretar(P(.5, .3), 1); e.Soltar();
            Comprobar(s.Bandas.Length == 0, "un clic en vacío no crea nada");
            e.Apretar(P(.5, .3), 2); e.Soltar(); respirar();
            Banda b0 = s.Bandas.Single();
            Comprobar(b0.Forma == Forma.Campana && b0.Hz > 500 && b0.Hz < 1000 && b0.Db > 5 && b0.Db < 9, "doble clic crea una campana donde se pulsa: " + b0.EnTexto());
            arrastrar(P(.5, .3), P(.6, .2), false, false);
            Banda b1 = s.Bandas[0];
            Comprobar(b1.Hz > b0.Hz * 1.8 && b1.Db > b0.Db + 3, "arrastrar mueve frecuencia y ganancia: " + b1.EnTexto());
            arrastrar(P(.6, .2), P(.7, .3), false, true);
            Banda b2 = s.Bandas[0];
            Comprobar(b2.Hz == b1.Hz && b2.Db < b1.Db - 3, "con Ctrl solo cambia la ganancia");
            arrastrar(P(.6, .3), P(.7, .3), true, false);
            Comprobar(s.Bandas[0].Hz > b2.Hz * 1.1 && s.Bandas[0].Hz < b2.Hz * 1.25, "con Mayús va fino");
            for (int i = 0; i < 5; i++) e.Rodar(1);
            Comprobar(Math.Abs(s.Bandas[0].Q - 1.61) < 0.03, "la rueda cambia la Q: " + s.Bandas[0].Q);
            for (int i = 0; i < 4; i++) s.Deshacer();
            Comprobar(s.Bandas[0].EnTexto() == b0.EnTexto(), "cuatro gestos, cuatro pasos de deshacer");
            s.Deshacer(); respirar();
            Comprobar(s.Bandas.Length == 0 && e.Seleccion == -1, "deshacer la creación la quita y suelta la selección");
            e.Apretar(P(.05, .4), 2); e.Soltar(); e.Apretar(P(.97, .6), 2); e.Soltar();
            Comprobar(s.Bandas[0].Forma == Forma.EstanteGrave && s.Bandas[1].Forma == Forma.EstanteAgudo, "en los extremos crea estantes");
            e.Apretar(P(.97, .6), 1); e.Mover(P(3, -3), false, false); e.Soltar();
            Comprobar(s.Bandas[1].Hz == 20000 && s.Bandas[1].Db == 18, "arrastrar fuera no se sale de los límites");
            e.Apretar(P(1, .05), 1); s.QuitarBanda(e.Seleccion < 0 ? 0 : e.Seleccion); e.Mover(P(.5, .5), false, false); e.Soltar();
            Comprobar(s.Bandas.Length == 1, "quitar una banda a mitad de arrastre no rompe nada");
            for (int i = 0; i < 30; i++) { e.Apretar(P(.2 + i * .02, i % 2 == 0 ? .15 : .85), 2); e.Soltar(); }
            Comprobar(s.Bandas.Length == 24, "no deja pasar de 24 bandas");
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            Point q = new Point(P(.2 + 10 * .02, .15).X, P(0, .15).Y);
            e.Apretar(q, 1); for (int i = 1; i <= 60; i++) { e.Mover(new Point(q.X + i, q.Y + i), false, false); respirar(); } e.Soltar();
            double ms = reloj.Elapsed.TotalMilliseconds / 60;
            Comprobar(ms < 16, "arrastrar con 24 bandas va fluido: " + ms.ToString("0.0") + " ms por paso");
            var opcion = (CheckBox)((FrameworkElement)v.Content).FindName("ConWindows");
            bool deFabrica = opcion.IsChecked == false && !arranque.Activo;
            opcion.IsChecked = true;
            using (var k = Registry.CurrentUser.OpenSubKey(ClaveDePruebas + @"\Run"))
                Comprobar(deFabrica && (string)k.GetValue("Ecualizador M30x") == "\"C:\\Con espacios\\e.exe\" --minimizado", "abrir con Windows: apagado de fábrica, y al encenderlo queda apuntado");
            using (var k = Registry.CurrentUser.CreateSubKey(ClaveDePruebas + @"\Explorer\StartupApproved\Run")) k.SetValue("Ecualizador M30x", new byte[] { 3, 0, 0 });
            Comprobar(!arranque.Activo, "si lo desactiva el Administrador de tareas, la opción dice que no");
            arranque.Activo = true; bool vuelve = arranque.Activo; arranque.Activo = false;
            Comprobar(vuelve && !arranque.Activo, "se vuelve a encender y se apaga");
            using (var icono = new IconoDeBandeja(s, () => EstadoDelFiltro.Instalado, arranque, v.AbrirConWindows, v.Mostrar, v.Salir))
            {
                icono.Menu.Items[0].PerformClick(); bool apaga = !s.Ajuste.Activo; icono.Menu.Items[0].PerformClick();
                s.ElegirFirma(Firma.Ninguna); icono.Menu.Items[2].PerformClick();
                Comprobar(apaga && s.Ajuste.Activo && s.Firma.Nombre == "Bose QC Ultra" && s.Bandas.Length == 5, "el menú del icono enciende, apaga y cambia de firma");
                arranque.Activo = true;
                icono.Menu.Show(-3000, 100); System.Windows.Forms.Application.DoEvents();
                using (var foto = new System.Drawing.Bitmap(icono.Menu.Width + 220, icono.Menu.Height))
                using (var g = System.Drawing.Graphics.FromImage(foto))
                {
                    g.Clear(System.Drawing.Color.FromArgb(32, 32, 32));
                    icono.Menu.DrawToBitmap(foto, new System.Drawing.Rectangle(0, 0, icono.Menu.Width, icono.Menu.Height));
                    int n = 0;
                    foreach (var caso in new[] { new[] { true, false }, new[] { false, false }, new[] { true, true } })
                        using (var i = IconoDeBandeja.Dibujar(caso[0], caso[1])) { g.DrawIcon(i, icono.Menu.Width + 20 + 60 * n, 20); g.DrawIcon(i, new System.Drawing.Rectangle(icono.Menu.Width + 28 + 60 * n++, 80, 16, 16)); }
                    foto.Save(Path.Combine(arg[0], "bandeja.png"));
                }
                icono.Menu.Close();
            }
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(v.Dispatcher)); // como dentro del programa
            // Medir parlantes, de principio a fin, en la habitación simulada.
            s.ElegirFirma(Firma.Fabrica[0]);
            var sala = new SalaSimulada(44100, taller) { DiferenciaDerecho = 5 };
            var tema = ((FrameworkElement)v.Content).Resources;
            int vigilancias = 0;
            Func<VentanaDeMedida> abrir = () => { var w = new VentanaDeMedida(s, taller, tema, "Altavoces (prueba)", new[] { new Aparato { Id = "a", Nombre = "Analogue 1 + 2 (Focusrite USB Audio)" }, new Aparato { Id = "b", Nombre = "Cámara (USB)" } }, (id, poner) => { sala.AlPoner = poner; return sala; }, (id, oir, sigue) => { while (sigue()) { oir(new[] { -101.0, -64 }, new[] { -92.0, -50 }); Thread.Sleep(20); } vigilancias++; }) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowActivated = false }; w.Show(); respirar(); return w; };
            Action<VentanaDeMedida> avanzar = w =>
            {
                var t = w.Avanzar(); var marco = new DispatcherFrame(); t.ContinueWith(x => marco.Continue = false); if (!t.IsCompleted) Dispatcher.PushFrame(marco); respirar();
                if (t.IsFaulted) throw t.Exception;
            };
            Action<VentanaDeMedida, string> foto2 = (w, nombre) =>
            {
                var c = (FrameworkElement)w.Content; var i = new System.Windows.Media.Imaging.RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); i.Render(c);
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(i)); using (var f = File.Create(Path.Combine(arg[0], nombre + ".png"))) png.Save(f);
            };
            Func<VentanaDeMedida, string, string> dice = (w, donde) => ((TextBlock)((FrameworkElement)w.Content).FindName(donde)).Text;
            string ajuste = Path.Combine(carpeta, "ajuste.txt"), dejado = File.ReadAllText(ajuste);
            Registro.Destino = new RegistroEnDisco(carpeta).Escribir;
            var medir = abrir(); foto2(medir, "medir-1"); avanzar(medir); Thread.Sleep(300); respirar(); foto2(medir, "medir-aguja");
            Comprobar(dice(medir, "Titulo") == "Ajusta el micrófono" && dice(medir, "Orden").Contains("entrada 2") && vigilancias == 0 && File.ReadAllText(ajuste) != dejado, "primero se ajusta la ganancia, sin filtro y con la aguja en vivo: " + dice(medir, "Orden"));
            avanzar(medir);
            Comprobar(vigilancias == 1 && dice(medir, "Estado") == "Micrófono encontrado en la entrada 2.", "al seguir calla el ruido, suelta el micro y dice en qué entrada está (" + vigilancias + ", " + dice(medir, "Titulo") + ": " + dice(medir, "Estado") + ")");
            Comprobar(dice(medir, "Titulo") == "Punto 1 de 5" && File.ReadAllText(ajuste) != dejado, "medir: busca el volumen, quita lo que sonaba y pide el primer punto");
            avanzar(medir); var otra = (Button)((FrameworkElement)medir.Content).FindName("Segundo"); otra.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); respirar();
            Comprobar(dice(medir, "Titulo") == "Ajusta el micrófono", "a mitad se puede volver a la aguja");
            avanzar(medir); Comprobar(dice(medir, "Titulo") == "Punto 2 de 5", "y al seguir no se pierde lo medido"); foto2(medir, "medir-2"); medir.Close(); Thread.Sleep(80);
            string escrito = File.ReadAllText(Path.Combine(carpeta, "registro.txt")); Registro.Destino = null;
            Comprobar(new[] { "MEDIR ABRE", "PULSA: Empezar", "AGUJA: entrada 2", "BUSCA: a -48", "MIDE: punto 1", "PULSA: Ajustar micro", "MEDIR CIERRA" }.All(escrito.Contains), "el registro cuenta lo que se hizo y lo que se midió");
            var corto = new RegistroEnDisco(carpeta, 200); for (int i = 0; i < 20; i++) corto.Escribir("relleno " + i);
            Comprobar(new FileInfo(Path.Combine(carpeta, "registro.txt")).Length < 300 && File.Exists(Path.Combine(carpeta, "registro-anterior.txt")), "el registro no crece sin fin");
            Comprobar(File.ReadAllText(ajuste) == dejado && s.Aparato == Firma.M30x, "cerrar a medias deja todo como estaba");
            vigilancias = 0; sala.Punto = 0; medir = abrir(); avanzar(medir); avanzar(medir); for (int p = 0; p < 5; p++) { sala.Punto = p; avanzar(medir); }
            foto2(medir, "medir-3"); Comprobar(dice(medir, "Titulo") == "Resultado" && dice(medir, "Estado").StartsWith("Comprobado"), "tras los cinco puntos afina solo: " + dice(medir, "Explicacion"));
            avanzar(medir);
            Comprobar(s.Aparato.Nombre == "Mis parlantes" && s.Aparato.Util != null && s.Firma.Nombre == "Bose QC Ultra" && s.Bandas.Length > 0 && s.Ajuste.Firma.Length > 0, "guardar lo pone en «Escucho por», con su compensación aparte y la misma firma");
            ProbarZonas(s, taller, tema, ajuste, carpeta, arg[0], respirar);
            s.QuitarFirma(s.Aparato);
            sala.Ganancia = 0; medir = abrir(); avanzar(medir); avanzar(medir); int paradas = vigilancias; Thread.Sleep(60);
            Comprobar(dice(medir, "Titulo") == "Ajusta el micrófono" && dice(medir, "Estado").StartsWith("El micrófono no manda nada") && vigilancias == paradas, "sin micro vuelve a la aguja y dice por qué"); medir.Close(); Thread.Sleep(80);
            Comprobar(vigilancias == paradas + 1 && File.ReadAllText(ajuste).Contains("nombre-firma=Bose QC Ultra"), "cerrar en la aguja calla el ruido y devuelve el ajuste");
            // Volumen máximo limpio, de principio a fin, con un parlante simulado.
            s.Volumen = 12; string mio = File.ReadAllText(ajuste), durante = ""; var forzado = new ParlanteForzado { Cubica = 4 }; forzado.AntesDeSonar = () => durante = File.ReadAllText(ajuste);
            var vol = new VentanaDeVolumen(s, tema, "Altavoces (prueba)", new[] { new Aparato { Id = "a", Nombre = "Analogue 1 + 2 (Focusrite USB Audio)" } }, id => forzado, () => forzado, true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000, ShowActivated = false };
            Func<string, string> pone = donde => ((TextBlock)((FrameworkElement)vol.Content).FindName(donde)).Text;
            Action<string> foto3 = nombre => { var c = (FrameworkElement)vol.Content; var i = new System.Windows.Media.Imaging.RenderTargetBitmap((int)c.ActualWidth, (int)c.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); i.Render(c); var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(i)); using (var f = File.Create(Path.Combine(arg[0], nombre + ".png"))) png.Save(f); };
            vol.Show(); respirar(); foto3("volumen-1");
            var marcha = vol.Avanzar(); var espera = new DispatcherFrame(); marcha.ContinueWith(x => espera.Continue = false); if (!marcha.IsCompleted) Dispatcher.PushFrame(espera); respirar(); if (marcha.IsFaulted) throw marcha.Exception;
            foto3("volumen-2");
            Comprobar(pone("Cifra").EndsWith("%") && pone("Detalle").Contains("de distorsión") && pone("Detalle").Contains("barra VOLUMEN"), "volumen máximo limpio: " + pone("Cifra") + ". " + pone("Detalle").Replace("\n", " "));
            Comprobar(!durante.Contains("volumen=12") && durante.Contains("campana") && File.ReadAllText(ajuste) == mio && forzado.Db == -27, "mientras suena la barra está a 0 con su firma puesta, y después vuelve todo");
            Action<string> pulsa = b => { ((Button)((FrameworkElement)vol.Content).FindName(b)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); respirar(); };
            pulsa("Principal"); string alEmpezar = pone("Manual"); pulsa("Tono"); string conTono = pone("Manual"); for (int i = 0; i < 6; i++) pulsa("Mas5"); pulsa("Menos1"); string aMano = File.ReadAllText(ajuste); pulsa("Principal"); foto3("volumen-3");
            Comprobar(alEmpezar == "21 %" && conTono == "10 %" && pone("Manual") == "39 %" && pone("Marcado").StartsWith("Te suena mal al 39 %") && !aMano.Contains("volumen=12"), "a mano: el tono empieza bajo, sube él y marca donde suena mal (" + alEmpezar + ", " + conTono + ", " + pone("Manual") + ")");
            forzado.CambiaEn = forzado.Sonidos; pulsa("Mas5");
            Comprobar(pone("Estado").StartsWith("Windows ha cambiado de salida") && Math.Abs(forzado.Db + 27) < 0.001 && File.ReadAllText(ajuste) == mio, "si Windows cambia de salida se calla y vuelve todo");
            forzado.CambiaEn = -1; pulsa("Principal"); pulsa("Mas5"); vol.Close(); Comprobar(Math.Abs(forzado.Db + 27) < 0.001 && File.ReadAllText(ajuste) == mio, "cerrar a mano devuelve su volumen y su ajuste"); s.Volumen = 0;
            v.Close();
            Registry.CurrentUser.DeleteSubKeyTree(ClaveDePruebas, false);
            // Como la abre Windows: escondida, sin haberse mostrado nunca. «Salir» tiene que terminar el programa.
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var oculta = new VentanaPrincipal(new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller), taller, arranque, true);
            app.MainWindow = oculta;
            bool atascada = false;
            var limite = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            limite.Tick += delegate { atascada = true; app.Shutdown(); };
            limite.Start();
            app.Dispatcher.BeginInvoke(new Action(oculta.Salir), DispatcherPriority.ApplicationIdle);
            app.Run();
            Comprobar(!atascada, "salir termina el programa aunque arrancara escondido");
            Console.WriteLine(fallos + " fallos");
            return fallos;
        }
    }
}
