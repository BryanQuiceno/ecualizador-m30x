// =======================================
// ventana / presentacion — FRECUENCIAS BORROSAS: el usuario marca de oído dónde zumba el parlante y se baja solo eso
// =======================================
//
// Un tono recorre despacio las frecuencias. «Aquí» lo deja dando vueltas en esa zona, para confirmarla y afinar; al confirmarla se baja y el tono sigue.
// Suena con la firma y la compensación puestas, que es como escucha él, y con lo ya bajado: si una zona sigue mal, se marca otra vez y baja más.
// INVARIANTES:
//  - Al cerrar, por donde sea, deja de sonar y vuelven su volumen de Windows y su ajuste. Solo «Guardar y usar» cambia algo, y en una copia del parlante.
//  - Windows empieza al 10 % como mucho, y con los botones de aquí no pasa del 45 %. Si Windows cambia de salida, se calla: podrían ser los auriculares.
// COMPORTAMIENTO AUTOMÁTICO: al pulsar «Aquí» se descuentan 0,4 s, lo que se tarda en oírlo y pulsar. La barra VOLUMEN está a 0 mientras dura.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Ecualizador
{
    public sealed class VentanaDeZonas : Window
    {
        private static readonly string[] Requisitos =
        {
            "Quita de la mesa tazas y cosas sueltas, y pausa la música.",
            "Un tono sube despacio. Donde lo oigas borroso o zumbando, pulsa «Aquí» o la barra espaciadora.",
            "Se queda dando vueltas en esa zona para que la confirmes. Sujeta la caja y la mesa: si se calla al sujetar la mesa, no es el parlante.",
            "Lo que confirmes se baja 3 dB. Luego lo comparas con y sin el cambio, y decides si lo guardas.",
        };
        private const double AlEmpezar = 10, Tope = 45, PorOctava = 6, Reaccion = 0.4, Alrededor = 0.25, IdaCorta = 4;
        private readonly SesionDeAjuste sesion; private readonly Func<IMandoDeVolumen> tomarMando;
        private readonly FrameworkElement raiz; private readonly ZonasBorrosas zonas; private readonly double hzDesde;
        private readonly Func<double> reloj; private readonly bool callado; // pruebas: reloj propio y el tono no suena
        private readonly DispatcherTimer vigila = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private IMandoDeVolumen mano; private double suyo, empezo; private TonoDePrueba tono;
        private Recorrido recorrido; private double centro; // `centro`: la zona que se está confirmando, o 0
        private bool sonando, conCambio = true;
        public bool Guardada { get; private set; }

        public VentanaDeZonas(SesionDeAjuste sesion, ResourceDictionary tema, string salida, Func<IMandoDeVolumen> tomarMando, Func<double> reloj = null)
        {
            this.sesion = sesion; this.tomarMando = tomarMando; callado = reloj != null;
            var cuenta = Stopwatch.StartNew(); this.reloj = reloj ?? (() => cuenta.Elapsed.TotalSeconds);
            zonas = new ZonasBorrosas(sesion.Aparato.Recortes); hzDesde = Math.Max(80, sesion.Aparato.Util == null ? 80 : sesion.Aparato.Util.Desde);
            Title = "Frecuencias borrosas"; Width = 700; Height = 600; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Resources.MergedDictionaries.Add(tema);
            using (var xaml = typeof(VentanaDeZonas).Assembly.GetManifestResourceStream("zonas.xaml")) raiz = (FrameworkElement)XamlReader.Load(xaml);
            Content = raiz; Background = (Brush)FindResource("Bg0");
            Texto("Titulo", "Frecuencias borrosas");
            Texto("Explicacion", "Marca de oído dónde zumba «" + sesion.Aparato.Nombre + "» y se baja solo eso. Suena como lo escuchas ahora, con «" + sesion.Firma.Nombre + "» puesta.");
            VentanaDeMedida.PonerRequisitos(this, Pieza<StackPanel>("Requisitos"), "Va a sonar por «" + salida + "». Tienen que ser los parlantes: quítate los auriculares.", Requisitos);
            Pieza<Button>("Principal").Click += delegate { if (mano == null) Empezar(); else Aqui(); };
            Pieza<Button>("Segundo").Click += delegate { if (centro > 0) NoEra(); else Guardar(); };
            Pieza<Button>("Tono").Click += delegate { if (!Seguir()) return; if (sonando) Callar(); else Recorrer(centro > 0 ? recorrido : Entero()); Pintar(); };
            Pieza<Button>("Comparar").Click += delegate { if (!Seguir()) return; conCambio = !conCambio; Poner(); Pintar(); };
            foreach (var b in new[] { new { n = "Menos5", v = -5 }, new { n = "Menos1", v = -1 }, new { n = "Mas1", v = 1 }, new { n = "Mas5", v = 5 } }) { int v = b.v; Pieza<Button>(b.n).Click += delegate { Mover(v); }; }
            Pieza<Button>("Cerrar").Click += delegate { Close(); };
            vigila.Tick += delegate { Latir(); };
            Registro.Anotar("ZONAS ABRE", "suena por " + salida + ", " + sesion.Aparato.Nombre);
            Closed += delegate { Registro.Anotar("ZONAS CIERRA"); Dejar(); };
            Pintar();
        }

        private T Pieza<T>(string nombre) where T : class { return (T)raiz.FindName(nombre); }
        private void Texto(string donde, string texto) { Pieza<TextBlock>(donde).Text = texto; }
        private void Decir(string texto, string color = "Fg2") { if (texto.Length > 0) Registro.Anotar("ZONAS DICE", texto); Texto("Estado", texto); Pieza<TextBlock>("Estado").Foreground = (Brush)FindResource(color); }
        private static string Por(double p) { return p.ToString("0", CultureInfo.CurrentCulture) + " %"; }

        private void Empezar()
        {
            try { mano = tomarMando(); suyo = mano.Db; sesion.EmpezarPruebaDeVolumen(); if (mano.Porcentaje > AlEmpezar) mano.Porcentaje = AlEmpezar; Poner(); }
            catch (Exception e) when (e is COMException || e is IOException || e is UnauthorizedAccessException) { Dejar(); Decir("No se pudo empezar: " + e.Message, "Err"); return; }
            Decir("Sube Windows hasta donde lo usas, 45 % como mucho. Al cerrar vuelve tu volumen.");
            Recorrer(Entero()); vigila.Start(); Pintar(); Pieza<Button>("Principal").Focus();
        }

        // ---------- el tono ----------

        private Recorrido Entero() { return Desde(hzDesde); }
        private static Recorrido Desde(double hz) { return new Recorrido(hz, Recorrido.HzMaxima, PorOctava * Math.Log(Recorrido.HzMaxima / hz, 2), false); }

        private void Recorrer(Recorrido nuevo)
        {
            if (tono != null) tono.Dispose();
            recorrido = nuevo; tono = new TonoDePrueba(nuevo); if (!callado) tono.Sonar();
            empezo = reloj(); sonando = true;
        }
        private void Callar() { sonando = false; if (tono != null) tono.Dispose(); tono = null; }

        private void Latir()
        {
            if (!Seguir() || !sonando) return;
            double va = reloj() - empezo;
            if (!recorrido.Vuelve && va > recorrido.Dura + 0.5) { Recorrer(Entero()); va = 0; } // otra vuelta
            Texto("Frecuencia", Textos.Hz(recorrido.HzEn(va)));
        }

        // ---------- marcar ----------

        private void Aqui()
        {
            if (!Seguir() || !sonando) return;
            double hz = recorrido.HzEn(Math.Max(0, reloj() - empezo - Reaccion));
            if (centro == 0)
            {
                centro = hz; double ancho = Math.Pow(2, Alrededor);
                Registro.Anotar("ZONAS", "aquí: " + Registro.N(hz) + " Hz, Windows " + Registro.N(mano.Porcentaje) + " %"); Decir("");
                Recorrer(new Recorrido(hz / ancho, hz * ancho, IdaCorta, true)); Pintar(); return;
            }
            string pega = zonas.Marcar(hz); conCambio = true;
            Registro.Anotar("ZONAS", "confirmada: " + Registro.N(hz) + " Hz" + (pega == null ? "" : ", pero no se baja"));
            Decir(pega ?? "Bajada la zona de " + Textos.Hz(hz) + ". El tono sigue hacia arriba.", pega == null ? "Fg2" : "Err");
            Continuar();
        }
        private void NoEra() { if (!Seguir()) return; Registro.Anotar("ZONAS", "no era"); Decir("Descartada. El tono sigue hacia arriba."); Continuar(); }
        private void Continuar() { double hz = centro * Math.Pow(2, Alrededor); centro = 0; Poner(); Recorrer(hz < Recorrido.HzMaxima * 0.9 ? Desde(hz) : Entero()); Pintar(); }

        private void Poner()
        {
            try { sesion.SonarConRecortes(conCambio ? zonas.Recortes : new Banda[0]); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Decir("No se pudo aplicar: " + e.Message, "Err"); }
        }

        private void Mover(double cuanto)
        {
            if (!Seguir()) return;
            mano.Porcentaje = Math.Max(0, Math.Min(Tope, Math.Round(mano.Porcentaje) + cuanto)); Pintar();
        }

        private void Guardar()
        {
            if (!Seguir()) return;
            Banda[] r = zonas.Recortes; Dejar(); sesion.GuardarRecortes(r); Guardada = true;
            Registro.Anotar("ZONAS", "guardado como " + sesion.Aparato.Nombre); Close();
        }

        // false si ya no se puede seguir. Si Windows ha pasado a otra salida, se calla antes de decir nada.
        private bool Seguir()
        {
            if (mano == null) return false;
            if (mano.MismaSalida) { Texto("Windows", "WINDOWS AL " + Por(mano.Porcentaje)); return true; }
            Dejar(); Pintar(); Decir("Windows ha cambiado de salida de sonido. Lo he parado para no sonar fuerte donde no toca.", "Err");
            return false;
        }

        private void Dejar()
        {
            vigila.Stop(); Callar(); centro = 0; if (mano == null) { sesion.AcabarMedida(); return; }
            var m = mano; mano = null;
            try { m.Db = suyo; } catch (COMException) { } // la salida ya no está
            var d = m as IDisposable; if (d != null) d.Dispose();
            sesion.AcabarMedida();
        }

        private void Pintar()
        {
            bool dentro = mano != null, confirma = centro > 0; Banda[] r = zonas.Recortes;
            Pieza<FrameworkElement>("PaginaPreparar").Visibility = dentro ? Visibility.Collapsed : Visibility.Visible; Pieza<FrameworkElement>("PaginaOir").Visibility = dentro ? Visibility.Visible : Visibility.Collapsed;
            var principal = Pieza<Button>("Principal"); principal.Content = !dentro ? "Empezar" : confirma ? "Aquí, lo peor" : "Aquí"; principal.IsEnabled = !dentro || sonando; principal.Opacity = principal.IsEnabled ? 1 : 0.45;
            var segundo = Pieza<Button>("Segundo"); segundo.Content = confirma ? "No era" : "Guardar y usar"; segundo.Visibility = dentro && (confirma || r.Length > 0) ? Visibility.Visible : Visibility.Collapsed;
            Pieza<Button>("Cerrar").Content = dentro ? "Cerrar sin guardar" : "Cancelar";
            if (!dentro) return;
            Texto("Windows", "WINDOWS AL " + Por(mano.Porcentaje)); if (!sonando) Texto("Frecuencia", "—");
            Texto("Orden", !sonando ? "Tono callado. Pon tu música y compara con y sin el cambio, o vuelve a tocar el tono."
                : confirma ? "Da vueltas alrededor de " + Textos.Hz(centro) + ". Sujeta la mesa y luego la caja. Si el zumbido es del parlante, pulsa «Aquí, lo peor» justo cuando peor suene. Si venía de la mesa o ya no lo oyes, pulsa «No era»."
                : "Pulsa «Aquí» cuando se emborrone. Al llegar a 2 kHz vuelve a empezar solo. Si una zona ya bajada sigue sonando mal, márcala otra vez y baja 3 dB más.");
            Pieza<Button>("Tono").Content = sonando ? "Callar el tono" : "Tocar el tono";
            var comparar = Pieza<Button>("Comparar"); comparar.Content = conCambio ? "Oír sin el cambio" : "Oír con el cambio"; comparar.IsEnabled = r.Length > 0; comparar.Opacity = r.Length > 0 ? 1 : 0.45;
            var lista = Pieza<WrapPanel>("Zonas"); lista.Children.Clear();
            if (r.Length == 0) lista.Children.Add(new TextBlock { Text = "Nada todavía.", Foreground = (Brush)FindResource("Fg3"), Style = (Style)FindResource(typeof(TextBlock)) });
            foreach (Banda z in r)
            {
                Banda esta = z; var b = new Button { Content = Textos.Hz(z.Hz) + "  " + Textos.Db(z.Db) + "   ✕", Margin = new Thickness(0, 0, 8, 8), Opacity = conCambio ? 1 : 0.45 };
                System.Windows.Automation.AutomationProperties.SetName(b, "Quitar la zona de " + Textos.Hz(z.Hz));
                b.Click += delegate { if (!Seguir()) return; zonas.Quitar(esta); Registro.Anotar("ZONAS", "quitada: " + Registro.N(esta.Hz) + " Hz"); Poner(); Pintar(); };
                lista.Children.Add(b);
            }
        }
    }
}
