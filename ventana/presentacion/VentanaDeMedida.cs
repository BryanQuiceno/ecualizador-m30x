// =======================================
// ventana / presentacion — MEDIR MIS PARLANTES: guía al usuario por los puntos y enseña el antes y el después
// =======================================
//
// Lo único que hace el usuario es mover el micro y pulsar; volumen, entrada, cálculo y afinado van solos.
// INVARIANTE: al cerrar, por donde sea, deja de sonar y vuelve su ajuste. Solo se añade algo a sus listas si pulsa «Guardar y usar».
// COMPORTAMIENTO AUTOMÁTICO: al ajustar la ganancia suena ruido rosa y el micro está abierto; los dos se paran al seguir y al cerrar.
// Tras el último punto afina sin preguntar. Si esa comprobación falla, se conserva lo medido y se dice.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Ecualizador
{
    public sealed class VentanaDeMedida : Window
    {
        private static readonly string[] Requisitos =
        {
            "El micrófono está conectado a la Scarlett, donde va tu cabeza al escuchar. La ganancia se ajusta en el paso siguiente.",
            "En la Scarlett: DIRECT MONITOR apagado, o el micro se oiría por los parlantes. AIR, también apagado.",
            "Música y vídeos en pausa.",
        };
        private static readonly string[] Sitios =
        {
            "Pon el micrófono donde va tu cabeza al escuchar, a la altura de los oídos.",
            "Muévelo un palmo a la izquierda.",
            "Ahora, un palmo a la derecha del centro.",
            "Vuelve al centro y adelántalo un palmo hacia los parlantes.",
            "Vuelve al centro y súbelo un palmo. Después de este no lo muevas: se afina solo.",
        };
        private const double DescuadreRaro = 1.5, DiferenciaNotable = 2;

        private enum Pagina { Preparar, Micro, Punto, Resultado }
        private readonly SesionDeAjuste sesion;
        private readonly TallerDeFirmas taller;
        private readonly Func<string, Action<Banda[]>, ILaboratorio> montar;
        private readonly FrameworkElement raiz;
        private readonly DibujoDeMedida dibujo;
        private ILaboratorio lab;
        private Calibracion calibracion;
        private Pagina pagina;
        private string elegido;
        private bool comprobada;

        private readonly Action<string, Action<double[], double[]>, Func<bool>> oirRuido;
        private readonly DibujoDeAguja aguja;
        private Task escuchando = Task.FromResult(0);
        private int guardia; // cada escucha lleva su número: la vieja se para sola al empezar otra

        public bool Trabajando { get; private set; }

        public VentanaDeMedida(SesionDeAjuste sesion, TallerDeFirmas taller, ResourceDictionary tema, string salida, IList<Aparato> microfonos, Func<string, Action<Banda[]>, ILaboratorio> montar, Action<string, Action<double[], double[]>, Func<bool>> oirRuido)
        {
            this.oirRuido = oirRuido; this.sesion = sesion; this.taller = taller; this.montar = montar;
            Title = "Medir mis parlantes"; Width = 760; Height = 690; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Resources.MergedDictionaries.Add(tema);
            using (var xaml = typeof(VentanaDeMedida).Assembly.GetManifestResourceStream("medida.xaml")) raiz = (FrameworkElement)XamlReader.Load(xaml);
            Content = raiz; Background = Pincel("Bg0");
            Pieza<ContentControl>("Aguja").Content = aguja = new DibujoDeAguja(Pincel);
            Pieza<ContentControl>("Dibujo").Content = dibujo = new DibujoDeMedida(Pincel);

            PonerRequisitos(this, Pieza<StackPanel>("Requisitos"), "Va a sonar por «" + salida + "». Tienen que ser los parlantes, no los auriculares, con el volumen normal.", Requisitos);
            PonerMicrofonos(this, Pieza<StackPanel>("Microfonos"), microfonos, id => elegido = id);
            for (int i = 0; i < Calibracion.Puntos; i++) Pieza<StackPanel>("Marcas").Children.Add(new Rectangle { Width = 36, Height = 6, Margin = new Thickness(0, 0, 6, 0) });

            Pieza<Button>("Principal").Click += async delegate { await Avanzar(); };
            Pieza<Button>("Segundo").Click += delegate
            {
                Registro.Anotar("PULSA", Pieza<Button>("Segundo").Content.ToString());
                if (pagina == Pagina.Punto) { Ir(Pagina.Micro); return; } // los puntos ya medidos se conservan
                calibracion.OtraVuelta(); comprobada = false; Ir(Pagina.Punto);
            };
            Pieza<Button>("Cerrar").Click += delegate { Registro.Anotar("PULSA", Pieza<Button>("Cerrar").Content.ToString()); if (Trabajando) Parar(); else Close(); };
            Registro.Anotar("MEDIR ABRE", "suena por " + salida + "; micros: " + string.Join(", ", microfonos.Select(a => a.Nombre)));
            Closed += delegate { Registro.Anotar("MEDIR CIERRA"); Escuchar(false); Parar(); sesion.AcabarMedida(); };
            Ir(Pagina.Preparar);
            if (microfonos.Count == 0) { Decir("Windows no ve ningún micrófono conectado.", "Err"); Pieza<Button>("Principal").IsEnabled = false; }
        }

        // Las dos listas que comparte con la prueba de volumen.
        internal static void PonerRequisitos(Window w, Panel donde, string primero, string[] otros)
        {
            foreach (string r in new[] { primero }.Concat(otros))
            {
                var fila = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                fila.Children.Add(new Rectangle { Width = 6, Height = 6, Fill = (Brush)w.FindResource("Fg3"), Margin = new Thickness(0, 6, 12, 0), VerticalAlignment = VerticalAlignment.Top });
                fila.Children.Add(new TextBlock { Text = r, Style = (Style)w.FindResource(typeof(TextBlock)), TextWrapping = TextWrapping.Wrap });
                donde.Children.Add(fila);
            }
        }
        internal static void PonerMicrofonos(Window w, Panel donde, IList<Aparato> microfonos, Action<string> elegir)
        {
            foreach (Aparato a in microfonos)
            {
                Aparato este = a;
                var fila = new RadioButton { Content = a.Nombre, GroupName = "microfonos", Style = (Style)w.FindResource("FilaDePerfil") };
                fila.Checked += delegate { elegir(este.Id); };
                donde.Children.Add(fila);
                if (donde.Children.Count == 1) fila.IsChecked = true;
            }
        }

        private T Pieza<T>(string nombre) where T : class { return (T)raiz.FindName(nombre); }
        private Brush Pincel(string token) { return (Brush)FindResource(token); }
        private void Decir(string texto, string color = "Fg2") { if (texto.Length > 0) Registro.Anotar(color == "Err" ? "MEDIR FALLA" : "MEDIR DICE", texto); var t = Pieza<TextBlock>("Estado"); t.Text = texto; t.Foreground = Pincel(color); }
        private void Parar() { var l = lab as Laboratorio; if (l != null) l.Parar(); }

        private void Escuchar(bool si)
        {
            int mia = ++guardia; if (!si) return;
            int lecturas = 0; var ganancia = new GananciaDelMicro(); string cual = elegido; Task anterior = escuchando;
            PintarGanancia(null);
            escuchando = Task.Run(() =>
            {
                anterior.Wait();
                oirRuido(cual, (medio, pico) => Dispatcher.BeginInvoke(new Action(() => { if (mia != guardia) return; ganancia.Anadir(medio, pico); PintarGanancia(ganancia); if (lecturas++ % 10 == 0) Registro.Anotar("AGUJA", "entrada " + ganancia.Entrada + ", " + Registro.N(ganancia.Aguja) + " dB, " + ganancia.Estado + "; llega " + string.Join(" / ", medio.Select(Registro.N))); })), () => mia == System.Threading.Volatile.Read(ref guardia));
            });
        }

        private void PintarGanancia(GananciaDelMicro g)
        {
            EstadoDeGanancia e = g == null ? EstadoDeGanancia.Nada : g.Estado; string cual = g == null ? "" : " de la entrada " + g.Entrada;
            Pieza<TextBlock>("Orden").Text = g == null ? "Escuchando…"
                : e == EstadoDeGanancia.Nada ? "No llega nada del micrófono. Sube su ganancia; si no se mueve, mira el cable y si tiene interruptor."
                : e == EstadoDeGanancia.Floja ? "Sube despacio la ganancia" + cual + "."
                : e == EstadoDeGanancia.Bien ? "Así vale. Deja la perilla" + cual + " donde está y pulsa «Seguir»."
                : e == EstadoDeGanancia.Alta ? "Baja un poco la ganancia" + cual + "."
                : "Está saturando. Baja la ganancia" + cual + ".";
            aguja.Pintar(g == null ? (double?)null : g.Aguja, e);
        }

        // ---------- los pasos ----------

        // Lo que hace el botón principal en cada página. Público para poder probarlo entero.
        public async Task Avanzar()
        {
            if (Trabajando) return;
            Registro.Anotar("PULSA", Pieza<Button>("Principal").Content + " (" + Pieza<TextBlock>("Titulo").Text + ")");
            if (pagina == Pagina.Preparar)
            {
                string pega = Firma.PegaDelNombre(Pieza<TextBox>("Nombre").Text);
                if (pega != null) { Decir(pega, "Err"); return; }
                Firma meta = sesion.Firma;
                if (await Trabajar(() =>
                {
                    sesion.EmpezarMedida();
                    lab = montar(elegido, sesion.SonarMedida);
                    calibracion = new Calibracion(lab, taller, meta, Sm58.Curva);
                    calibracion.Paso += t => Dispatcher.BeginInvoke(new Action(() => { if (Trabajando) Decir(t + "…"); }));
                    lab.Poner(new Banda[0]);
                })) Ir(Pagina.Micro);
                else sesion.AcabarMedida();
            }
            else if (pagina == Pagina.Micro) { if (await Trabajar(calibracion.Preparar)) { Ir(Pagina.Punto); Decir("Micrófono encontrado en la entrada " + calibracion.Entrada + "."); } else if (IsLoaded) Escuchar(true); }
            else if (pagina == Pagina.Punto)
            {
                if (calibracion.Hechos < Calibracion.Puntos && !await Trabajar(calibracion.MedirPunto)) return;
                if (calibracion.Hechos < Calibracion.Puntos) { Ir(Pagina.Punto); return; }
                PintarMarcas();
                comprobada = await Trabajar(calibracion.Afinar);
                if (IsLoaded) Ir(Pagina.Resultado);
            }
            else
            {
                sesion.AcabarMedida();
                string pega = sesion.AnadirFirma(Pieza<TextBox>("Nombre").Text, calibracion.Firma.Color(taller), true, calibracion.Firma.Util);
                if (pega == null && sesion.Firma.SinCompensacion) sesion.ElegirFirma(Firma.Neutra); // con «Sin firma» no se compensaría nada
                if (pega == null) Close(); else Decir(pega, "Err");
            }
        }

        // false si no se pudo; el motivo queda a la vista y se puede repetir.
        private async Task<bool> Trabajar(Action hacer)
        {
            Trabajando = true; Escuchar(false); PintarBotones();
            try { Task callado = escuchando; await Task.Run(() => { callado.Wait(); ReanudarSiHaceFalta(); hacer(); }); Decir(""); return true; }
            catch (NoSePuedeMedir e) { Decir(e.Message, "Err"); }
            catch (OperationCanceledException) { Decir("Parado. Puedes repetir este paso."); }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException || e is IOException || e is UnauthorizedAccessException) { Decir("No se pudo medir: " + e.Message, "Err"); }
            finally { Trabajando = false; PintarBotones(); }
            return false;
        }
        private void ReanudarSiHaceFalta() { var l = lab as Laboratorio; if (l != null) l.Reanudar(); }

        // ---------- pintar ----------

        private void Ir(Pagina p)
        {
            pagina = p;
            Pieza<FrameworkElement>("PaginaPreparar").Visibility = p == Pagina.Preparar ? Visibility.Visible : Visibility.Collapsed;
            Pieza<FrameworkElement>("PaginaPunto").Visibility = p == Pagina.Punto ? Visibility.Visible : Visibility.Collapsed;
            Pieza<FrameworkElement>("PaginaResultado").Visibility = p == Pagina.Resultado ? Visibility.Visible : Visibility.Collapsed;
            var titulo = Pieza<TextBlock>("Titulo"); var explicacion = Pieza<TextBlock>("Explicacion");
            Escuchar(p == Pagina.Micro);
            Pieza<FrameworkElement>("PaginaMicro").Visibility = p == Pagina.Micro ? Visibility.Visible : Visibility.Collapsed;
            if (p == Pagina.Preparar)
            {
                titulo.Text = "Medir mis parlantes";
                explicacion.Text = "El programa toca un barrido de graves a agudos, lo escucha con el SM58 en cinco sitios y calcula qué hay que compensar. Son unos tres minutos. El sonido del micrófono no se guarda.";
                Decir("Primero se ajusta la ganancia del micrófono. Puedes parar cuando quieras.");
            }
            else if (p == Pagina.Micro)
            {
                titulo.Text = "Ajusta el micrófono";
                explicacion.Text = "Suena ruido por los parlantes. Gira en la Scarlett la perilla de la entrada del micrófono hasta llevar la aguja al 0; con que quede dentro de la zona marcada, sobra.";
                Decir("");
            }
            else if (p == Pagina.Punto)
            {
                titulo.Text = "Punto " + (calibracion.Hechos + 1) + " de " + Calibracion.Puntos;
                explicacion.Text = calibracion.Vuelta == 0 ? "Primera vuelta: cómo suenan ahora, sin compensar." : "Otra vuelta, ya con la compensación puesta: se comprueba y se afina.";
                Pieza<TextBlock>("Sitio").Text = Sitios[calibracion.Hechos];
                PintarMarcas();
            }
            else PintarResultado(titulo, explicacion);
            PintarBotones();
        }

        private void PintarMarcas()
        {
            int i = 0;
            foreach (Rectangle m in Pieza<StackPanel>("Marcas").Children) { m.Fill = Pincel(i < calibracion.Hechos ? "Fg1" : i == calibracion.Hechos ? "Accent" : "Bg4"); i++; }
        }

        private void PintarBotones()
        {
            var principal = Pieza<Button>("Principal"); var segundo = Pieza<Button>("Segundo");
            principal.IsEnabled = !Trabajando; principal.Opacity = Trabajando ? 0.45 : 1;
            principal.Content = Trabajando ? "Midiendo…" : pagina == Pagina.Preparar ? "Empezar" : pagina == Pagina.Micro ? "Seguir" : pagina == Pagina.Punto ? "Medir este punto" : "Guardar y usar";
            segundo.Content = pagina == Pagina.Punto ? "Ajustar micro" : "Otra vuelta";
            segundo.Visibility = !Trabajando && (pagina == Pagina.Resultado || pagina == Pagina.Punto && calibracion.Vuelta == 0) ? Visibility.Visible : Visibility.Collapsed;
            Pieza<Button>("Cerrar").Content = Trabajando ? "Parar" : pagina == Pagina.Resultado ? "Descartar" : "Cancelar";
        }

        private void PintarResultado(TextBlock titulo, TextBlock explicacion)
        {
            Calibracion c = calibracion; Rango r = c.Firma.Util;
            Func<double[], double> lejos = v => Enumerable.Range(0, Firma.Muestras).Where(i => r.Fuera(Firma.Hz[i]) == 0).Average(i => Math.Abs(v[i] - c.Meta[i]));
            Func<double, string> n = v => v.ToString("0.0", CultureInfo.CurrentCulture) + " dB";
            string meta = sesion.Firma == Firma.Ninguna ? "el sonido neutro" : "«" + sesion.Firma.Nombre + "»";
            titulo.Text = "Resultado";
            Registro.Anotar("RESULTADO", "de " + n(lejos(c.Antes)) + " a " + n(lejos(c.Despues)) + ", canales " + n(c.EntreCanales) + ", descuadre " + n(c.Descuadre));
            explicacion.Text = "Diferencia media con " + meta + ": de " + n(lejos(c.Antes)) + " a " + n(lejos(c.Despues)) + (c.Vuelta == 0 ? " (calculado; «Otra vuelta» lo mide en los cinco puntos)." : " (medido en los cinco puntos).");
            dibujo.Pintar(c.Antes, c.Despues, c.Meta, r);
            Pieza<TextBlock>("Cifras").Text = "Zona que se compensa: de " + Textos.Hz(r.Desde) + " a " + Textos.Hz(r.Hasta) + ". Fuera de ahí no se sube nada."
                + (c.EntreCanales > DiferenciaNotable ? "\nIzquierdo y derecho suenan distinto (" + n(c.EntreCanales) + " de media). La compensación es la misma para los dos." : "");
            if (!comprobada) Decir("No se pudo comprobar con la compensación puesta. Lo medido vale, pero conviene dar otra vuelta. " + Pieza<TextBlock>("Estado").Text, "Warn");
            else if (c.Descuadre > DescuadreRaro) Decir("Al volver a medir no salió lo esperado (" + n(c.Descuadre) + " de diferencia). Quizá se movió el micrófono, había ruido o hay otro ecualizador puesto. Repite la medición.", "Warn");
            else Decir("Comprobado: con la compensación suena lo calculado, con " + n(c.Descuadre) + " de diferencia.");
        }
    }

    // La aguja de la ganancia: 0 en el centro, la zona que vale marcada y ±30 dB a los lados.
    public sealed class DibujoDeAguja : FrameworkElement
    {
        private const double Alcance = 30, AltoCarril = 14, Carril = 58, AnchoAguja = 6;
        private readonly Func<string, Brush> pincel;
        private double? db; private EstadoDeGanancia estado;
        public DibujoDeAguja(Func<string, Brush> pincel) { this.pincel = pincel; }
        public void Pintar(double? db, EstadoDeGanancia estado) { this.db = db; this.estado = estado; InvalidateVisual(); }

        protected override void OnRender(DrawingContext d)
        {
            Func<double, double> x = v => ActualWidth * (0.5 + Math.Max(-Alcance, Math.Min(Alcance, v)) / (2 * Alcance));
            bool bien = estado == EstadoDeGanancia.Bien; string color = bien ? "Ok" : estado == EstadoDeGanancia.Satura ? "Err" : "Warn";
            Letra(d, db == null || estado == EstadoDeGanancia.Nada ? "NADA" : estado == EstadoDeGanancia.Satura ? "SATURA" : Math.Abs(db.Value) < 0.5 ? "0 dB" : (db > 0 ? "+" : "−") + Math.Abs(db.Value).ToString("0") + " dB", ActualWidth / 2, 0, db == null ? "Fg3" : color, 26);
            d.DrawRectangle(pincel("Bg1"), new Pen(pincel("Line2"), 1), new Rect(0.5, Carril + 0.5, ActualWidth - 1, AltoCarril));
            d.DrawRectangle(pincel("Bg4"), null, new Rect(x(-GananciaDelMicro.Margen), Carril + 1, x(GananciaDelMicro.Margen) - x(-GananciaDelMicro.Margen), AltoCarril - 1));
            d.DrawRectangle(pincel("Fg3"), null, new Rect(x(0) - 1, Carril - 6, 2, AltoCarril + 12));
            if (db != null) d.DrawRoundedRectangle(pincel(color), null, new Rect(Math.Max(0, Math.Min(ActualWidth - AnchoAguja, x(db.Value) - AnchoAguja / 2)), Carril - 8, AnchoAguja, AltoCarril + 16), 1, 1);
            Letra(d, "0", x(0), Carril + 26, "Fg2", 11); Letra(d, "SUBE", x(-21), Carril + 26, "Fg3", 11); Letra(d, "BAJA", x(21), Carril + 26, "Fg3", 11);
        }

        private void Letra(DrawingContext d, string texto, double centro, double y, string color, double cuerpo)
        {
            var t = new FormattedText(texto, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Cascadia Mono, Consolas"), cuerpo, pincel(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(t, new Point(centro - t.Width / 2, y));
        }
    }

    // Antes, después y meta sobre la misma escala.
    public sealed class DibujoDeMedida : FrameworkElement
    {
        private const double HzMin = 40, HzMax = 18000, Alcance = 15, Izquierda = 38, Abajo = 20, Arriba = 24;
        private readonly Func<string, Brush> pincel;
        private double[] antes, despues, meta; private Rango util;
        public DibujoDeMedida(Func<string, Brush> pincel) { this.pincel = pincel; }
        public void Pintar(double[] antes, double[] despues, double[] meta, Rango util) { this.antes = antes; this.despues = despues; this.meta = meta; this.util = util; InvalidateVisual(); }

        private double X(double hz) { return Izquierda + (ActualWidth - Izquierda) * Math.Log(hz / HzMin) / Math.Log(HzMax / HzMin); }
        private double Y(double db) { return Arriba + (ActualHeight - Abajo - Arriba) * (0.5 - Math.Max(-Alcance, Math.Min(Alcance, db)) / (2 * Alcance)); }

        protected override void OnRender(DrawingContext d)
        {
            if (antes == null) return;
            double alto = ActualHeight - Abajo; var raya = new Pen(pincel("Line1"), 1);
            foreach (double[] zona in new[] { new[] { HzMin, util.Desde }, new[] { util.Hasta, HzMax } })
                if (zona[1] > zona[0]) d.DrawRectangle(pincel("Bg1"), null, new Rect(X(zona[0]), Arriba, X(zona[1]) - X(zona[0]), alto - Arriba));
            for (int db = -12; db <= 12; db += 6) { d.DrawLine(raya, new Point(Izquierda, Y(db)), new Point(ActualWidth, Y(db))); Letra(d, (db > 0 ? "+" : db < 0 ? "−" : "") + Math.Abs(db), 0, Y(db) - 7, "Fg3"); }
            foreach (double hz in new[] { 50.0, 100, 200, 500, 1000, 2000, 5000, 10000 })
            { d.DrawLine(raya, new Point(X(hz), Arriba), new Point(X(hz), alto)); Letra(d, hz >= 1000 ? hz / 1000 + "k" : hz.ToString(), X(hz) - 8, alto + 4, "Fg3"); }
            Linea(d, antes, new Pen(pincel("Line3"), 1.5));
            Linea(d, meta, new Pen(pincel("Fg1"), 1.5) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) });
            Linea(d, despues, new Pen(pincel("Accent"), 2));
            double x = Izquierda;
            foreach (var t in new[] { new[] { "ANTES", "Fg3" }, new[] { "META", "Fg1" }, new[] { "DESPUÉS", "Accent" } }) x += 20 + Letra(d, t[0] == "META" ? "- - META" : "── " + t[0], x, 0, t[1]);
        }

        private void Linea(DrawingContext d, double[] db, Pen pluma)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                bool primero = true;
                for (int i = 0; i < Firma.Muestras; i++)
                {
                    if (Firma.Hz[i] < HzMin || Firma.Hz[i] > HzMax) continue;
                    var p = new Point(X(Firma.Hz[i]), Y(db[i]));
                    if (primero) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                    primero = false;
                }
            }
            d.DrawGeometry(null, pluma, g);
        }

        private double Letra(DrawingContext d, string texto, double x, double y, string color)
        {
            var t = new FormattedText(texto, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Cascadia Mono, Consolas"), 11, pincel(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(t, new Point(x, y));
            return t.Width;
        }
    }
}
