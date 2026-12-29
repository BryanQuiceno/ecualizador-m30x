// =======================================
// ventana / presentacion — UNA BARRA POR PUNTO: subir o bajar la ganancia sin tocar la curva
// =======================================
//
// Es otra forma de mover el mismo punto: no guarda nada suyo, se repinta siempre desde la sesión.
//   arrastrar o pulsar en el carril = ganancia · rueda y flechas = pasos de 0,5 dB · cerca de 0 se queda en 0
// Los cortes y la muesca no tienen ganancia: su barra sale apagada. Un arrastre entero se deshace de una vez.

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Ecualizador
{
    public sealed class BarraDeBanda : StackPanel
    {
        private const double PegaACero = 0.25;
        private static int gestos;
        private readonly FrameworkElement raiz;
        private readonly TextBlock ganancia;
        private readonly RadioButton ficha;
        public readonly Slider Barra;

        public BarraDeBanda(int n, FrameworkElement raiz, SesionDeAjuste sesion, Action<int> elegir, Func<bool> pintando)
        {
            this.raiz = raiz;
            Width = 78;
            ganancia = new TextBlock { Style = (Style)raiz.FindResource("Etiqueta"), HorizontalAlignment = HorizontalAlignment.Center };
            Barra = new Slider { Style = (Style)raiz.FindResource("BarraDeBanda"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            ficha = new RadioButton { GroupName = "bandas", Style = (Style)raiz.FindResource("Ficha"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0) };
            AutomationProperties.SetName(Barra, "Ganancia de la banda " + (n + 1));
            AutomationProperties.SetName(ficha, "Banda " + (n + 1));
            Children.Add(ganancia); Children.Add(Barra); Children.Add(ficha);

            string arrastre = null;
            Barra.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => { arrastre = "arrastre de barra " + ++gestos; sesion.Aplazar = true; }));
            Barra.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) => { arrastre = null; sesion.Aplazar = false; sesion.GuardarPendiente(); }));
            Barra.PreviewMouseLeftButtonDown += delegate { elegir(n); };
            Barra.GotKeyboardFocus += delegate { elegir(n); };
            Barra.PreviewMouseWheel += (s, e) => { if (Barra.IsEnabled) Barra.Value += e.Delta / 120.0 * Barra.SmallChange; e.Handled = true; };
            Barra.ValueChanged += (s, e) =>
            {
                if (pintando() || n >= sesion.Bandas.Length) return;
                Banda b = sesion.Bandas[n];
                double db = Math.Round(e.NewValue, 1);
                if (arrastre != null && Math.Abs(db) < PegaACero) db = 0;
                if (db != b.Db) sesion.CambiarBanda(n, b.ConPunto(b.Hz, db), arrastre ?? "barra" + n);
            };
            ficha.Checked += delegate { if (!pintando()) elegir(n); };
        }

        public void Pintar(Banda b, bool elegida)
        {
            Barra.IsEnabled = b.TieneGanancia;
            Barra.Value = b.TieneGanancia ? b.Db : 0;
            Barra.Foreground = (Brush)raiz.FindResource(elegida ? "Accent" : "Fg1");
            ganancia.Text = b.TieneGanancia ? Textos.Db(b.Db) : "—";
            ficha.Content = Textos.Hz(b.Hz);
            ficha.IsChecked = elegida;
            Opacity = b.Activa ? 1 : 0.55;
        }
    }
}
