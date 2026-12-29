// =======================================
// ventana / presentacion — LA VENTANA: pinta la sesión y traduce los gestos a sus actos
// =======================================
//
// INVARIANTE: la ventana no guarda estado propio del sonido; todo se repinta desde la sesión.
// `pintando` evita que repintar un control se confunda con que el usuario lo haya movido.
// COMPORTAMIENTO AUTOMÁTICO: al esconderse deja de escuchar la salida, calla el ruido rosa y quita el «solo».
// Si el usuario cambia de altavoces en Windows, en 2 s se pasa al ajuste de esa salida.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ecualizador
{
    public sealed class VentanaPrincipal : Window
    {
        private const double RepasoDelFiltroS = 2;
        private readonly SesionDeAjuste sesion;
        private readonly FrameworkElement raiz;
        private readonly EditorDeCurva editor;
        private readonly EscuchaDeSalida escucha = new EscuchaDeSalida();
        private readonly RuidoRosa ruido = new RuidoRosa();
        private readonly DispatcherTimer latido = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        private readonly double[] espectro = new double[Analizador.Puntos];
        private readonly RadioButton[] formas, pendientes, lados, vistas, apoyos;
        private readonly TallerDeFirmas taller;
        private readonly ArranqueConWindows arranque;
        private readonly bool seQueda;
        private bool pintando, saliendo;
        private double bajada; // lo que quita el filtro para no saturar (negativo)
        private double picoVisto = -200; private DateTime cuandoPico;
        private string firmasPintadas, nota;
        private readonly List<BarraDeBanda> barras = new List<BarraDeBanda>();
        private Aparato salida = new Aparato { Id = "", Nombre = "" };
        private DateTime ultimoRepaso = DateTime.MinValue;

        public EstadoDelFiltro Filtro { get; private set; }

        // `seQueda`: cerrar la esconde junto al reloj en vez de terminar el programa.
        public VentanaPrincipal(SesionDeAjuste sesion, TallerDeFirmas taller, ArranqueConWindows arranque, bool seQueda)
        {
            this.sesion = sesion; this.taller = taller; this.arranque = arranque; this.seQueda = seQueda;
            Title = "Ecualizador M30x"; Width = 1240; Height = Math.Min(900, SystemParameters.WorkArea.Height); MinWidth = 1240; MinHeight = 740;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var xaml = Recurso("tema.xaml")) raiz = (FrameworkElement)XamlReader.Load(xaml);
            Icon = System.Windows.Media.Imaging.BitmapFrame.Create(Recurso("icono.ico"));
            Content = raiz; Background = Pincel("Bg0");

            editor = new EditorDeCurva(Pincel, sesion);
            AutomationProperties.SetName(editor, "Curva del ecualizador");
            Pieza<ContentControl>("HuecoCurva").Content = editor;
            editor.Crear = (b, gesto) => { bool cabe = sesion.AnadirBanda(b, gesto) >= 0; if (!cabe) Avisar("Ya hay 24 bandas. Quita una para añadir otra."); return cabe; };
            editor.SeleccionCambiada += Pintar;
            editor.MenuPedido += AbrirMenu;

            formas = Segmentos("Formas", new[] { "Campana", "Estante grave", "Estante agudo", "Corte graves", "Corte agudos", "Muesca", "Inclinación" }, i => CambiarElegida(b => b.ConForma((Forma)i)));
            pendientes = Segmentos("Pendientes", Banda.Pendientes.Select(p => p.ToString()).ToArray(), i => CambiarElegida(b => b.ConPendiente(Banda.Pendientes[i])));
            lados = Segmentos("Lados", new[] { "A", "B" }, i => sesion.ElegirLado(i == 1));
            apoyos = Segmentos("Apoyos", new[] { "Nada", "Compensación", "Todo junto" }, i => { editor.Apoyo = (LineaDeApoyo)i; editor.Recalcular(); });
            vistas = Segmentos("Vistas", new[] { "No", "Después", "Antes y después" }, i => { editor.Vista = (VistaDeEspectro)i; });
            apoyos[1].IsChecked = true; vistas[2].IsChecked = true;

            Campo("CampoHz", b => Textos.Hz(b.Hz), (b, v) => new Banda(b.Forma, v, b.Q, b.Db, b.Pendiente, b.Activa), (b, n) => b.Hz * Math.Pow(2, n / 24.0));
            Campo("CampoDb", b => Textos.Db(b.Db), (b, v) => new Banda(b.Forma, b.Hz, b.Q, v, b.Pendiente, b.Activa), (b, n) => b.Db + n * 0.5);
            Campo("CampoQ", b => Textos.Q(b.Q), (b, v) => b.ConQ(v), (b, n) => b.Q * Math.Pow(1.1, n));

            // Checked/Unchecked y no Click: así responde también a los lectores de pantalla.
            Conmutar("Encendido", v => sesion.Encender(v));
            Conmutar("Igualar", v => sesion.Igualar = v);
            Conmutar("BandaActiva", v => CambiarElegida(b => b.ConActiva(v)));
            Conmutar("BandaSola", v => sesion.Solo = v ? editor.Seleccion : -1);
            Conmutar("Ruido", v => { if (v) ruido.Sonar(); else ruido.Callar(); });
            Conmutar("ConWindows", AbrirConWindows);
            PrepararVolumen();
            Boton("BotonDeshacer", sesion.Deshacer); Boton("BotonRehacer", sesion.Rehacer);
            Boton("BotonCopiar", sesion.CopiarAlOtro);
            Boton("BotonVolver", sesion.VolverALaFirma);
            Boton("BotonGuardar", Guardar);
            Boton("BotonFirma", () => AnadirFirma(false)); Boton("BotonAparato", AbrirAparatos); Boton("BotonQuitarFirma", QuitarFirma);
            Boton("BotonAnadir", AnadirEnHueco);
            Boton("BotonQuitarBanda", () => { if (editor.Seleccion >= 0) sesion.QuitarBanda(editor.Seleccion); });
            Pieza<TextBox>("CampoNombre").KeyDown += (s, e) => { if (e.Key == Key.Enter) Guardar(); };

            sesion.Cambiada += delegate { AnotarAjuste(); nota = null; editor.Recalcular(); Pintar(); };
            latido.Tick += delegate { Latir(); };
            latido.Start();
            IsVisibleChanged += delegate { Presencia(); };
            StateChanged += delegate { if (WindowState == WindowState.Minimized && seQueda) Hide(); else Presencia(); };
            RepasarFiltro();
            Pintar();
        }

        // Las mediciones de los M30x que van dentro del programa.
        public static TallerDeFirmas TallerDeSerie() { using (var r = new StreamReader(Recurso("referencias.csv"))) return MotorNativo.Taller(r.ReadToEnd()); }

        private static Stream Recurso(string nombre) { return typeof(VentanaPrincipal).Assembly.GetManifestResourceStream(nombre); }
        private T Pieza<T>(string nombre) where T : class { return (T)raiz.FindName(nombre); }
        private Brush Pincel(string token) { return (Brush)raiz.FindResource(token); }

        // ---------- presencia: a la vista, escondida junto al reloj o saliendo ----------

        public void Mostrar()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        // Si arrancó escondida nunca llegó a mostrarse, y cerrarla no bastaría para terminar el programa.
        public void Salir() { saliendo = true; Close(); Terminar(); Application.Current.Shutdown(); }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (seQueda && !saliendo) { e.Cancel = true; Hide(); return; }
            Terminar();
            base.OnClosing(e);
        }

        private bool terminada;
        private void Terminar()
        {
            if (terminada) return;
            terminada = true;
            latido.Stop(); escucha.Dispose(); ruido.Dispose();
            sesion.Cerrar();
        }

        public void AbrirConWindows(bool si)
        {
            try { arranque.Activo = si; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException) { Avisar("Windows no deja cambiar el arranque: " + e.Message); }
            Pintar();
        }

        private void Presencia()
        {
            bool alaVista = IsVisible && WindowState != WindowState.Minimized;
            escucha.Escuchando = alaVista;
            if (alaVista) return;
            Pieza<ToggleButton>("Ruido").IsChecked = false;
            sesion.Solo = -1;
        }

        // De un arrastre se anota solo dónde acaba.
        private string anotado;
        private void AnotarAjuste()
        {
            if (sesion.Aplazar) return;
            string ahora = (sesion.Ajuste.Activo ? "" : "APAGADO, ") + "suena como «" + sesion.Firma.Nombre + "», escucho por «" + sesion.Aparato.Nombre + "», volumen +" + Registro.N(sesion.Volumen) + ", " + string.Join(" ", sesion.Bandas.Select(b => b.Hz.ToString("0", CultureInfo.InvariantCulture) + "Hz" + (b.TieneGanancia ? (b.Db < 0 ? "" : "+") + Registro.N(b.Db) : "") + (b.Activa ? "" : "(no)")));
            if (ahora != anotado) Registro.Anotar("AJUSTE", anotado = ahora);
        }

        private void Latir()
        {
            sesion.GuardarPendiente(); AnotarAjuste();
            if ((DateTime.UtcNow - ultimoRepaso).TotalSeconds > RepasoDelFiltroS) RepasarFiltro();
            if (!escucha.Escuchando) return;
            double pico, muestreo;
            escucha.Leer(espectro, out pico, out muestreo);
            if (muestreo > 0 && muestreo != MotorNativo.Muestreo) { MotorNativo.Muestreo = muestreo; editor.Recalcular(); Pintar(); }
            editor.PintarEspectro(espectro);
            // El pico más alto se queda a la vista 1,5 s: un recorte dura milésimas.
            if (pico >= picoVisto || (DateTime.UtcNow - cuandoPico).TotalSeconds > 1.5) { picoVisto = pico; cuandoPico = DateTime.UtcNow; }
            var t = Pieza<TextBlock>("Pico");
            t.Text = (picoVisto > 0 ? "SATURA " : "PICO ") + (picoVisto < -100 ? "—" : (picoVisto > 0.04 ? "+" : picoVisto < -0.04 ? "−" : "") + Math.Abs(picoVisto).ToString("0.0", CultureInfo.CurrentCulture) + " dB");
            t.Foreground = Pincel(picoVisto > 0 ? "Err" : "Fg3");
        }

        private void RepasarFiltro()
        {
            ultimoRepaso = DateTime.UtcNow;
            pintando = true; Pieza<ToggleButton>("ConWindows").IsChecked = arranque.Activo; pintando = false; // también se cambia en el Administrador de tareas
            EstadoDelFiltro antes = Filtro; string donde = salida.Id;
            salida = Wasapi.SalidaActual();
            Filtro = InstalacionDelFiltro.Consultar(salida.Id);
            if (antes != Filtro || donde != salida.Id) Registro.Anotar("SALIDA", salida.Nombre + ", filtro: " + Filtro);
            if (donde != salida.Id) sesion.CambiarDeSalida(salida.Id);
            if (antes != Filtro || donde != salida.Id || Pieza<TextBlock>("TextoEstado").Text == "") { PintarEstadoDelFiltro(); PintarAviso(); }
        }

        // ---------- piezas ----------

        private RadioButton[] Segmentos(string hueco, string[] nombres, Action<int> elegir)
        {
            var panel = Pieza<Panel>(hueco);
            return nombres.Select((nombre, i) =>
            {
                var b = new RadioButton { Content = nombre, GroupName = hueco, Style = (Style)raiz.FindResource("Segmento") };
                AutomationProperties.SetName(b, AutomationProperties.GetName(panel) + ": " + nombre);
                b.Checked += delegate { if (!pintando) elegir(i); };
                panel.Children.Add(b);
                return b;
            }).ToArray();
        }

        private void Conmutar(string nombre, Action<bool> hacer)
        {
            var c = Pieza<ToggleButton>(nombre);
            c.Checked += delegate { if (!pintando) hacer(true); };
            c.Unchecked += delegate { if (!pintando) hacer(false); };
        }

        // Al arrastrar se queda un poco pegada donde el volumen es el mismo que sin filtro.
        private void PrepararVolumen()
        {
            const double Pega = 0.4;
            var v = Pieza<Slider>("Volumen"); bool arrastrando = false;
            v.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((o, e) => { arrastrando = true; sesion.Aplazar = true; }));
            v.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((o, e) => { arrastrando = false; sesion.Aplazar = false; sesion.GuardarPendiente(); }));
            v.PreviewMouseWheel += (o, e) => { if (v.IsEnabled) v.Value += e.Delta / 120.0 * v.SmallChange; e.Handled = true; };
            v.ValueChanged += (o, e) => { if (!pintando) sesion.Volumen = arrastrando && bajada < 0 && Math.Abs(e.NewValue + bajada) < Pega ? -bajada : e.NewValue; };
        }

        private void Boton(string nombre, Action hacer) { Pieza<Button>(nombre).Click += delegate { hacer(); }; }

        private readonly List<Tuple<TextBox, Func<Banda, string>>> campos = new List<Tuple<TextBox, Func<Banda, string>>>();
        // Se escribe y se confirma con Intro o saliendo; con la rueda y las flechas va por pasos.
        private void Campo(string nombre, Func<Banda, string> mostrar, Func<Banda, double, Banda> escribir, Func<Banda, double, double> paso)
        {
            var c = Pieza<TextBox>(nombre);
            campos.Add(Tuple.Create(c, mostrar));
            Action confirmar = () =>
            {
                if (editor.Seleccion < 0) return;
                Banda b = sesion.Bandas[editor.Seleccion]; double v;
                if (c.Text == mostrar(b)) return;
                if (Textos.Leer(c.Text, out v)) CambiarElegida(x => escribir(x, v)); else Avisar("No entiendo «" + c.Text + "». Escribe un número, por ejemplo 1200 o 1,2k.");
                c.Text = mostrar(sesion.Bandas[editor.Seleccion]);
            };
            Action<double> mover = n => CambiarElegida(b => escribir(b, paso(b, n)), nombre);
            c.LostKeyboardFocus += delegate { confirmar(); };
            c.GotKeyboardFocus += delegate { c.SelectAll(); };
            c.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { confirmar(); c.SelectAll(); e.Handled = true; }
                if (e.Key == Key.Up || e.Key == Key.Down) { confirmar(); mover(e.Key == Key.Up ? 1 : -1); c.SelectAll(); e.Handled = true; }
            };
            c.PreviewMouseWheel += (s, e) => { mover(e.Delta / 120.0); e.Handled = true; };
        }

        private void CambiarElegida(Func<Banda, Banda> cambio, string gesto = null)
        {
            int i = editor.Seleccion;
            if (i < 0) return;
            Banda nueva = cambio(sesion.Bandas[i]);
            if (nueva.EnTexto() != sesion.Bandas[i].EnTexto()) sesion.CambiarBanda(i, nueva, gesto == null ? null : gesto + i);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, mayus = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (ctrl && !(Keyboard.FocusedElement is TextBox) && (e.Key == Key.Z || e.Key == Key.Y))
            {
                if (e.Key == Key.Y || mayus) sesion.Rehacer(); else sesion.Deshacer();
                e.Handled = true;
            }
            base.OnPreviewKeyDown(e);
        }

        // ---------- actos ----------

        private void AnadirFirma(bool comoAparato)
        {
            string fichero = Elegir(comoAparato ? "¿Por qué auricular o parlante escuchas? (ficheros de AutoEq)" : "¿Como qué auricular quieres que suene? (ficheros de AutoEq)", "ParametricEQ.txt o medición .csv|*.txt;*.csv");
            if (fichero == null) return;
            try
            {
                string pega;
                double[] color = LectorDeFirmas.Leer(File.ReadAllText(fichero), taller.Curva, out pega);
                if (pega == null) pega = sesion.AnadirFirma(LectorDeFirmas.NombreDesde(fichero), color, comoAparato);
                Avisar(pega ?? (comoAparato ? "Ahora se compensa «" + sesion.Aparato.Nombre + "»." : "Ahora suena como «" + sesion.Firma.Nombre + "»."));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Avisar("No se pudo abrir: " + e.Message); }
        }

        private void QuitarFirma() { QuitarFirma(sesion.Firma); }
        private void QuitarFirma(Firma f)
        {
            if (Confirmar("Quitar firma", "¿Quitar «" + f.Nombre + "»? " + (f.SoloAparato ? "Para volver a compensarlo habría que medir otra vez." : "Se quita de «Escucho por» y de «Que suene como»."))) sesion.QuitarFirma(f);
        }

        private void AbrirAparatos()
        {
            Func<string, bool, Action, MenuItem> fila; Action raya;
            ContextMenu menu = Menu(Pieza<Button>("BotonAparato"), out fila, out raya);
            menu.Placement = PlacementMode.Bottom;
            foreach (Firma f in sesion.Aparatos) fila(f.Nombre, f == sesion.Aparato, () => sesion.EscucharPor(f));
            raya();
            fila("Medir mis parlantes con el micrófono…", false, MedirParlantes);
            fila("Volumen máximo limpio…", false, ProbarVolumen);
            fila("Marcar frecuencias borrosas…", false, MarcarZonas);
            fila("Añadir auricular o parlante…", false, () => AnadirFirma(true));
            if (!sesion.Aparato.DeFabrica) fila("Quitar «" + sesion.Aparato.Nombre + "»…", false, () => QuitarFirma(sesion.Aparato));
            menu.IsOpen = true;
        }

        private void MedirParlantes()
        {
            if (Filtro != EstadoDelFiltro.Instalado)
            {
                Avisar(Filtro == EstadoDelFiltro.OtraSalida ? "Ahora suena «" + salida.Nombre + "», que no lleva el filtro. Para medir estos parlantes hay que ponerlo antes en esa salida." : "Para medir hace falta el filtro instalado: es el que pone la compensación.");
                return;
            }
            Pieza<ToggleButton>("Ruido").IsChecked = false;
            Firma antes = sesion.Aparato;
            new VentanaDeMedida(sesion, taller, raiz.Resources, salida.Nombre, Laboratorio.Microfonos(), (id, poner) => new Laboratorio(id, poner), Laboratorio.OirRuido) { Owner = this, Icon = Icon }.ShowDialog();
            if (sesion.Aparato != antes) Avisar("Ahora se compensa «" + sesion.Aparato.Nombre + "».");
        }

        private void ProbarVolumen()
        {
            Pieza<ToggleButton>("Ruido").IsChecked = false;
            new VentanaDeVolumen(sesion, raiz.Resources, salida.Nombre, Laboratorio.Microfonos(), id => new Laboratorio(id, b => { }), () => new VolumenDeWindows()) { Owner = this, Icon = Icon }.ShowDialog();
        }

        private void MarcarZonas()
        {
            if (Filtro != EstadoDelFiltro.Instalado) { Avisar("Para bajar frecuencias hace falta el filtro en la salida que está sonando."); return; }
            if (!sesion.Aparato.SoloAparato) { Avisar("Esto es para parlantes medidos con el micrófono. Elige antes los tuyos en «Escucho por»."); return; }
            if (sesion.Firma.SinCompensacion) { Avisar("Con «" + sesion.Firma.Nombre + "» no se corrige el parlante. Elige antes otra en «Que suene como»."); return; }
            Pieza<ToggleButton>("Ruido").IsChecked = false;
            var w = new VentanaDeZonas(sesion, raiz.Resources, salida.Nombre, () => new VolumenDeWindows()) { Owner = this, Icon = Icon }; w.ShowDialog();
            if (w.Guardada) Avisar("Guardado como «" + sesion.Aparato.Nombre + "» en «Escucho por». El original sigue ahí.");
        }

        private ContextMenu Menu(UIElement junto, out Func<string, bool, Action, MenuItem> fila, out Action raya)
        {
            var menu = new ContextMenu { PlacementTarget = junto, Style = (Style)raiz.FindResource("Menu") };
            fila = (texto, marcada, hacer) =>
            {
                var m = new MenuItem { Header = texto, IsChecked = marcada, Style = (Style)raiz.FindResource("FilaDeMenu") };
                m.Click += delegate { hacer(); };
                menu.Items.Add(m);
                return m;
            };
            raya = () => menu.Items.Add(new Separator { Style = (Style)raiz.FindResource("RayaDeMenu") });
            return menu;
        }

        private bool Confirmar(string titulo, string pregunta)
        { return MessageBox.Show(this, pregunta, titulo, MessageBoxButton.OKCancel, MessageBoxImage.None, MessageBoxResult.Cancel) == MessageBoxResult.OK; }

        // null si se cancela o si el fichero es demasiado grande para ser lo que se pide.
        private string Elegir(string titulo, string filtro)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = titulo, Filter = filtro };
            if (d.ShowDialog(this) != true) return null;
            if (new FileInfo(d.FileName).Length <= 1000000) return d.FileName;
            Avisar("Ese fichero es demasiado grande para ser un ajuste o una medición.");
            return null;
        }

        // «Añadir banda» sin ratón: en el hueco más ancho entre las que hay.
        private void AnadirEnHueco()
        {
            var bordes = sesion.Bandas.Select(b => Math.Log(b.Hz)).Concat(new[] { Math.Log(Banda.HzMin), Math.Log(Banda.HzMax) }).OrderBy(v => v).ToArray();
            int mejor = Enumerable.Range(0, bordes.Length - 1).OrderByDescending(i => bordes[i + 1] - bordes[i]).First();
            if (editor.Crear(new Banda(Forma.Campana, Math.Exp((bordes[mejor] + bordes[mejor + 1]) / 2), 1, 0), null)) editor.Seleccion = sesion.Bandas.Length - 1;
        }

        private void Guardar()
        {
            var campo = Pieza<TextBox>("CampoNombre");
            string pega = sesion.GuardarComoFirma(campo.Text);
            if (pega == null) campo.Clear();
            var aviso = Pieza<TextBlock>("AvisoNombre");
            aviso.Text = pega ?? "";
            aviso.Visibility = pega == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Importar()
        {
            string fichero = Elegir("Importar una ecualización de Equalizer APO o AutoEq", "Ajustes de texto (*.txt)|*.txt");
            if (fichero == null) return;
            try
            {
                Importado leido = Importador.Leer(File.ReadAllText(fichero));
                if (leido.Bandas.Count == 0) { Avisar("No hay bandas que importar en ese fichero. Sirve el «ParametricEQ.txt» de AutoEq."); return; }
                sesion.PonerBandas(leido.Bandas);
                Avisar("Importadas " + leido.Bandas.Count + " bandas" + (leido.Saltadas > 0 ? "; " + leido.Saltadas + " líneas no se pueden usar" : "") + ". Ponles nombre a la izquierda para guardarlas.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Avisar("No se pudo abrir: " + e.Message); }
        }

        private void AbrirMenu(int banda, Point donde)
        {
            Func<string, bool, Action, MenuItem> fila; Action raya;
            ContextMenu menu = Menu(editor, out fila, out raya);
            if (banda >= 0)
            {
                Banda b = sesion.Bandas[banda];
                for (int i = 0; i < Banda.Nombres.Length; i++) { var forma = (Forma)i; fila(Banda.Nombres[i], b.Forma == forma, () => CambiarElegida(x => x.ConForma(forma))); }
                raya();
                fila("Activa", b.Activa, () => CambiarElegida(x => x.ConActiva(!x.Activa)));
                fila("Oír solo esta zona", sesion.Solo == banda, () => sesion.Solo = sesion.Solo == banda ? -1 : banda);
                fila("Quitar banda", false, () => sesion.QuitarBanda(banda));
            }
            else
            {
                fila("Crear una banda aquí", false, () => { if (editor.Crear(EditorDeCurva.BandaPara(donde.X, donde.Y), null)) editor.Seleccion = sesion.Bandas.Length - 1; });
                fila("Importar bandas de un fichero…", false, Importar);
                raya();
                foreach (double g in new[] { 4.5, 3, 0 })
                    fila("Espectro inclinado " + g.ToString(CultureInfo.CurrentCulture) + " dB/oct" + (g == 3 ? " (ruido rosa plano)" : ""), editor.Inclinacion == g, () => editor.Inclinacion = g);
            }
            menu.IsOpen = true;
        }

        private void Avisar(string texto) { Registro.Anotar("AVISO", texto); nota = texto; PintarAviso(); }

        // ---------- pintar ----------

        private void Pintar()
        {
            if (editor == null || formas == null) return;
            bool dentro = pintando;
            pintando = true;
            Ajuste ajuste = sesion.Ajuste;
            PintarLista("ListaFirmas", sesion.Firmas.Select(f => f.Nombre), sesion.Firma.Nombre, ref firmasPintadas, n => sesion.ElegirFirma(sesion.Firmas.First(f => f.Nombre == n)));
            Pieza<TextBlock>("NombreAparato").Text = sesion.Aparato.Nombre;
            Pieza<Button>("BotonQuitarFirma").Visibility = sesion.Firma.DeFabrica ? Visibility.Collapsed : Visibility.Visible;
            Pieza<TextBlock>("Titulo").Text = sesion.Firma.Nombre;
            bool compensa = sesion.Ajuste.Firma.Length > 0;
            Pieza<TextBlock>("Subtitulo").Text = compensa && sesion.Firma == Firma.Neutra && !sesion.Modificado ? "Solo la compensación de " + sesion.Aparato.Nombre + ", sin firma encima"
                : (sesion.Modificado ? "Retocada, sin guardar" : sesion.Firma.DeFabrica ? "De fábrica" : "Guardada por ti")
                    + (sesion.CompensacionDentro ? ". Ya incluye la compensación de " + sesion.Aparato.Nombre : compensa ? ". Compensando " + sesion.Aparato.Nombre : "");
            Pieza<Button>("BotonVolver").Visibility = sesion.Modificado ? Visibility.Visible : Visibility.Collapsed;
            Pieza<Button>("BotonDeshacer").IsEnabled = sesion.PuedeDeshacer;
            Pieza<Button>("BotonRehacer").IsEnabled = sesion.PuedeRehacer;
            lados[sesion.EnB ? 1 : 0].IsChecked = true;
            Pieza<Button>("BotonCopiar").Content = sesion.EnB ? "Copiar a A" : "Copiar a B";
            Pieza<Button>("BotonCopiar").IsEnabled = !sesion.LadosIguales;
            Pieza<ToggleButton>("Igualar").IsChecked = sesion.Igualar;
            var encendido = Pieza<ToggleButton>("Encendido");
            encendido.IsChecked = ajuste.Activo;
            encendido.Content = ajuste.Activo ? "Encendido" : "Apagado";
            Pieza<ToggleButton>("ConWindows").IsChecked = arranque.Activo;
            PintarBandas(ajuste);
            double s; bajada = 0;
            if (ajuste.Activo) MotorNativo.Curva(ajuste, -1, new double[0], new double[0], out bajada, out s);
            double total = bajada + sesion.Nivel; string cuanto = Math.Abs(total).ToString("0.0", CultureInfo.CurrentCulture) + " dB";
            Pieza<TextBlock>("Margen").Text = Math.Abs(total) < 0.05 ? (sesion.Volumen > 0 ? "VOLUMEN ORIGINAL" : "") : total > 0 ? "SUBE " + cuanto : "BAJA " + cuanto;
            var volumen = Pieza<Slider>("Volumen");
            volumen.IsEnabled = ajuste.Activo; volumen.Value = sesion.Volumen; volumen.Foreground = Pincel(sesion.Volumen > 0 ? "Accent" : "Fg1");
            Pieza<TextBlock>("CifraVolumen").Text = sesion.Volumen > 0 ? Textos.Db(sesion.Volumen) : "0 dB";
            PintarAviso();
            pintando = dentro;
        }

        private void PintarBandas(Ajuste ajuste)
        {
            var lista = Pieza<StackPanel>("ListaBandas");
            while (barras.Count > ajuste.Bandas.Length) { barras.RemoveAt(barras.Count - 1); lista.Children.RemoveAt(barras.Count); }
            while (barras.Count < ajuste.Bandas.Length) { barras.Add(new BarraDeBanda(barras.Count, raiz, sesion, n => editor.Seleccion = n, () => pintando)); lista.Children.Add(barras[barras.Count - 1]); }
            int e = editor.Seleccion < ajuste.Bandas.Length ? editor.Seleccion : -1;
            for (int i = 0; i < barras.Count; i++) barras[i].Pintar(ajuste.Bandas[i], i == e);
            Pieza<FrameworkElement>("SinBanda").Visibility = e < 0 ? Visibility.Visible : Visibility.Collapsed;
            Pieza<FrameworkElement>("ConBanda").Visibility = e < 0 ? Visibility.Hidden : Visibility.Visible;
            if (e < 0) return;
            Banda elegida = ajuste.Bandas[e];
            formas[(int)elegida.Forma].IsChecked = true;
            pendientes[Array.IndexOf(Banda.Pendientes, elegida.Pendiente)].IsChecked = true;
            foreach (var c in campos) if (!c.Item1.IsKeyboardFocused || pintadaPara != e || !Escribiendo(c)) c.Item1.Text = c.Item2(elegida);
            pintadaPara = e;
            Pieza<FrameworkElement>("GrupoDb").Visibility = elegida.TieneGanancia ? Visibility.Visible : Visibility.Collapsed;
            Pieza<FrameworkElement>("GrupoQ").Visibility = elegida.TieneQ ? Visibility.Visible : Visibility.Collapsed;
            Pieza<FrameworkElement>("GrupoPendiente").Visibility = elegida.TienePendiente ? Visibility.Visible : Visibility.Collapsed;
            Pieza<ToggleButton>("BandaActiva").IsChecked = elegida.Activa;
            Pieza<ToggleButton>("BandaSola").IsChecked = sesion.Solo == e;
        }
        private int pintadaPara = -1;
        private static bool Escribiendo(Tuple<TextBox, Func<Banda, string>> c) { return c.Item1.IsKeyboardFocused && c.Item1.SelectionLength == 0; }

        private void PintarLista(string donde, IEnumerable<string> nombres, string elegido, ref string pintados, Action<string> elegir)
        {
            string ahora = string.Join("\n", nombres);
            var lista = Pieza<StackPanel>(donde);
            if (ahora != pintados)
            {
                lista.Children.Clear();
                foreach (string nombre in nombres)
                {
                    string n = nombre;
                    var fila = new RadioButton { Content = n, GroupName = donde, Style = (Style)raiz.FindResource("FilaDePerfil") };
                    fila.Checked += delegate { if (!pintando) elegir(n); };
                    lista.Children.Add(fila);
                }
                pintados = ahora;
            }
            foreach (RadioButton fila in lista.Children) fila.IsChecked = (string)fila.Content == elegido;
        }

        private void PintarEstadoDelFiltro()
        {
            Pieza<TextBlock>("TextoEstado").Text = Filtro == EstadoDelFiltro.Instalado ? "FILTRO EN " + salida.Nombre.ToUpperInvariant()
                : Filtro == EstadoDelFiltro.OtraSalida ? "SIN FILTRO EN " + salida.Nombre.ToUpperInvariant()
                : Filtro == EstadoDelFiltro.Incompleto ? "FILTRO INCOMPLETO" : "FILTRO SIN INSTALAR";
            Pieza<System.Windows.Shapes.Shape>("Led").Fill = Pincel(Filtro == EstadoDelFiltro.Instalado ? "Ok" : "Warn");
        }

        private void PintarAviso()
        {
            var aviso = Pieza<TextBlock>("Aviso");
            bool quisquillosa = sesion.Bandas.Any(b => b.Quisquillosa);
            aviso.Text = sesion.Problema ?? nota
                ?? (Filtro == EstadoDelFiltro.SinInstalar ? "El filtro no está instalado: los cambios se guardan, pero todavía no se oyen."
                : Filtro == EstadoDelFiltro.Incompleto ? "Falta una pieza del filtro, quizá por una actualización de Windows. Vuelve a ejecutar el instalador."
                : Filtro == EstadoDelFiltro.OtraSalida ? "Ahora suena «" + salida.Nombre + "», que no lleva el filtro: aquí no se oye ningún cambio."
                : quisquillosa ? "Por encima de 8 kHz, una campana tan estrecha cambia según cómo te pongas los auriculares. Una Q menor es más fiable." : "");
            aviso.Foreground = Pincel(sesion.Problema != null ? "Err" : nota != null || (Filtro == EstadoDelFiltro.Instalado && quisquillosa) ? "Fg2" : "Warn");
            aviso.Visibility = aviso.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
