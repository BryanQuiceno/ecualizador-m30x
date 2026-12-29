// =======================================
// ventana / presentacion — VOLUMEN MÁXIMO LIMPIO: a mano y de oído, o con el micrófono
// =======================================
//
// INVARIANTE: al cerrar, por donde sea, deja de sonar y vuelven su volumen de Windows y su ajuste. No cambia nada por su cuenta: solo informa.
// A mano manda el oído del usuario. Con el micrófono es orientativo: no distingue un parlante forzado de una taza que vibra.
// COMPORTAMIENTO AUTOMÁTICO: mientras dura, la barra VOLUMEN está a 0, para que no sature el programa antes que el parlante.
// Al tocar el tono, Windows baja al 10 % si estaba más alto. Si Windows cambia de salida, todo se calla: podrían ser los auriculares.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Ecualizador
{
    public sealed class VentanaDeVolumen : Window
    {
        private static readonly string[] Requisitos =
        {
            "Va a sonar FUERTE. Quita de la mesa tazas y cosas sueltas: al vibrar suenan como si el parlante se rompiera.",
            "Si tus parlantes tienen perilla de volumen, déjala como la usas siempre. El resultado vale para esa posición.",
            "A mano: subes tú y decides de oído. Es la que manda.",
            "Con el micrófono: sube solo y mide. Es orientativa. Ponlo donde escuchas, con la música en pausa.",
        };
        private readonly SesionDeAjuste sesion; private readonly Rango util;
        private readonly Func<string, ILaboratorio> montar; private readonly Func<IMandoDeVolumen> tomarMando;
        private readonly FrameworkElement raiz; private readonly bool callado; // pruebas: el tono no suena
        private const double AlEmpezar = 10;
        private readonly TonoDePrueba tono = new TonoDePrueba(); private readonly System.Windows.Threading.DispatcherTimer vigila = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private IMandoDeVolumen mano; private double suyo; private bool sonando;
        private ILaboratorio lab; private string elegido;
        public bool Trabajando { get; private set; }

        public VentanaDeVolumen(SesionDeAjuste sesion, ResourceDictionary tema, string salida, IList<Aparato> microfonos, Func<string, ILaboratorio> montar, Func<IMandoDeVolumen> tomarMando, bool callado = false)
        {
            this.callado = callado;
            this.sesion = sesion; this.montar = montar; this.tomarMando = tomarMando; util = sesion.Aparato.Util;
            Title = "Volumen máximo limpio"; Width = 700; Height = 580; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Resources.MergedDictionaries.Add(tema);
            using (var xaml = typeof(VentanaDeVolumen).Assembly.GetManifestResourceStream("volumen.xaml")) raiz = (FrameworkElement)XamlReader.Load(xaml);
            Content = raiz; Background = (Brush)FindResource("Bg0");
            Texto("Titulo", "Volumen máximo limpio");
            Texto("Explicacion", "Busca hasta dónde puedes subir Windows antes de que tus parlantes distorsionen. No cambia nada: al acabar vuelve tu volumen.");
            VentanaDeMedida.PonerRequisitos(this, Pieza<StackPanel>("Requisitos"), "Va a sonar por «" + salida + "». Tienen que ser los parlantes: quítate los auriculares.", Requisitos);
            VentanaDeMedida.PonerMicrofonos(this, Pieza<StackPanel>("Microfonos"), microfonos, id => elegido = id);
            Pieza<Button>("Principal").Click += delegate { if (mano == null) AMano(); else Marcar(); };
            Pieza<Button>("ConMicro").Click += async delegate { await Avanzar(); };
            Pieza<Button>("Tono").Click += delegate { Tocar(!sonando); };
            foreach (var b in new[] { new { n = "Menos5", v = -5 }, new { n = "Menos1", v = -1 }, new { n = "Mas1", v = 1 }, new { n = "Mas5", v = 5 } }) { int v = b.v; Pieza<Button>(b.n).Click += delegate { Mover(v); }; }
            vigila.Tick += delegate { SeguirAMano(); };
            Pieza<Button>("Cerrar").Click += delegate { if (Trabajando) Parar(); else Close(); };
            Registro.Anotar("VOLUMEN ABRE", "suena por " + salida);
            Closed += delegate { Registro.Anotar("VOLUMEN CIERRA"); Parar(); DejarLaMano(); tono.Dispose(); sesion.AcabarMedida(); };
            PintarBotones(false); Pieza<Button>("ConMicro").IsEnabled = microfonos.Count > 0;
        }

        private T Pieza<T>(string nombre) where T : class { return (T)raiz.FindName(nombre); }
        private void Texto(string donde, string texto) { Pieza<TextBlock>(donde).Text = texto; }
        private void Decir(string texto, string color = "Fg2") { if (texto.Length > 0) Registro.Anotar("VOLUMEN DICE", texto); Texto("Estado", texto); Pieza<TextBlock>("Estado").Foreground = (Brush)FindResource(color); }
        private void Parar() { var l = lab as Laboratorio; if (l != null) l.Parar(); }
        private void Cifras(bool si) { Pieza<FrameworkElement>("PaginaCifra").Visibility = si ? Visibility.Visible : Visibility.Collapsed; Pieza<FrameworkElement>("PaginaPreparar").Visibility = si ? Visibility.Collapsed : Visibility.Visible; }
        private void PintarBotones(bool conResultado)
        {
            var b = Pieza<Button>("Principal"); b.IsEnabled = !Trabajando; b.Opacity = Trabajando ? 0.45 : 1; b.Content = Trabajando ? "Sonando…" : mano != null ? "Aquí suena mal" : "A mano";
            Pieza<Button>("ConMicro").Visibility = Trabajando || mano != null ? Visibility.Collapsed : Visibility.Visible;
            Pieza<Button>("Cerrar").Content = Trabajando ? "Parar" : conResultado || mano != null ? "Cerrar" : "Cancelar";
        }

        // ---------- a mano ----------

        public void AMano()
        {
            if (Trabajando || mano != null) return;
            try { mano = tomarMando(); suyo = mano.Db; sesion.EmpezarPruebaDeVolumen(); }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException || e is IOException || e is UnauthorizedAccessException) { DejarLaMano(); Decir("No se pudo empezar: " + e.Message, "Err"); return; }
            Registro.Anotar("A MANO", "empieza con Windows al " + Registro.N(mano.Porcentaje) + " %");
            Pieza<FrameworkElement>("PaginaPreparar").Visibility = Pieza<FrameworkElement>("PaginaCifra").Visibility = Visibility.Collapsed; Pieza<FrameworkElement>("PaginaManual").Visibility = Visibility.Visible;
            Texto("Marcado", ""); Decir("Al cerrar vuelve tu volumen de antes, " + Por(mano.Porcentaje) + "."); Tocar(false); PintarBotones(false); vigila.Start();
        }

        private void Tocar(bool si)
        {
            if (si && !SeguirAMano()) return;
            if (si && mano.Porcentaje > AlEmpezar) mano.Porcentaje = AlEmpezar;
            sonando = si; if (!callado) { if (si) tono.Sonar(); else tono.Callar(); }
            Pieza<Button>("Tono").Content = si ? "Callar el tono" : "Tocar el tono";
            if (mano != null) Texto("Manual", Por(mano.Porcentaje));
        }

        private void Mover(double cuanto)
        {
            if (!SeguirAMano()) return;
            mano.Porcentaje = Math.Max(0, Math.Min(100, Math.Round(mano.Porcentaje) + cuanto)); Texto("Manual", Por(mano.Porcentaje));
        }

        private void Marcar()
        {
            if (!SeguirAMano()) return;
            double p = Math.Round(mano.Porcentaje), barra = sesion.Ajuste.Activo ? sesion.Volumen : 0;
            Registro.Anotar("A MANO", "suena mal al " + Registro.N(p) + " %, " + (sonando ? "con el tono" : "con su música"));
            Texto("Marcado", "Te suena mal al " + Por(p) + ". Baja de 1 en 1 hasta que suene limpio: ese es tu tope." + (barra > 0 ? " Vale con la barra VOLUMEN a 0; ahora la tienes a +" + Uno(barra) + " dB." : ""));
        }

        // false si ya no se puede seguir. Si Windows ha pasado a otra salida, se calla antes de decir nada.
        private bool SeguirAMano()
        {
            if (mano == null) return false;
            if (mano.MismaSalida) { Texto("Manual", Por(mano.Porcentaje)); return true; }
            DejarLaMano(); Cifras(false); PintarBotones(false);
            Decir("Windows ha cambiado de salida de sonido. Lo he parado para no sonar fuerte donde no toca.", "Err");
            return false;
        }

        private void DejarLaMano()
        {
            vigila.Stop(); if (mano == null) return;
            var m = mano; mano = null; sonando = false; tono.Callar();
            try { m.Db = suyo; } catch (System.Runtime.InteropServices.COMException) { } // la salida ya no está
            var d = m as IDisposable; if (d != null) d.Dispose();
            Pieza<FrameworkElement>("PaginaManual").Visibility = Visibility.Collapsed; sesion.AcabarMedida();
        }

        // ---------- con el micrófono ----------

        // Público para poder probarlo entero.
        public async Task Avanzar()
        {
            if (Trabajando || mano != null) return;
            Trabajando = true; PintarBotones(false); Cifras(true); Decir("");
            Texto("Rotulo", "SONANDO CON WINDOWS AL"); Texto("Cifra", "—"); Texto("Detalle", "Va subiendo solo. No hables mientras suena.");
            VolumenLimpio prueba = null; bool hecha = false; double barra = sesion.Ajuste.Activo ? sesion.Volumen : 0; string micro = elegido;
            try
            {
                await Task.Run(() =>
                {
                    lab = montar(micro); sesion.EmpezarPruebaDeVolumen();
                    IMandoDeVolumen mando = tomarMando(); // en este hilo: es el que lo usa
                    try
                    {
                        prueba = new VolumenLimpio(lab, mando, util, barra);
                        prueba.Sube += (p, db) => Dispatcher.BeginInvoke(new Action(() => { if (Trabajando) Texto("Cifra", Por(p)); }));
                        prueba.Buscar();
                    }
                    finally { var d = mando as IDisposable; if (d != null) d.Dispose(); }
                });
                hecha = true;
            }
            catch (NoSePuedeMedir e) { Decir(e.Message, "Err"); }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException || e is IOException || e is UnauthorizedAccessException) { Decir("No se pudo hacer la prueba: " + e.Message, "Err"); }
            finally { sesion.AcabarMedida(); Trabajando = false; }
            Cifras(hecha); if (hecha) Contar(prueba, barra);
            PintarBotones(hecha);
        }

        private static string Por(double p) { return p.ToString("0", CultureInfo.CurrentCulture) + " %"; }
        private static string Uno(double v) { return v.ToString("0.0", CultureInfo.CurrentCulture); }

        private void Contar(VolumenLimpio p, double barra)
        {
            bool alguno = p.LimpioPorcentaje != null; string roto = Por(p.RotoPorcentaje);
            Texto("Rotulo", "ORIENTATIVO: EL MICRO OYE LIMPIO HASTA EL"); Texto("Cifra", alguno ? Por(p.LimpioPorcentaje.Value) : "—");
            string t = p.Fin == FinDeSubida.Distorsion ? "Al " + roto + " oye un " + Uno(p.CuantoRoto) + " % de distorsión hacia " + Textos.Hz(p.HzRoto) + ". Puede que tú no la notes, o que sea algo vibrando en la mesa. Compruébalo «A mano»."
                : p.Fin == FinDeSubida.NoSubeMas ? "Desde ahí hasta el " + roto + " debía sonar " + Uno(p.DebiaSubir) + " dB más fuerte y solo subió " + Uno(p.CuantoRoto) + ": los parlantes ya no dan más. Subir más solo emborrona."
                : p.Fin == FinDeSubida.SaturaElMicro ? "Al " + roto + " se satura el micrófono, no se sabe si los parlantes. Baja su ganancia en la Scarlett y repite."
                : p.Fin == FinDeSubida.Parado ? "Lo paraste antes de encontrar el límite."
                : "Tus parlantes no llegan a su límite: con Windows al máximo siguen limpios. Si quieres más volumen, súbelo en los parlantes o en el monitor o amplificador al que van conectados, y repite.";
            if (!alguno && p.Fin == FinDeSubida.Distorsion) t += "";
            if (!alguno && p.Fin == FinDeSubida.Maximo) t += " Pero hay demasiado ruido para ver la distorsión.";
            if (alguno && barra > 0 && p.Fin != FinDeSubida.Maximo) t += "\n\nEso es con la barra VOLUMEN a 0. Como la tienes, a +" + Uno(barra) + " dB, serían " + Por(p.LimpioConBarra) + ". Para sonar igual de fuerte y más limpio, baja la barra y sube Windows.";
            Texto("Detalle", t);
            Registro.Anotar("VOLUMEN RESULTADO", Pieza<TextBlock>("Cifra").Text + ". " + t.Replace("\n", " "));
            Decir("Es orientativo: vale para la firma que tienes puesta y la perilla de los parlantes como está.");
        }
    }
}
