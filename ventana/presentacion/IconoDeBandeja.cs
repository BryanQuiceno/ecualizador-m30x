// =======================================
// ventana / presentacion — ICONO JUNTO AL RELOJ
// =======================================
//
// Clic: abre la ventana. Clic derecho: encender, firmas, ecualizaciones, abrir y salir.
// El dibujo cuenta el estado: color = ecualizando, gris = apagado, punto naranja = al filtro le falta algo.
// Salir cierra la ventana y el icono, NO la ecualización: el filtro vive dentro de Windows.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Ecualizador
{
    public sealed class IconoDeBandeja : IDisposable
    {
        [DllImport("user32")] private static extern bool DestroyIcon(IntPtr icono);
        private readonly NotifyIcon icono;
        private readonly SesionDeAjuste sesion;
        private readonly Func<EstadoDelFiltro> filtro;
        private readonly ArranqueConWindows arranque;
        private readonly Action<bool> abrirConWindows;
        private string pintado;
        public ContextMenuStrip Menu { get { return icono.ContextMenuStrip; } }

        public IconoDeBandeja(SesionDeAjuste sesion, Func<EstadoDelFiltro> filtro, ArranqueConWindows arranque, Action<bool> abrirConWindows, Action abrir, Action salir)
        {
            this.sesion = sesion; this.filtro = filtro;
            this.arranque = arranque; this.abrirConWindows = abrirConWindows;
            icono = new NotifyIcon { ContextMenuStrip = new ContextMenuStrip { Renderer = new Oscuro(), ShowImageMargin = false, ShowCheckMargin = true } };
            icono.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) abrir(); };
            icono.ContextMenuStrip.Opening += (s, e) => { Montar(abrir, salir); e.Cancel = false; };
            Montar(abrir, salir);
            sesion.Cambiada += Pintar;
            Pintar();
            icono.Visible = true;
        }

        private void Montar(Action abrir, Action salir)
        {
            var filas = icono.ContextMenuStrip.Items;
            filas.Clear();
            filas.Add(new ToolStripMenuItem("Encendido", null, delegate { sesion.Encender(!sesion.Ajuste.Activo); }) { Checked = sesion.Ajuste.Activo });
            filas.Add(new ToolStripSeparator());
            foreach (Firma f in sesion.Firmas)
                filas.Add(new ToolStripMenuItem(f.Nombre.Replace("&", "&&"), null, delegate { sesion.ElegirFirma(f); }) { Checked = f == sesion.Firma });
            filas.Add(new ToolStripSeparator());
            filas.Add(new ToolStripMenuItem("Abrir el ecualizador", null, delegate { abrir(); }));
            bool conWindows = arranque.Activo;
            filas.Add(new ToolStripMenuItem("Abrir con Windows", null, delegate { abrirConWindows(!conWindows); }) { Checked = conWindows });
            filas.Add(new ToolStripMenuItem("Salir (sigue ecualizando)", null, delegate { salir(); }));
            foreach (ToolStripItem f in filas) f.ForeColor = Color.FromArgb(0xE7, 0xE9, 0xE8);
        }

        public void Pintar()
        {
            EstadoDelFiltro estado = filtro();
            bool activo = sesion.Ajuste.Activo;
            string texto = "Ecualizador: " + (estado == EstadoDelFiltro.OtraSalida ? "esta salida no lleva el filtro" : estado != EstadoDelFiltro.Instalado ? "al filtro le falta algo" : activo ? sesion.Firma.Nombre : "apagado");
            if (texto.Length > 63) texto = texto.Substring(0, 63); // límite de Windows
            if (texto == pintado) return;
            pintado = texto;
            icono.Text = texto;
            Icon viejo = icono.Icon;
            icono.Icon = Dibujar(activo, estado != EstadoDelFiltro.Instalado);
            if (viejo != null) viejo.Dispose();
        }

        public static Icon Dibujar(bool activo, bool falta)
        {
            using (var b = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(b))
                using (var relleno = new SolidBrush(activo ? Color.FromArgb(0xCD, 0xA5, 0x6A) : Color.FromArgb(0x8A, 0x96, 0x99)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPolygon(relleno, new[] { new Point(2, 2), new Point(18, 2), new Point(30, 14), new Point(30, 30), new Point(14, 30), new Point(2, 18) });
                    if (falta) using (var aviso = new SolidBrush(Color.FromArgb(0xE0, 0x90, 0x4A))) using (var borde = new Pen(Color.FromArgb(0x0A, 0x0D, 0x0F), 3)) { g.DrawEllipse(borde, 18, 0, 13, 13); g.FillEllipse(aviso, 18, 0, 13, 13); }
                }
                IntPtr h = b.GetHicon();
                try { using (var i = Icon.FromHandle(h)) return (Icon)i.Clone(); } finally { DestroyIcon(h); }
            }
        }

        public void Dispose() { sesion.Cambiada -= Pintar; icono.Visible = false; icono.ContextMenuStrip.Dispose(); icono.Dispose(); }

        private sealed class Oscuro : ToolStripProfessionalRenderer
        {
            public Oscuro() : base(new Colores()) { RoundedEdges = false; }
            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                using (var b = new SolidBrush(Color.FromArgb(0xCD, 0xA5, 0x6A))) e.Graphics.FillRectangle(b, e.ImageRectangle.X + 5, e.ImageRectangle.Y + 5, 6, 6);
            }
        }
        private sealed class Colores : ProfessionalColorTable
        {
            private static readonly Color Fondo = Color.FromArgb(0x1A, 0x20, 0x24), Encima = Color.FromArgb(0x2E, 0x38, 0x3E), Linea = Color.FromArgb(0x3C, 0x48, 0x4F);
            public override Color ToolStripDropDownBackground { get { return Fondo; } }
            public override Color ImageMarginGradientBegin { get { return Fondo; } }
            public override Color ImageMarginGradientMiddle { get { return Fondo; } }
            public override Color ImageMarginGradientEnd { get { return Fondo; } }
            public override Color MenuItemSelected { get { return Encima; } }
            public override Color MenuItemBorder { get { return Encima; } }
            public override Color MenuBorder { get { return Linea; } }
            public override Color SeparatorDark { get { return Linea; } }
            public override Color SeparatorLight { get { return Fondo; } }
        }
    }
}
