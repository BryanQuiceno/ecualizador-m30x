// =======================================
// ventana / aplicacion — LA SESIÓN: lo que se puede hacer con el ecualizador
// =======================================
//
// Cada acto cambia el ajuste, lo guarda (el filtro lo oye al momento) y avisa a la ventana.
// INVARIANTES:
//  - Si guardar falla, `Problema` lo dice; nunca se finge que el cambio está sonando.
//  - El usuario toca directamente los puntos de la firma; la compensación del aparato va aparte y no se toca a mano.
//  - Todo cambio de firma, de aparato o de puntos se puede deshacer. Un gesto (arrastrar, girar la rueda) es UN paso.
//  - Cada salida de sonido con filtro propio tiene su ajuste. Se edita la que está sonando.
//  - Mientras se mide un parlante el filtro lleva solo lo que pide la medición. Lo del usuario se aparta y vuelve al acabar, aunque el programa se corte.
//  - `Volumen` es del usuario: devuelve lo que el filtro baja para no saturar, y puede saturar si él quiere. Va con la salida, no con la firma, y no se deshace.
//  - `Solo` e `Igualar` son ayudas para escuchar: no se deshacen y no sobreviven a cerrar.
// COMPORTAMIENTO AUTOMÁTICO: los ajustes de versiones anteriores se abren sonando igual (si había ecualización aparte, sus bandas pasan a ser
// puntos de la firma). Cambiar de aparato recoloca los puntos si hace falta. Con `Igualar`, lo que suene más fuerte (A, B o el original) se baja a
// la sonoridad del más flojo (BS.1770 sobre ruido rosa), para que no gane el que suena más alto.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Ecualizador
{
    public interface IAlmacen
    {
        Guardado LeerAjuste(); // null si no hay o está dañado
        void GuardarAjuste(string texto);
        void Apartar();  // copia del ajuste a salvo; si no se devuelve, vuelve sola al abrir
        void Devolver();
        List<Firma> LeerFirmas();
        void GuardarFirmas(IEnumerable<Firma> firmas);
        bool CambiarDeSalida(string id); // true si esa salida usa otro ajuste
    }

    // `ConEcualizacion`: de cuando la firma iba en su capa y las bandas eran otra cosa.
    public sealed class Guardado { public Ajuste Ajuste; public double Volumen; public string Firma, Aparato; public bool ConEcualizacion; }

    public sealed class SesionDeAjuste
    {
        private sealed class Lado
        {
            public readonly Banda[] Bandas; public readonly Firma Firma;
            public Lado(IEnumerable<Banda> bandas, Firma firma) { Bandas = bandas.ToArray(); Firma = firma; }
        }
        private sealed class Estado
        {
            public readonly Lado A, B; public readonly bool EnB; public readonly Firma Aparato;
            public Estado(Lado a, Lado b, bool enB, Firma aparato) { A = a; B = b; EnB = enB; Aparato = aparato; }
            public Lado Actual { get { return EnB ? B : A; } }
            public Estado Con(Lado nuevo) { return EnB ? new Estado(A, nuevo, true, Aparato) : new Estado(nuevo, B, false, Aparato); }
            public Estado Con(IEnumerable<Banda> bandas) { return Con(new Lado(bandas, Actual.Firma)); }
        }

        private const int PasosMaximos = 200;
        private static readonly TimeSpan PausaDeGesto = TimeSpan.FromSeconds(1);
        private readonly IAlmacen almacen;
        private readonly Func<Ajuste, double> sonoridad;
        private readonly TallerDeFirmas taller;
        private readonly List<Firma> firmasPropias;
        private readonly List<Estado> atras = new List<Estado>(), adelante = new List<Estado>();
        private Estado estado;
        private volatile bool midiendo;
        private bool activo, igualar, porGuardar, tambienFirmas;
        private int solo = -1;
        private double volumen;
        private string gesto;
        private DateTime momentoDelGesto;

        public string Problema { get; private set; }
        public bool Aplazar; // mientras se arrastra, la ventana guarda a su ritmo con GuardarPendiente
        public event Action Cambiada = delegate { };

        public SesionDeAjuste(IAlmacen almacen, Func<Ajuste, double> sonoridad, TallerDeFirmas taller)
        {
            this.almacen = almacen; this.sonoridad = sonoridad; this.taller = taller;
            firmasPropias = almacen.LeerFirmas();
            Cargar();
        }

        private void Cargar()
        {
            Guardado g = almacen.LeerAjuste();
            activo = g == null || g.Ajuste.Activo;
            volumen = g == null ? 0 : Acotado(g.Volumen);
            Firma aparato = g == null ? Firma.M30x : Aparatos.FirstOrDefault(x => Firma.Mismo(x.Nombre, g.Aparato)) ?? Firma.M30x, firma;
            Banda[] bandas;
            if (g == null) bandas = (firma = Firma.Fabrica[0]).Puntos(aparato, taller);
            else if (g.Firma == null) // la primera versión: puntos y nada más
            {
                bandas = g.Ajuste.Bandas;
                firma = bandas.Length == 0 ? Firma.Ninguna : Firma.Fabrica.FirstOrDefault(f => Ecualizador.Ajuste.Iguales(f.Puntos(Firma.M30x, taller), bandas)) ?? Firma.Ninguna;
            }
            else
            {
                firma = Firmas.FirstOrDefault(f => Firma.Mismo(f.Nombre, g.Firma));
                bandas = g.ConEcualizacion && firma != null ? firma.Puntos(aparato, taller).Concat(g.Ajuste.Bandas).Take(Ecualizador.Ajuste.BandasMaximas).ToArray() : g.Ajuste.Bandas;
                // Antes se podía elegir el propio parlante como meta, y no se corregía nada: ahora queda su compensación sola.
                if (firma == null) firma = firmasPropias.Any(f => f.SoloAparato && Firma.Mismo(f.Nombre, g.Firma)) ? Firma.Neutra : Firma.Ninguna;
            }
            var lado = new Lado(bandas, firma);
            estado = new Estado(lado, lado, false, aparato);
            atras.Clear(); adelante.Clear(); gesto = null; solo = -1;
        }

        // Al cambiar de altavoces en Windows se pasa al ajuste de esa salida.
        public void CambiarDeSalida(string id)
        {
            if (midiendo) return;
            GuardarPendiente();
            if (!almacen.CambiarDeSalida(id)) return;
            Cargar();
            Cambiada();
        }

        public Ajuste Ajuste { get { return Con(activo, estado.Actual); } }
        private Ajuste Con(bool encendido, Lado l) { return new Ajuste(encendido, l.Bandas, l.Firma.Compensacion(Aparato, taller)); }
        // Por dónde se escucha.
        public Firma Aparato { get { return estado == null ? Firma.M30x : estado.Aparato; } }
        public IEnumerable<Firma> Aparatos { get { return new[] { Firma.M30x }.Concat(firmasPropias.Where(f => f.EsMedida)).Concat(new[] { Firma.SinCompensar }); } }
        public Firma Firma { get { return estado.Actual.Firma; } }
        public IEnumerable<Firma> Firmas { get { return Firma.Fabrica.Take(Firma.Fabrica.Length - 2).Concat(firmasPropias.Where(f => !f.SoloAparato)).Concat(new[] { Firma.Neutra, Firma.Ninguna }); } }
        public Banda[] Bandas { get { return estado.Actual.Bandas; } }
        public Banda[] CompensacionALaVista { get { return Firma.CompensacionALaVista(Aparato, taller); } }
        public bool CompensacionDentro { get { return Firma.LlevaDentro(Aparato); } }
        public bool Modificado { get { return !Ecualizador.Ajuste.Iguales(Bandas, Firma.Puntos(Aparato, taller)); } }
        public bool EnB { get { return estado.EnB; } }
        public bool LadosIguales { get { return estado.A.Firma == estado.B.Firma && Ecualizador.Ajuste.Iguales(estado.A.Bandas, estado.B.Bandas); } }
        public bool PuedeDeshacer { get { return atras.Count > 0; } }
        public bool PuedeRehacer { get { return adelante.Count > 0; } }

        public int Solo { get { return solo; } set { if (solo != value) { solo = value; Aplicar(); } } }
        public bool Igualar { get { return igualar; } set { if (igualar != value) { igualar = value; Aplicar(); } } }
        public double Atenuacion { get; private set; }
        public const double VolumenMaximo = 15; // el mismo tope que el filtro
        private static double Acotado(double v) { return Math.Round(Math.Max(0, Math.Min(VolumenMaximo, v)), 1); }
        public double Volumen { get { return volumen; } set { value = Acotado(value); if (volumen != value) { volumen = value; Aplicar(); } } }
        public double Nivel { get { return Atenuacion + (activo ? volumen : 0); } } // lo que se mueve el nivel aparte de la curva y su margen

        // Los puntos retocados se conservan salvo que en el aparato nuevo signifiquen otra cosa (llevaban dentro la compensación de los M30x, o al revés).
        public void EscucharPor(Firma aparato) { if (aparato != Aparato) { solo = -1; Cambiar(Hacia(estado, aparato)); } }
        private Estado Hacia(Estado e, Firma aparato)
        {
            Func<Lado, Lado> mudar = l => Ecualizador.Ajuste.Iguales(l.Bandas, l.Firma.Puntos(e.Aparato, taller)) || l.Firma.LlevaDentro(e.Aparato) != l.Firma.LlevaDentro(aparato)
                ? new Lado(l.Firma.Puntos(aparato, taller), l.Firma) : l;
            return new Estado(mudar(e.A), mudar(e.B), e.EnB, aparato);
        }
        public void ElegirFirma(Firma firma) { activo = true; solo = -1; Cambiar(estado.Con(new Lado(firma.Puntos(Aparato, taller), firma))); }

        // Entra en las dos listas (con `util`, solo en la de aparatos) y queda elegida como aparato o como meta. Devuelve null si se añadió, o qué hay que corregir.
        // Repetir un nombre propio la actualiza.
        public string AnadirFirma(string nombre, double[] color, bool comoAparato, Rango util = null)
        {
            string pega = Firma.PegaDelNombre(nombre);
            if (pega != null) return pega;
            Firma nueva = new Firma(nombre.Trim(), color, false, util);
            Poner(nueva);
            if (comoAparato) { solo = -1; Cambiar(Hacia(estado, nueva)); } else ElegirFirma(nueva);
            return null;
        }

        // Guarda los puntos que suenan ahora. Devuelve null si se guardó, o qué hay que corregir.
        public string GuardarComoFirma(string nombre)
        {
            string pega = Firma.PegaDelNombre(nombre);
            if (pega == null && firmasPropias.Any(f => f.EsMedida && Firma.Mismo(f.Nombre, nombre.Trim()))) pega = "Ese nombre es de una medición. Elige otro.";
            if (pega != null) return pega;
            var nueva = new Firma(nombre.Trim(), Bandas, Firma.BaseEn(Aparato));
            Poner(nueva);
            estado = estado.Con(new Lado(Bandas, nueva));
            Aplicar();
            return null;
        }

        // Sustituye a la que tuviera ese nombre, también donde estuviera en uso.
        private void Poner(Firma nueva)
        {
            int donde = firmasPropias.FindIndex(f => Firma.Mismo(f.Nombre, nueva.Nombre));
            tambienFirmas = true;
            if (donde < 0) { firmasPropias.Add(nueva); return; }
            Firma vieja = firmasPropias[donde];
            firmasPropias[donde] = nueva;
            Cambio(vieja, nueva, nueva.EsMedida ? nueva : Firma.SinCompensar);
        }

        public void QuitarFirma(Firma firma)
        {
            if (firma.DeFabrica || !firmasPropias.Remove(firma)) return;
            Cambio(firma, Firma.Ninguna, Firma.SinCompensar);
            tambienFirmas = true;
            Aplicar();
        }

        // Deshacer no puede devolver una firma que ya no existe.
        private void Cambio(Firma vieja, Firma meta, Firma aparato)
        {
            atras.Clear(); adelante.Clear(); solo = -1;
            Firma nuevo = Aparato == vieja ? aparato : Aparato;
            Func<Lado, Lado> mudar = l => l.Firma == vieja ? new Lado(meta.Puntos(nuevo, taller), meta) : l;
            estado = new Estado(mudar(estado.A), mudar(estado.B), EnB, estado.Aparato);
            if (nuevo != estado.Aparato) estado = Hacia(estado, nuevo);
        }

        public void Encender(bool encendido) { activo = encendido; Aplicar(); }
        public void ElegirLado(bool enB) { if (enB != EnB) { solo = -1; Cambiar(new Estado(estado.A, estado.B, enB, Aparato)); } }
        public void CopiarAlOtro() { Cambiar(new Estado(estado.Actual, estado.Actual, EnB, Aparato)); }

        public void VolverALaFirma() { solo = -1; Cambiar(estado.Con(Firma.Puntos(Aparato, taller))); }
        public void PonerBandas(IEnumerable<Banda> bandas) { activo = true; solo = -1; Cambiar(estado.Con(bandas)); }

        // `gesto`: los cambios seguidos con el mismo nombre se deshacen juntos.
        public void CambiarBanda(int i, Banda banda, string gesto = null)
        {
            var copia = (Banda[])Bandas.Clone();
            copia[i] = banda;
            Cambiar(estado.Con(copia), gesto);
        }

        // Devuelve su posición, o -1 si ya hay 24.
        public int AnadirBanda(Banda banda, string gesto = null)
        {
            if (Bandas.Length >= Ecualizador.Ajuste.BandasMaximas) return -1;
            solo = -1;
            Cambiar(estado.Con(Bandas.Concat(new[] { banda })), gesto);
            return Bandas.Length - 1;
        }

        public void QuitarBanda(int i) { solo = -1; Cambiar(estado.Con(Bandas.Where((b, n) => n != i))); }

        public void Deshacer() { Mover(atras, adelante); }
        public void Rehacer() { Mover(adelante, atras); }
        private void Mover(List<Estado> de, List<Estado> a)
        {
            if (de.Count == 0) return;
            a.Add(estado);
            estado = de[de.Count - 1];
            de.RemoveAt(de.Count - 1);
            gesto = null; solo = -1;
            Aplicar();
        }

        // ---------- mientras se mide un parlante ----------

        public void EmpezarMedida() { GuardarPendiente(); almacen.Apartar(); midiendo = true; }
        // Suena lo mismo que él tiene, pero con la barra VOLUMEN a 0.
        public void EmpezarPruebaDeVolumen() { EmpezarMedida(); almacen.GuardarAjuste(Ajuste.EnTexto()); }
        // Lo que él tiene, cambiando solo lo que se baja al parlante.
        public void SonarConRecortes(Banda[] recortes)
        {
            Banda[] c = Ajuste.Firma;
            if (midiendo) almacen.GuardarAjuste(new Ajuste(true, Bandas, c.Take(Math.Max(0, c.Length - Aparato.Recortes.Length)).Concat(recortes)).EnTexto());
        }
        // En una copia del parlante, para no perder el original; si ya es una copia de estas, en ella misma.
        public void GuardarRecortes(Banda[] recortes)
        {
            const string Marca = " limpio"; string nombre = Aparato.Nombre;
            if (Aparato.Recortes.Length == 0)
            {
                string corto = nombre.Substring(0, Math.Min(nombre.Length, Firma.LargoMaximoDelNombre - Marca.Length - 2)).Trim() + Marca; nombre = corto;
                for (int n = 2; firmasPropias.Any(f => Firma.Mismo(f.Nombre, nombre)); n++) nombre = corto + " " + n;
            }
            Firma nueva = Aparato.ConRecortes(nombre, recortes);
            Poner(nueva); solo = -1; Cambiar(Hacia(estado, nueva));
        }
        // Se llama desde el hilo que mide. Puntos y compensación juntos pueden pasar de 24: lo que no cabe va en la otra capa, que suena igual.
        public void SonarMedida(Banda[] todas)
        {
            const int Caben = Ecualizador.Ajuste.BandasMaximas;
            if (midiendo) almacen.GuardarAjuste(new Ajuste(true, todas.Take(Caben).ToArray(), todas.Skip(Caben).ToArray()).EnTexto());
        }
        public void AcabarMedida() { if (!midiendo) return; midiendo = false; almacen.Devolver(); Aplicar(); }

        public void GuardarPendiente() { if (porGuardar) Guardar(); }

        // Al salir del todo no se queda sonando ninguna ayuda de escucha.
        public void Cerrar() { AcabarMedida(); solo = -1; igualar = false; Aplazar = false; Aplicar(); }

        private void Cambiar(Estado nuevo, string gesto = null)
        {
            DateTime ahora = DateTime.UtcNow;
            bool sigue = gesto != null && gesto == this.gesto && (gesto.StartsWith("arrastre", StringComparison.Ordinal) || ahora - momentoDelGesto < PausaDeGesto);
            if (!sigue) { atras.Add(estado); if (atras.Count > PasosMaximos) atras.RemoveAt(0); }
            adelante.Clear();
            this.gesto = gesto; momentoDelGesto = ahora;
            estado = nuevo;
            Aplicar();
        }

        private void Aplicar()
        {
            Atenuacion = 0;
            if (igualar)
            {
                double a = sonoridad(Con(true, estado.A)) + volumen, b = sonoridad(Con(true, estado.B)) + volumen;
                Atenuacion = Math.Min(0, Math.Min(a, b)) - (activo ? EnB ? b : a : 0);
            }
            porGuardar = true;
            if (!Aplazar || tambienFirmas) Guardar();
            Cambiada();
        }

        private void Guardar()
        {
            if (midiendo) return; // queda pendiente hasta acabar
            porGuardar = false;
            string antes = Problema;
            try
            {
                if (tambienFirmas) { almacen.GuardarFirmas(firmasPropias); tambienFirmas = false; }
                almacen.GuardarAjuste(Ajuste.EnTexto("nombre-firma=" + Firma.Nombre + "\naparato=" + Aparato.Nombre + "\n", Atenuacion, solo, volumen));
                Problema = null;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Problema = "No se pudo guardar el cambio: " + e.Message;
            }
            if (Aplazar && antes != Problema) Cambiada();
        }
    }
}
