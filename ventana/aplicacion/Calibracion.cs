// =======================================
// ventana / aplicacion — LA CALIBRACIÓN: medir el parlante, compensarlo, volver a medir y afinar
// =======================================
//
// Orden: barrido → compensación automática → repetir hasta afinar → encima, la meta y el ecualizador.
// COMPORTAMIENTO AUTOMÁTICO:
//  - Empieza muy bajo y sube de 6 en 6 dB hasta que el micro oye bien; nunca pasa de −12 dBFS. Si satura, no sigue.
//  - Elige sola la entrada donde está el micro: la que más claro oye el barrido. Si ninguna lo oye, dice si no llega nada o si llega flojo.
//  - `Afinar` repite con la compensación puesta: para cuando cambia menos de 0,3 dB, a las 4 vueltas, o si empeora, y se queda con la mejor.
// Repetir quita ruido y comprueba que lo aplicado es lo que suena. NO quita el error del micro.
// INVARIANTE: aquí no se graba nada en disco; el sonido del micro se analiza y se pierde.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Ecualizador
{
    public interface ILaboratorio
    {
        double Muestreo { get; }
        // Suena por un canal (0 izquierdo, 1 derecho, `LosDos`) y devuelve lo que oyó cada entrada, `cola` segundos más.
        double[][] Sonar(double[] senal, int canal, double cola);
        void Poner(Banda[] firma); // el filtro queda solo con esto
    }

    public sealed class NoSePuedeMedir : Exception { public NoSePuedeMedir(string motivo) : base(motivo) { } }

    public sealed class Calibracion
    {
        public const int Puntos = 5, VueltasMaximas = 4;
        public const double NivelMinimo = -48, NivelMaximo = -12, Bastante = 0.3;
        private const double Largo = 5, Corto = 1.5, Satura = 0.89, ClaridadBuena = 40, ClaridadMinima = 20, SeNota = 3, SeCorta = 10;
        private readonly ILaboratorio lab;
        private readonly TallerDeFirmas taller;
        private readonly Firma meta;
        private readonly Parlante parlante;
        private readonly Barrido barrido;
        private readonly List<double[]> medidoAhora = new List<double[]>();
        private Banda[] puestas = new Banda[0];
        private int entrada;
        private double nivel, oidoAlPreparar;

        public event Action<string> Paso = delegate { };
        public int Hechos { get; private set; }         // puntos de esta vuelta
        public int Vuelta { get; private set; }         // 0: sin compensar; después, con ella puesta
        public int Afinados { get; private set; }
        public Firma Firma { get; private set; }        // null hasta acabar la primera vuelta
        public double[] Antes { get; private set; }     // sobre Firma.Hz, comparables con Meta
        public double[] Despues { get; private set; }
        public double[] Meta { get; private set; }
        public double Nivel { get { return nivel; } }
        public int Entrada { get { return entrada + 1; } } // como está escrito en la tarjeta: 1, 2…
        public double EntreCanales { get; private set; } // cuánto se diferencian izquierdo y derecho, de media
        public double Descuadre { get; private set; }    // lo medido con la compensación, frente a lo que tenía que salir

        // Con «Sin firma» no hay nada hacia donde compensar: se afina hacia el sonido neutro.
        public Calibracion(ILaboratorio lab, TallerDeFirmas taller, Firma meta, double[] curvaDelMicro)
        {
            this.lab = lab; this.taller = taller; this.meta = meta.SinCompensacion ? Firma.Neutra : meta;
            parlante = new Parlante(curvaDelMicro);
            barrido = new Barrido(lab.Muestreo, Largo);
            Meta = Parlante.Alisar(Firma.Centrar(this.meta.Color(taller)));
        }

        // Busca el volumen y la entrada del micro.
        public void Preparar()
        {
            lab.Poner(puestas = new Banda[0]);
            var prueba = new Barrido(lab.Muestreo, Corto);
            double[] fondo = null, fuerte = null, claridad = null;
            for (nivel = NivelMinimo; nivel <= NivelMaximo; nivel += 6)
            {
                Paso("Buscando el volumen: " + nivel.ToString("0") + " dB");
                double[][] oido = Oir(prueba, 0);
                fuerte = oido.Select(EnDb).ToArray(); fondo = fondo ?? fuerte;
                claridad = oido.Select(o => Claridad(prueba.Analizar(o))).ToArray();
                entrada = Array.IndexOf(claridad, claridad.Max()); oidoAlPreparar = fuerte[entrada];
                Registro.Anotar("BUSCA", "a " + nivel + " dB, claridad por entrada " + string.Join(" / ", claridad.Select(Registro.N)));
                // Muy saturado el barrido ni se reconoce, y entonces no se sabe en qué entrada está el micro: basta con que lo haga alguna.
                if ((claridad[entrada] < ClaridadMinima ? oido : new[] { oido[entrada] }).Any(o => o.Max(x => Math.Abs(x)) > Satura)) throw new NoSePuedeMedir(Saturado);
                if (claridad[entrada] >= ClaridadBuena || (nivel >= NivelMaximo && claridad[entrada] >= ClaridadMinima)) return;
            }
            // Del barrido más flojo al más fuerte hay 36 dB: si a una entrada le llega el parlante, su nivel sube.
            int masSube = Enumerable.Range(0, fuerte.Length).OrderByDescending(i => fuerte[i] - fondo[i]).First();
            if (fuerte[masSube] - fondo[masSube] < SeNota)
                throw new NoSePuedeMedir("El micrófono no manda nada: con el barrido sonando fuerte, " + (fuerte.Length > 1 ? "ninguna entrada se mueve" : "la entrada no se mueve") + ". Mira que esté encendido (algunos SM58 llevan interruptor), el cable y la ganancia de su entrada.");
            entrada = masSube;
            throw new NoSePuedeMedir("La entrada " + Entrada + " oye el parlante, pero muy flojo: " + Math.Max(0, claridad[entrada]).ToString("0") + " dB sobre el ruido y hacen falta " + ClaridadMinima + ". Sube la ganancia de esa entrada o el volumen de los parlantes.");
        }

        private const string Saturado = "La entrada satura. Baja un poco la ganancia del micrófono en la Scarlett y vuelve a intentarlo.";
        private static double EnDb(double[] o) { return 10 * Math.Log10(o.Average(x => x * x) + 1e-15); }
        private static double Claridad(Lectura l)
        {
            if (l == null) return 0;
            double[] v = l.SobreRuido.Where((x, i) => Firma.Hz[i] >= 200 && Firma.Hz[i] <= 6000).OrderBy(x => x).ToArray();
            return v[v.Length / 4];
        }

        private double[][] Oir(Barrido b, int canal)
        {
            double g = Math.Pow(10, nivel / 20);
            return lab.Sonar(b.Senal.Select(x => x * g).ToArray(), canal, Barrido.Cola);
        }

        // Un sitio del micro, los dos parlantes. Al completar los puntos de la vuelta calcula la firma.
        public void MedirPunto()
        {
            Lectura[] oido = Medir();
            if (Hechos == 0) medidoAhora.Clear();
            double[] puesta = Curva(puestas);
            for (int canal = 0; canal < 2; canal++) { parlante.Anadir(Hechos, canal, oido[canal], puesta); medidoAhora.Add(parlante.Limpiar(oido[canal].Db)); }
            if (Hechos + 1 == Puntos)
            {
                double[] media = Parlante.MediaDe(medidoAhora);
                Calcular();
                if (Vuelta == 0) Antes = media;
                // En la primera vuelta el después se calcula, y `Afinar` comprueba que lo que suena es eso. En las siguientes se mide.
                Despues = Vuelta == 0 ? Firma.Centrar(Antes.Zip(Curva(puestas), (a, c) => a + c).ToArray()) : media;
            }
            Hechos++;
        }

        // Otra pasada por todos los puntos con la compensación puesta: el «después» de verdad.
        public void OtraVuelta() { Vuelta++; Hechos = 0; }

        // Sin mover el micro: mide con la compensación puesta, corrige y repite.
        public void Afinar()
        {
            double menor = double.MaxValue;
            Afinados = 0;
            for (int v = 1; v <= VueltasMaximas; v++)
            {
                Paso("Afinando, vuelta " + v);
                double[] curva = Curva(puestas), antes = parlante.En(Puntos - 1);
                Lectura[] oido = Medir();
                for (int canal = 0; canal < 2; canal++) parlante.Anadir(Puntos - 1, canal, oido[canal], curva);
                // Quitando la compensación tiene que quedar el mismo parlante que se midió en este mismo sitio.
                double[] ahora = parlante.En(Puntos - 1, 2);
                double error = MediaEn(k => Math.Abs(ahora[k] - antes[k]));
                if (v == 1) Descuadre = error;
                if (error > menor + Bastante) { parlante.Olvidar(2); break; }
                menor = Math.Min(menor, error);
                Afinados = v;
                Calcular();
                double[] nueva = Curva(puestas);
                if (Enumerable.Range(0, Firma.Muestras).Where(k => Firma.Util.Fuera(Firma.Hz[k]) == 0).Max(k => Math.Abs(nueva[k] - curva[k])) < Bastante) break;
            }
            if (Vuelta == 0) Despues = Firma.Centrar(Antes.Zip(Curva(puestas), (a, c) => a + c).ToArray());
        }

        private Lectura[] Medir()
        {
            return new[] { "izquierdo", "derecho" }.Select((cual, canal) =>
            {
                Paso("Suena el " + cual);
                double[] oido = Oir(barrido, canal)[entrada];
                if (oido.Max(x => Math.Abs(x)) > Satura) throw new NoSePuedeMedir(Saturado);
                Lectura l = barrido.Analizar(oido); double baja = oidoAlPreparar - EnDb(oido);
                Registro.Anotar("MIDE", "punto " + (Hechos + 1) + ", vuelta " + Vuelta + ", " + cual + ": claridad " + Registro.N(Claridad(l)) + " en la entrada " + Entrada + ", nivel " + Registro.N(-baja) + " dB respecto a cuando se encontró");
                // Si llega mucho menos que hace un momento con el mismo barrido, no es la sala: el micro ha dejado de mandar.
                if (Claridad(l) < ClaridadMinima && baja > SeCorta) throw new NoSePuedeMedir("El micrófono se ha cortado: por la entrada " + Entrada + " llega " + baja.ToString("0") + " dB menos que al empezar. Mira el cable en los dos extremos y el interruptor, sin tocar la ganancia, y repite este punto. Con «Ajustar micro» ves en vivo si vuelve.");
                if (Claridad(l) < ClaridadMinima) throw new NoSePuedeMedir("El " + cual + " no se oye bien: " + (l == null ? "el micrófono no reconoce el barrido" : "queda solo " + Claridad(l).ToString("0") + " dB por encima del ruido y hacen falta " + ClaridadMinima) + ". Sube el volumen de los parlantes o la ganancia del micrófono, quita el ruido y repite este punto.");
                return l;
            }).ToArray();
        }

        private void Calcular()
        {
            string pega;
            Rango util = parlante.Util(out pega);
            if (util == null) throw new NoSePuedeMedir(pega);
            Registro.Anotar("CALCULA", "zona útil de " + Registro.N(util.Desde) + " a " + Registro.N(util.Hasta) + " Hz");
            Firma = new Firma("Medido", parlante.Color(util), false, util);
            lab.Poner(puestas = meta.Bandas(Firma, taller)); // lo mismo que sonará al guardarla
            double[] i = parlante.Media(0), d = parlante.Media(1);
            EntreCanales = MediaEn(k => Math.Abs(i[k] - d[k]));
        }

        private double[] Curva(Banda[] b) { return b.Length == 0 ? new double[Firma.Muestras] : taller.Curva(b, Firma.Hz); }
        private double MediaEn(Func<int, double> que) { return Enumerable.Range(0, Firma.Muestras).Where(k => Firma.Util.Fuera(Firma.Hz[k]) == 0).Average(que); }
    }
}
