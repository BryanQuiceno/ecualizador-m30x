// =======================================
// ventana / presentacion — EL EDITOR: la curva que se toca con el ratón (instrumento MONOFORGE)
// =======================================
//
// Dibuja los decibelios que calcula el filtro, no una imitación. Apagado se ve plano y en gris.
// La línea continua es la firma, la que se toca; la de trazos, lo que se le compensa al aparato de salida, o la suma de las dos.
//   doble clic en vacío = crear · arrastrar = frecuencia y ganancia (Mayús fino, Ctrl solo ganancia)
//   rueda = Q · clic derecho = menú · Supr = quitar · flechas = mover · Av/Re Pág = Q
// Tres capas para no redibujar de más: rejilla y curva (al editar), espectro (30 veces por segundo).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Ecualizador
{
    public enum VistaDeEspectro { Ninguno, Despues, AntesYDespues }
    public enum LineaDeApoyo { Nada, Compensacion, Total }

    public sealed class EditorDeCurva : FrameworkElement
    {
        private const double DbMax = 20, AnchoEje = 34, AltoEje = 20, RadioDePunto = 7, Alcance = 14, SueloDelEspectro = -96;
        private static readonly double[] MarcasHz = { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 };
        private readonly Func<string, Brush> pincel;
        private readonly SesionDeAjuste sesion;
        private readonly DrawingVisual capaEspectro = new DrawingVisual(), capaCurva = new DrawingVisual();
        private double[] ejes = new double[0], total = new double[0], propia = new double[0], apoyo;
        private double margen;
        private int seleccion = -1, encima = -1, arrastres;
        private bool arrastrando;
        private Point desde; private Banda original;
        private double[] ultimoEspectro;

        public Func<Banda, string, bool> Crear;             // devuelve si cabía
        public event Action SeleccionCambiada = delegate { };
        public event Action<int, Point> MenuPedido = delegate { };
        public VistaDeEspectro Vista = VistaDeEspectro.AntesYDespues;
        public double Inclinacion = 4.5;
        public LineaDeApoyo Apoyo = LineaDeApoyo.Compensacion;

        public EditorDeCurva(Func<string, Brush> pincel, SesionDeAjuste sesion)
        {
            this.pincel = pincel; this.sesion = sesion;
            ClipToBounds = true; Focusable = true; FocusVisualStyle = null; Cursor = Cursors.Cross;
            AddVisualChild(capaEspectro); AddVisualChild(capaCurva);
            SizeChanged += delegate { Recalcular(); };
            GotKeyboardFocus += delegate { PintarCurva(); }; LostKeyboardFocus += delegate { PintarCurva(); };
        }

        protected override int VisualChildrenCount { get { return 2; } }
        protected override Visual GetVisualChild(int i) { return i == 0 ? capaEspectro : capaCurva; }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }

        public int Seleccion
        {
            get { return seleccion; }
            set { if (value != seleccion) { seleccion = value; SeleccionCambiada(); PintarCurva(); } }
        }

        private double Ancho { get { return Math.Max(1, ActualWidth - AnchoEje); } }
        private double Alto { get { return Math.Max(1, ActualHeight - AltoEje); } }
        private double X(double hz) { return AnchoEje + Ancho * Math.Log(hz / Banda.HzMin) / Math.Log(Banda.HzMax / Banda.HzMin); }
        private double Y(double db) { return Alto * (1 - (Math.Max(-DbMax, Math.Min(DbMax, db)) + DbMax) / (2 * DbMax)); }
        private double HzEn(double x) { return Banda.HzMin * Math.Pow(Banda.HzMax / Banda.HzMin, Math.Max(0, Math.Min(1, (x - AnchoEje) / Ancho))); }
        private double DbEn(double y) { return DbMax * (1 - 2 * y / Alto); }

        public void Recalcular()
        {
            if (ActualWidth < 80 || ActualHeight < 60) return;
            if (seleccion >= sesion.Bandas.Length) seleccion = -1;
            ejes = Enumerable.Range(0, (int)Ancho / 2 + 1).Select(i => HzEn(AnchoEje + i * 2.0)).ToArray();
            total = new double[ejes.Length]; propia = new double[ejes.Length]; apoyo = null;
            double s, m;
            margen = 0;
            Ajuste a = sesion.Ajuste;
            if (a.Activo)
            {
                MotorNativo.Curva(a, -1, ejes, total, out margen, out s);
                if (a.Firma.Length == 0) propia = total; else MotorNativo.Curva(new Ajuste(true, a.Bandas), -1, ejes, propia, out m, out s);
                Banda[] compensacion = sesion.CompensacionALaVista;
                if (Apoyo == LineaDeApoyo.Total && a.Firma.Length > 0) apoyo = total;
                if (Apoyo == LineaDeApoyo.Compensacion && compensacion.Length > 0) MotorNativo.Curva(new Ajuste(true, compensacion), -1, ejes, apoyo = new double[ejes.Length], out m, out s);
            }
            PintarCurva();
        }

        // ---------- dibujo ----------

        protected override void OnRender(DrawingContext d)
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var fina = new Pen(pincel("Line1"), 1); var cero = new Pen(pincel("Line3"), 1);
            foreach (double hz in MarcasHz)
            {
                d.DrawLine(fina, new Point(X(hz), 0), new Point(X(hz), Alto));
                var t = Texto(hz >= 1000 ? hz / 1000 + "k" : hz.ToString(CultureInfo.InvariantCulture), "Fg3");
                d.DrawText(t, new Point(Math.Min(X(hz) - t.Width / 2, ActualWidth - t.Width), Alto + 5));
            }
            for (int db = -18; db <= 18; db += 6)
            {
                d.DrawLine(db == 0 ? cero : fina, new Point(AnchoEje, Y(db)), new Point(ActualWidth, Y(db)));
                var t = Texto(db > 0 ? "+" + db : db < 0 ? "−" + -db : "0", "Fg3");
                d.DrawText(t, new Point(AnchoEje - 8 - t.Width, Y(db) - t.Height / 2));
            }
        }

        public void PintarEspectro(double[] db)
        {
            ultimoEspectro = db;
            using (var d = capaEspectro.RenderOpen())
            {
                if (Vista == VistaDeEspectro.Ninguno || db == null || ejes.Length == 0) return;
                int n = db.Length;
                var x = new double[n]; var despues = new double[n]; var antes = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double hz = Banda.HzMin * Math.Pow(Banda.HzMax / Banda.HzMin, i / (n - 1.0)), subida = Inclinacion * Math.Log(hz / 1000, 2);
                    x[i] = X(hz);
                    double curva = total[Math.Min(total.Length - 1, (int)Math.Round((x[i] - AnchoEje) / 2))];
                    bool vacio = db[i] < -110;
                    despues[i] = vacio ? SueloDelEspectro : db[i] + subida;
                    antes[i] = vacio ? SueloDelEspectro : db[i] + subida - curva - margen - sesion.Nivel;
                }
                d.PushClip(new RectangleGeometry(new Rect(AnchoEje, 0, Ancho, Alto)));
                d.DrawGeometry(Suave("Fg3", 0.20), null, Trazo(x, despues, true));
                d.DrawGeometry(null, new Pen(Suave("Fg3", 0.55), 1), Trazo(x, despues, false));
                if (Vista == VistaDeEspectro.AntesYDespues && sesion.Ajuste.Activo && sesion.Solo < 0)
                    d.DrawGeometry(null, new Pen(Suave("Fg2", 0.6), 1) { DashStyle = new DashStyle(new double[] { 1, 3 }, 0) }, Trazo(x, antes, false));
                d.Pop();
            }
        }

        private Geometry Trazo(double[] x, double[] db, bool cerrado)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                if (cerrado) c.BeginFigure(new Point(x[0], Alto), true, true);
                for (int i = 0; i < x.Length; i++)
                {
                    var p = new Point(x[i], Alto * Math.Max(-0.1, Math.Min(1, db[i] / SueloDelEspectro)));
                    if (i == 0 && !cerrado) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                }
                if (cerrado) c.LineTo(new Point(x[x.Length - 1], Alto), false, false);
            }
            g.Freeze();
            return g;
        }

        private void PintarCurva()
        {
            using (var d = capaCurva.RenderOpen())
            {
                if (ejes.Length == 0) return;
                bool activo = sesion.Ajuste.Activo;
                Banda[] bandas = sesion.Bandas;
                d.PushClip(new RectangleGeometry(new Rect(AnchoEje, 0, Ancho, Alto)));
                if (apoyo != null)
                    d.DrawGeometry(null, new Pen(pincel("Fg2"), 1.5) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) }, Linea(ejes, apoyo, false));
                if (activo && seleccion >= 0 && bandas[seleccion].Activa)
                {
                    var suya = new double[ejes.Length]; double a, b;
                    MotorNativo.Curva(sesion.Ajuste, seleccion, ejes, suya, out a, out b);
                    d.DrawGeometry(Suave("Accent", 0.16), new Pen(Suave("Accent", 0.5), 1), Linea(ejes, suya, true));
                }
                d.DrawGeometry(null, new Pen(pincel(activo ? "Accent" : "Fg3"), 2), Linea(ejes, propia, false));
                d.Pop();
                for (int i = 0; i < bandas.Length; i++) if (i != seleccion) PintarPunto(d, i, bandas[i], activo);
                if (seleccion >= 0) PintarPunto(d, seleccion, bandas[seleccion], activo);
                int leida = arrastrando || encima < 0 ? seleccion : encima;
                if (leida >= 0 && leida < bandas.Length && (arrastrando || encima >= 0)) PintarLectura(d, bandas[leida]);
            }
        }

        private Point PuntoDe(Banda b) { return new Point(X(b.Hz), Y(b.TieneGanancia ? b.Forma == Forma.Inclinacion ? 0 : b.Db : 0)); }

        private void PintarPunto(DrawingContext d, int i, Banda b, bool activo)
        {
            Point p = PuntoDe(b);
            bool elegida = i == seleccion, viva = activo && b.Activa;
            if (elegida && IsKeyboardFocused) d.DrawRectangle(null, new Pen(pincel("Accent"), 1), new Rect(p.X - 12, p.Y - 12, 24, 24));
            double r = i == encima || elegida ? RadioDePunto + 1.5 : RadioDePunto;
            d.DrawRectangle(viva ? pincel(elegida ? "Accent" : "Fg1") : pincel("Bg2"), new Pen(pincel(viva ? "Bg0" : elegida ? "Accent" : "Fg3"), 1), new Rect(p.X - r, p.Y - r, 2 * r, 2 * r));
            var t = Texto((i + 1).ToString(CultureInfo.InvariantCulture), viva ? "Bg0" : "Fg3");
            d.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
        }

        private void PintarLectura(DrawingContext d, Banda b)
        {
            string s = Textos.Hz(b.Hz) + (b.TieneGanancia ? "  " + Textos.Db(b.Db) : "") + (b.TieneQ ? "  Q " + Textos.Q(b.Q) : "");
            var t = Texto(s, "Fg1"); Point p = PuntoDe(b);
            double x = Math.Max(AnchoEje + 4, Math.Min(ActualWidth - t.Width - 20, p.X - t.Width / 2 - 8)), y = p.Y > 48 ? p.Y - 42 : p.Y + 18;
            d.DrawRoundedRectangle(pincel("Bg3"), new Pen(pincel("Line2"), 1), new Rect(x, y, t.Width + 16, 24), 3, 3);
            d.DrawText(t, new Point(x + 8, y + 12 - t.Height / 2));
        }

        private Geometry Linea(double[] hz, double[] db, bool hastaCero)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(X(hz[0]), hastaCero ? Y(0) : YSinTope(db[0])), hastaCero, hastaCero);
                for (int i = hastaCero ? 0 : 1; i < hz.Length; i++) c.LineTo(new Point(X(hz[i]), YSinTope(db[i])), true, true);
                if (hastaCero) c.LineTo(new Point(X(hz[hz.Length - 1]), Y(0)), false, false);
            }
            g.Freeze();
            return g;
        }
        private double YSinTope(double db) { return Alto * (1 - (Math.Max(-60, Math.Min(60, db)) + DbMax) / (2 * DbMax)); }

        private Brush Suave(string token, double opacidad)
        {
            var b = new SolidColorBrush(((SolidColorBrush)pincel(token)).Color) { Opacity = opacidad };
            b.Freeze();
            return b;
        }

        private FormattedText Texto(string t, string color)
        {
            return new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Geist Mono, Cascadia Mono, Consolas"), 11, pincel(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        // ---------- ratón: gestos con su punto (los prueba editor.pruebas.cs) y, debajo, los sucesos de Windows ----------

        private int PuntoBajo(Point p)
        {
            Banda[] bandas = sesion.Bandas;
            int mejor = -1; double cerca = Alcance;
            for (int i = 0; i < bandas.Length; i++)
            {
                double lejos = (PuntoDe(bandas[i]) - p).Length - (i == seleccion ? 3 : 0);
                if (lejos < cerca) { cerca = lejos; mejor = i; }
            }
            return mejor;
        }

        // En los extremos lo útil suele ser un estante; en medio, una campana.
        public static Banda BandaPara(double hz, double db)
        {
            Forma forma = hz < 60 ? Forma.EstanteGrave : hz > 11000 ? Forma.EstanteAgudo : Forma.Campana;
            return new Banda(forma, hz, forma == Forma.Campana ? 1 : Banda.QNeutra, db);
        }

        public void Apretar(Point p, int clics)
        {
            int punto = PuntoBajo(p);
            arrastres++;
            if (punto < 0 && clics == 2 && p.X >= AnchoEje && p.Y <= Alto)
            {
                if (!Crear(BandaPara(HzEn(p.X), DbEn(p.Y)), "arrastre" + arrastres)) return;
                punto = sesion.Bandas.Length - 1;
            }
            Seleccion = punto;
            if (punto >= 0) { arrastrando = true; desde = p; original = sesion.Bandas[punto]; sesion.Aplazar = true; }
            PintarCurva();
        }

        public void Mover(Point p, bool fino, bool soloGanancia)
        {
            if (!arrastrando)
            {
                int ahora = PuntoBajo(p);
                if (ahora != encima) { encima = ahora; Cursor = encima >= 0 ? Cursors.SizeAll : Cursors.Cross; PintarCurva(); }
                return;
            }
            if (seleccion < 0) return; // la quitaron con el teclado a mitad del gesto
            double paso = fino ? 0.2 : 1;
            double hz = soloGanancia ? original.Hz : original.Hz * Math.Pow(Banda.HzMax / Banda.HzMin, (p.X - desde.X) * paso / Ancho);
            double db = original.Db - (p.Y - desde.Y) * paso * 2 * DbMax / Alto;
            if (Math.Abs(db) < 0.25 && !fino) db = 0;
            Banda nueva = original.ConPunto(hz, db);
            if (nueva.EnTexto() != sesion.Bandas[seleccion].EnTexto()) sesion.CambiarBanda(seleccion, nueva, "arrastre" + arrastres);
        }

        public void Soltar()
        {
            if (!arrastrando) return;
            arrastrando = false; sesion.Aplazar = false; sesion.GuardarPendiente(); PintarCurva();
        }

        public bool Rodar(double pasos)
        {
            int i = arrastrando || encima < 0 ? seleccion : encima;
            if (i < 0) return false;
            Seleccion = i;
            CambiarQ(i, pasos);
            if (arrastrando) original = original.ConQ(sesion.Bandas[i].Q);
            return true;
        }

        private static bool Tecla(ModifierKeys t) { return (Keyboard.Modifiers & t) != 0; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); Apretar(e.GetPosition(this), e.ClickCount); if (arrastrando) CaptureMouse(); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { Mover(e.GetPosition(this), Tecla(ModifierKeys.Shift), Tecla(ModifierKeys.Control)); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); Soltar(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { Soltar(); }
        protected override void OnMouseLeave(MouseEventArgs e) { if (encima >= 0) { encima = -1; PintarCurva(); } }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { e.Handled = Rodar(e.Delta / 120.0); }

        private void CambiarQ(int i, double pasos)
        {
            Banda b = sesion.Bandas[i];
            if (b.TieneQ) sesion.CambiarBanda(i, b.ConQ(b.Q * Math.Pow(1.1, pasos)), arrastrando ? "arrastre" + arrastres : "q" + i);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(this);
            int i = PuntoBajo(p);
            if (i >= 0) Seleccion = i;
            MenuPedido(i, new Point(HzEn(p.X), DbEn(p.Y)));
            e.Handled = true;
        }

        // ---------- teclado ----------

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = sesion.Bandas.Length;
            if (n == 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
            if (seleccion < 0) { if (e.Key >= Key.Left && e.Key <= Key.Down) { Seleccion = 0; e.Handled = true; } return; }
            Banda b = sesion.Bandas[seleccion];
            bool fino = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            double db = fino ? 0.1 : 0.5, hz = Math.Pow(2, fino ? 1 / 48.0 : 1 / 12.0);
            e.Handled = true;
            switch (e.Key)
            {
                case Key.Up: sesion.CambiarBanda(seleccion, b.ConPunto(b.Hz, b.Db + db), "tecla" + seleccion); break;
                case Key.Down: sesion.CambiarBanda(seleccion, b.ConPunto(b.Hz, b.Db - db), "tecla" + seleccion); break;
                case Key.Right: sesion.CambiarBanda(seleccion, b.ConPunto(b.Hz * hz, b.Db), "tecla" + seleccion); break;
                case Key.Left: sesion.CambiarBanda(seleccion, b.ConPunto(b.Hz / hz, b.Db), "tecla" + seleccion); break;
                case Key.PageUp: CambiarQ(seleccion, 1); break;
                case Key.PageDown: CambiarQ(seleccion, -1); break;
                case Key.Delete: sesion.QuitarBanda(seleccion); break;
                case Key.Escape: Seleccion = -1; break;
                default: e.Handled = false; break;
            }
        }
    }
}
