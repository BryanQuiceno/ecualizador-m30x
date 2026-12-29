// =======================================
// ventana — PRUEBAS de dominio, sesión y almacén contra el filtro real (carpeta .tmp, nada instalado)
// =======================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Ecualizador
{
    static class Pruebas
    {
        static int fallos, hechas;
        static void Comprobar(bool bien, string regla) { hechas++; if (!bien) fallos++; Console.WriteLine((bien ? "  ok   " : "FALLO  ") + regla); }

        sealed class AlmacenRoto : IAlmacen
        {
            public Guardado LeerAjuste() { return null; }
            public List<Firma> LeerFirmas() { return new List<Firma>(); }
            public void GuardarFirmas(IEnumerable<Firma> f) { }
            public void GuardarAjuste(string t) { throw new IOException("disco lleno"); }
            public void Apartar() { }
            public void Devolver() { }
            public bool CambiarDeSalida(string id) { return false; }
        }

        static int Main(string[] arg)
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("es-ES"); // coma decimal: el caso que rompería el fichero
            string carpeta = Path.Combine(arg[0], DateTime.Now.Ticks.ToString());
            Comprobar(MotorNativo.Cargar(), "carga el filtro para calcular");

            Func<string, Ajuste> leer = t => MotorNativo.Leer(Encoding.UTF8.GetBytes(t));

            var a = new Ajuste(true, Enumerable.Range(0, 7).Select(i => new Banda((Forma)i, 100.5 * (i + 1), 0.71 + i, i - 3.5, 24, i != 2)));
            Ajuste vuelta = leer(a.EnTexto("perfil=Señal ñ\n", -1.5, 3));
            Comprobar(vuelta != null && vuelta.Activo && vuelta.EnTexto() == a.EnTexto(), "el filtro entiende las siete formas que escribe la ventana, con Windows en español");
            var loca = new Banda(Forma.Campana, 9e9, double.NaN, -99, 31);
            Comprobar(loca.Hz == 20000 && loca.Q == 1 && loca.Db == -18 && loca.Pendiente == 36, "acota frecuencia, Q, ganancia y pendiente");
            Comprobar(leer(new Ajuste(true, Enumerable.Repeat(new Banda(Forma.EstanteAgudo, 12345.6, 12.34, -12.3, 48), 24), Enumerable.Repeat(new Banda(Forma.EstanteAgudo, 12345.6, 12.34, -12.3, 48), 16)).EnTexto("perfil=" + new string('ñ', 28) + "\n", -12.34, 23)) != null, "24 bandas y 16 de firma caben en el fichero");
            double m, s1; var db = new double[3]; var hz = new[] { 100.0, 1000, 5000 };
            MotorNativo.Curva(new Ajuste(true, new[] { new Banda(Forma.Campana, 1000, 2, 6), new Banda(Forma.Campana, 5000, 2, -3) }), -1, hz, db, out m, out s1);
            Comprobar(Math.Abs(db[1] - 6) < 0.1 && Math.Abs(db[2] + 3) < 0.1 && m < -5.9 && m > -6.1, "la curva dibujada sale del filtro");

            var taller = MotorNativo.Taller(File.ReadAllText(arg[1]));
            var s = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            string ajuste = Path.Combine(carpeta, "ajuste.txt");
            Comprobar(s.Ajuste.Activo && s.Firma.Nombre == "Bose QC Ultra" && s.Bandas.Length == 5 && s.Ajuste.Firma.Length == 0 && s.CompensacionALaVista.Length > 0 && !s.PuedeDeshacer, "la primera vez arranca con los cinco puntos de Bose QC Ultra, que ya llevan dentro la compensación de los M30x");
            var cinco = Firma.Fabrica[0].Bandas(Firma.M30x, taller);
            s.GuardarComoFirma("Cinco");
            s = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Banda primera = s.Bandas[0];
            for (int i = 1; i <= 20; i++) s.CambiarBanda(0, primera.ConPunto(80 + i, 5), "arrastre1");
            s.CambiarBanda(0, s.Bandas[0].ConQ(2), "arrastre2");
            s.Deshacer(); bool medio = s.Bandas[0].Hz == 100; s.Deshacer();
            Comprobar(medio && !s.Modificado && !s.PuedeDeshacer, "cada arrastre se deshace de una vez");
            s.Rehacer(); s.Rehacer();
            Comprobar(s.Bandas[0].Q == 2 && !s.PuedeRehacer, "rehacer devuelve lo deshecho");
            int nueva = s.AnadirBanda(new Banda(Forma.Muesca, 3000, 8, 0)); s.Solo = nueva;
            Comprobar(nueva == 5 && File.ReadAllText(ajuste).Contains("solo=5"), "añade una banda y la deja sola");
            s.QuitarBanda(nueva);
            Comprobar(s.Bandas.Length == 5 && File.ReadAllText(ajuste).Contains("solo=-1"), "quitarla apaga el solo");
            while (s.AnadirBanda(new Banda(Forma.Campana, 500, 1, 0)) >= 0) { }
            Comprobar(s.Bandas.Length == 24, "no pasa de 24 bandas");

            s.ElegirFirma(Firma.Fabrica[2]); s.CopiarAlOtro(); s.ElegirLado(true); s.ElegirFirma(Firma.Ninguna);
            bool distintos = !s.LadosIguales && s.Bandas.Length == 0; s.ElegirLado(false);
            Comprobar(distintos && s.Firma.Nombre == "Bose Bass+" && s.Bandas.Length == 5, "A y B guardan cada uno su firma");
            s.Igualar = true;
            double enA = MotorNativo.Sonoridad(s.Ajuste) + s.Atenuacion; s.ElegirLado(true); double enB = MotorNativo.Sonoridad(s.Ajuste) + s.Atenuacion;
            s.Encender(false); double apagado = s.Atenuacion;
            Comprobar(Math.Abs(enA - enB) < 0.01 && Math.Abs(apagado - enA) < 0.01 && enA < -1, "igualar: A, B y apagado suenan igual de fuerte (" + enA.ToString("0.0") + " dB)");
            s.Encender(true); s.Cerrar();
            Comprobar(File.ReadAllText(ajuste).Contains("atenuacion=0.00"), "al salir no se queda el volumen igualado");
            s.ElegirLado(false);
            bool podia = s.PuedeDeshacer; s.Volumen = 7.64; string conVolumen = File.ReadAllText(ajuste);
            Comprobar(conVolumen.Contains("volumen=7.6\n") && MotorNativo.Leer(File.ReadAllBytes(ajuste)) != null && new AlmacenEnDisco(Path.GetDirectoryName(ajuste)).LeerAjuste().Volumen == 7.6 && s.PuedeDeshacer == podia, "el volumen se guarda con el ajuste y el filtro lo acepta");
            s.Igualar = true; s.Encender(false); double off = s.Nivel; s.Encender(true); double on = MotorNativo.Sonoridad(s.Ajuste) + s.Nivel;
            Comprobar(Math.Abs(off - on) < 0.01 && off <= 0, "igualar cuenta también con el volumen"); s.Igualar = false;
            s.Volumen = 99; Comprobar(s.Volumen == SesionDeAjuste.VolumenMaximo, "el volumen tiene tope"); s.Volumen = 0;
            Comprobar(!File.ReadAllText(ajuste).Contains("volumen="), "a 0 suena como siempre");

            Comprobar(s.GuardarComoFirma("bose qc ultra") != null && s.GuardarComoFirma(" ") != null && s.GuardarComoFirma("a=b") != null, "no deja pisar uno de fábrica ni nombres inválidos");
            s.AnadirBanda(new Banda(Forma.CorteGrave, 25, 0.71, 0, 24));
            Comprobar(s.Modificado && s.GuardarComoFirma("Mi música") == null && !s.Modificado && s.Firma.Nombre == "Mi música", "guarda la firma retocada con otro nombre");
            s.Encender(false);
            var otra = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(!otra.Ajuste.Activo && otra.Bandas.Length == 6 && otra.Bandas[5].Pendiente == 24 && otra.Firma.Nombre == "Mi música" && !otra.Modificado && otra.Ajuste.Firma.Length == 0, "al reabrir recuerda la firma, sus puntos y apagado, sin compensar los M30x dos veces");
            otra.QuitarBanda(1); otra.VolverALaFirma();
            Comprobar(!otra.Modificado && !otra.Ajuste.Activo, "volver a la firma no enciende el filtro");
            otra.EscucharPor(Firma.SinCompensar); otra.EscucharPor(Firma.M30x);
            Comprobar(!otra.Modificado && otra.Bandas.Length == 6, "pasar por otro aparato y volver deja la firma guardada igual");
            otra.QuitarFirma(Firma.Fabrica[0]); otra.QuitarFirma(otra.Firma);
            Comprobar(otra.Firmas.Count() == Firma.Fabrica.Length + 1 && otra.Firma == Firma.Ninguna, "quita las propias y nunca las de fábrica");
            otra.Encender(false);
            otra.Aplazar = true; string antes = File.ReadAllText(ajuste); otra.AnadirBanda(new Banda(Forma.Campana, 700, 1, 3));
            bool espera = File.ReadAllText(ajuste) == antes; otra.GuardarPendiente();
            Comprobar(espera && File.ReadAllText(ajuste).Contains(";700.0;".Substring(1)), "al arrastrar guarda a ritmo, y no pierde lo último");

            File.WriteAllText(ajuste, "activo=1\ngraves=");
            var rota = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(rota.Firma == Firma.Fabrica[0], "abre aunque el ajuste esté dañado");
            Func<string, SesionDeAjuste> abre = t => { File.WriteAllText(ajuste, t); return new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller); };
            string cincoTxt = string.Concat(cinco.Select(b => "firma=" + b.EnTexto() + "\n"));
            var vieja = abre("perfil=Bose QC Ultra\nactivo=1\ngraves=4.5\ncuerpo=2.5\nvoces=-2.0\ndetalle=6.0\nbrillo=-4.0\n");
            Comprobar(vieja.Firma.Nombre == "Bose QC Ultra" && Ajuste.Iguales(vieja.Bandas, cinco) && vieja.Ajuste.Firma.Length == 0, "el primer ajuste del usuario se abre como Bose QC Ultra, con los mismos números");
            vieja = abre("version=3\nperfil=Plano\nnombre-firma=Bose QC Ultra\naparato=ATH-M30x\nactivo=1\natenuacion=0.00\nsolo=-1\nbandas=0\nfirmas=5\n" + cincoTxt);
            Comprobar(vieja.Firma.Nombre == "Bose QC Ultra" && Ajuste.Iguales(vieja.Bandas, cinco) && vieja.Ajuste.Firma.Length == 0 && !vieja.Modificado, "el ajuste que tiene puesto hoy suena igual, ahora con los puntos a la vista");
            vieja = abre("version=3\nperfil=x\nnombre-firma=Bose QC Ultra\naparato=ATH-M30x\nactivo=1\natenuacion=0.00\nsolo=-1\nbandas=1\nbanda=campana;500.0;1.00;3.0;12;1\nfirmas=5\n" + cincoTxt);
            Comprobar(vieja.Bandas.Length == 6 && vieja.Modificado, "y si había ecualización aparte, sus bandas pasan a ser puntos");
            vieja = abre("version=2\nperfil=Bose QC Ultra\nactivo=1\natenuacion=0\nsolo=-1\nbandas=1\nbanda=campana;500.0;1.00;3.0;12;1\n");
            Comprobar(vieja.Firma == Firma.Ninguna && vieja.Bandas.Length == 1, "un ajuste viejo retocado suena igual");
            var fallida = new SesionDeAjuste(new AlmacenRoto(), MotorNativo.Sonoridad, taller); fallida.Encender(false);
            Comprobar(fallida.Problema != null, "si no puede guardar, lo dice");

            // ---- firmas ----
            Func<double[], double[], double> media = (x, y) => Math.Sqrt(Firma.Hz.Select((f, i) => new { f, d = x[i] - y[i] }).Where(p => p.f > 30 && p.f < 10000).Average(p => p.d * p.d));
            var nula = new double[Firma.Muestras]; string pega;
            Comprobar(media(taller.Curva(new Firma("yo", taller.ColorM30x).Bandas(Firma.M30x, taller), Firma.Hz), nula) < 0.3, "la firma de unos M30x, oída en unos M30x, no cambia nada (" + media(taller.Curva(new Firma("yo", taller.ColorM30x).Bandas(Firma.M30x, taller), Firma.Hz), nula).ToString("0.00") + " dB)");
            Firma bose = Firma.Fabrica[0]; double[] enParlantes = Firma.Centrar(taller.Curva(bose.Bandas(Firma.SinCompensar, taller), Firma.Hz));
            double error = media(enParlantes, Firma.Suavizar(Firma.Centrar(taller.ColorBose)));
            Comprobar(error < 0.5, "por parlantes, la firma Bose es la medida en el propio Bose (error " + error.ToString("0.0") + " dB)");
            double[] masGraves = taller.Curva(Firma.Fabrica[2].Bandas(Firma.SinCompensar, taller), Firma.Hz);
            Comprobar(masGraves[10] - masGraves[60] > enParlantes[10] - enParlantes[60] + 2, "y Bose Bass+ lleva más graves que ella");
            Comprobar(Firma.Neutra.Bandas(Firma.SinCompensar, taller).Length == 0, "la neutra por parlantes no toca nada");
            string csv = "frequency,raw,target,error\n" + string.Concat(Firma.Hz.Select((f, i) => string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00},{2:0.00},{3:0.00}\n", f, taller.ColorM30x[i] + 7, 7, taller.ColorM30x[i])));
            double[] leida = LectorDeFirmas.Leer(csv, taller.Curva, out pega), sinError = LectorDeFirmas.Leer(csv.Replace("error", "otra"), taller.Curva, out pega);
            Comprobar(media(leida, taller.ColorM30x) < 0.02 && media(sinError, taller.ColorM30x) < 0.02, "lee una medición de AutoEq, con error o con objetivo");
            string[] extra = Directory.GetFiles("firmas", "*.csv");
            Comprobar(extra.Length >= 4 && extra.All(f => LectorDeFirmas.Leer(File.ReadAllText(f), taller.Curva, out pega) != null), "se pueden añadir todas las firmas de la carpeta firmas");
            Comprobar(LectorDeFirmas.Leer("frequency,raw\n20,1\n", taller.Curva, out pega) == null && pega.Contains("objetivo") && LectorDeFirmas.Leer("hola\nadios", taller.Curva, out pega) == null && LectorDeFirmas.Leer("", taller.Curva, out pega) == null, "rechaza una medición sin objetivo y dice qué usar");
            double[] desdeEq = LectorDeFirmas.Leer("Filter 1: ON PK Fc 1000 Hz Gain -6 dB Q 1", taller.Curva, out pega);
            Comprobar(Math.Abs(desdeEq.Max() - 6) < 0.1, "de un ParametricEQ sale la firma del auricular, no su corrección");
            Comprobar(LectorDeFirmas.NombreDesde(@"C:\x\Sony WH-1000XM4 ParametricEQ.txt") == "Sony WH-1000XM4", "toma el nombre del fichero");
            s = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(s.AnadirFirma("bose qc ultra", leida, false) != null && s.AnadirFirma("ath-m30x", leida, true) != null && s.AnadirFirma("Sony", desdeEq, false) == null && s.Firma.Nombre == "Sony" && s.Bandas.Length > 0 && Ajuste.Iguales(s.Ajuste.Firma, s.CompensacionALaVista) && s.Ajuste.Firma.Length > 0, "añade una firma: sus puntos se tocan y la compensación de los M30x va aparte");
            s.EscucharPor(Firma.SinCompensar);
            otra = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(otra.Firma.Nombre == "Sony" && otra.Aparato == Firma.SinCompensar && Ajuste.Iguales(otra.Bandas, s.Bandas) && s.Bandas.Length > 0 && s.Ajuste.Firma.Length == 0, "al reabrir recuerda la firma propia y por dónde se escucha");
            // Escuchar por otro aparato: lo que suena menos lo que ya pone él tiene que dar la meta.
            double[] caja = Firma.Hz.Select(f => 5 * Math.Sin(Math.Log(f / 20, 2) * 0.9)).ToArray();
            Comprobar(otra.AnadirFirma("Caja", caja, true) == null && otra.Aparato.Nombre == "Caja" && otra.Firma.Nombre == "Sony" && Ajuste.Iguales(otra.Bandas, s.Bandas) && otra.Ajuste.Firma.Length > 0, "añade un parlante como aparato: aparece su compensación y los puntos no se mueven");
            otra.ElegirFirma(Firma.Fabrica[0]);
            double[] llega = Firma.Centrar(taller.Curva(otra.Bandas.Concat(otra.Ajuste.Firma).ToArray(), Firma.Hz).Zip(caja, (x, y) => x + y).ToArray()); error = media(Firma.Suavizar(llega), Firma.Suavizar(Firma.Centrar(taller.ColorBose)));
            Comprobar(error < 0.7, "por ese parlante, compensado, llega el sonido Bose (error " + error.ToString("0.0") + " dB)");
            otra.CambiarBanda(0, otra.Bandas[0].ConPunto(otra.Bandas[0].Hz, otra.Bandas[0].Db + 3)); Banda[] tocada = otra.Bandas, compensa = otra.Ajuste.Firma;
            Comprobar(otra.Modificado && otra.GuardarComoFirma("Mi Bose") == null && Ajuste.Iguales(otra.Bandas, tocada) && Ajuste.Iguales(otra.Ajuste.Firma, compensa), "retocar y guardar la firma no cambia la compensación ni lo que suena");
            otra.EscucharPor(Firma.SinCompensar);
            Comprobar(Ajuste.Iguales(otra.Bandas, tocada) && otra.Ajuste.Firma.Length == 0, "y vale para cualquier aparato");
            otra.EscucharPor(otra.Aparatos.First(f => f.Nombre == "Caja")); otra.QuitarFirma(otra.Firma);
            otra.ElegirFirma(otra.Firmas.First(f => f.Nombre == "Caja"));
            Comprobar(otra.Bandas.Length == 0 && otra.Ajuste.Firma.Length == 0, "que un aparato suene como él mismo no cambia nada");
            Comprobar(new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller).Aparato.Nombre == "Caja", "al reabrir recuerda el aparato");
            Comprobar(otra.Aparatos.All(f => f.EsMedida || f.DeFabrica), "solo lo medido o conocido se ofrece como aparato");
            otra.AnadirFirma("caja", caja.Select(x => -x).ToArray(), true);
            Comprobar(otra.Ajuste.Firma.Length == 0 && otra.Aparatos.Count(f => Firma.Mismo(f.Nombre, "caja")) == 1, "volver a medirlo lo actualiza en las dos listas");
            otra.QuitarFirma(otra.Aparato); Comprobar(otra.Aparato == Firma.SinCompensar && otra.Firma == Firma.Ninguna, "quitarlo deja de compensar");
            // Un parlante medido con el micro solo se elige como aparato, y su única medición sirve para todas las firmas.
            otra.AnadirFirma("Cuarto", caja, true, new Rango(100, 15000));
            Comprobar(otra.Aparato.Nombre == "Cuarto" && !otra.Firmas.Contains(otra.Aparato), "un parlante medido no aparece en «Que suene como»");
            foreach (Firma f in otra.Firmas.Where(x => !x.SinCompensacion).ToArray())
            {
                otra.ElegirFirma(f); double[] sale = Firma.Centrar(taller.Curva(otra.Bandas.Concat(otra.Ajuste.Firma).ToArray(), Firma.Hz).Zip(caja, (x, y) => x + y).ToArray()), quiere = Firma.Centrar(Firma.Suavizar(f.Color(taller)));
                error = Firma.Hz.Select((h, i) => new { h, i }).Where(x => x.h >= 140 && x.h <= 11000).Average(x => Math.Abs(sale[x.i] - quiere[x.i]));
                Comprobar(error < 1, "con la misma medición, «" + f.Nombre + "» llega como debe (error " + error.ToString("0.0") + " dB)");
            }
            otra.GuardarPendiente(); File.WriteAllText(ajuste, new Ajuste(true, new Banda[0]).EnTexto("nombre-firma=Cuarto\naparato=Cuarto\n"));
            var curada = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller);
            Comprobar(curada.Firma == Firma.Neutra && curada.Aparato.Nombre == "Cuarto" && curada.Ajuste.Firma.Length > 0, "si estaba elegido como firma, se abre con su compensación sola");
            otra.QuitarFirma(otra.Aparato);
            // Midiendo un parlante: el filtro lleva solo lo de la medición y al acabar vuelve lo del usuario.
            otra.ElegirFirma(Firma.Fabrica[0]); string dejado = File.ReadAllText(ajuste);
            otra.EmpezarMedida(); otra.SonarMedida(new[] { new Banda(Forma.Campana, 500, 1, -3) }); otra.Encender(true); otra.GuardarPendiente();
            Guardado midiendo = new Guardado { Ajuste = MotorNativo.Leer(File.ReadAllBytes(ajuste)) };
            Comprobar(midiendo.Ajuste.Bandas.Length == 1 && midiendo.Ajuste.Firma.Length == 0, "al medir, el filtro lleva solo lo de la medición aunque se toque la ventana");
            otra.SonarMedida(Enumerable.Repeat(new Banda(Forma.Campana, 500, 1, -1), 36).ToArray()); Ajuste muchas = MotorNativo.Leer(File.ReadAllBytes(ajuste));
            Comprobar(muchas != null && muchas.Bandas.Length + muchas.Firma.Length == 36, "y caben una firma de 24 puntos con su compensación");
            string cortada = carpeta + "-cortada"; Directory.CreateDirectory(cortada); foreach (string f in Directory.GetFiles(carpeta)) File.Copy(f, Path.Combine(cortada, Path.GetFileName(f)));
            otra.AcabarMedida(); Comprobar(File.ReadAllText(ajuste) == dejado && !File.Exists(Path.Combine(carpeta, "ajuste-apartado.txt")), "al acabar vuelve exactamente lo que había");
            new SesionDeAjuste(new AlmacenEnDisco(cortada), MotorNativo.Sonoridad, taller); Comprobar(File.ReadAllText(Path.Combine(cortada, "ajuste.txt")) == dejado, "si el programa se corta midiendo, al abrirlo vuelve lo que había");
            otra.EscucharPor(Firma.M30x); otra.ElegirFirma(Firma.Fabrica[0]);
            Comprobar(Ajuste.Iguales(otra.Bandas, cinco) && otra.Ajuste.Firma.Length == 0, "de vuelta en los M30x, Bose suena con los números de siempre");
            otra.ElegirFirma(otra.Firmas.First(f => f.Nombre == "Sony"));
            otra.QuitarFirma(otra.Firma);
            Comprobar(otra.Firma == Firma.Ninguna && !File.ReadAllText(Path.Combine(carpeta, "firmas.txt")).Contains("Sony"), "quita una firma propia");
            File.WriteAllText(Path.Combine(carpeta, "firmas.txt"), "rota\nMala=1;2\n" + new Firma("Buena", leida).EnLinea() + "\n" + new Firma("Puntos", cinco, Firma.Base.M30x).EnLinea() + "\nMal=@m30x|campana;x\n");
            List<Firma> leidas = new AlmacenEnDisco(carpeta).LeerFirmas();
            Comprobar(leidas.Count == 2 && leidas[1].LlevaDentro(Firma.M30x) && Ajuste.Iguales(leidas[1].Puntos(Firma.M30x, taller), cinco), "una firma dañada no impide abrir las demás");

            // ---- cada salida con su ajuste ----
            const string Mag = "{636cb3ee-bbdc-4574-a3d9-2b75a0b829a3}"; string suyo = Path.Combine(carpeta, "ajuste-" + Mag + ".txt");
            otra = new SesionDeAjuste(new AlmacenEnDisco(carpeta), MotorNativo.Sonoridad, taller); otra.ElegirFirma(Firma.Fabrica[1]); string auriculares = File.ReadAllText(ajuste);
            otra.CambiarDeSalida(Mag); Comprobar(otra.Firma == Firma.Fabrica[1], "una salida sin ajuste propio comparte el de los auriculares");
            File.WriteAllText(suyo, "version=3\nnombre-firma=Sin firma\naparato=Sin compensar\nactivo=1\natenuacion=0.00\nsolo=-1\nbandas=0\nfirmas=0\n");
            otra.CambiarDeSalida(Mag); Comprobar(otra.Firma == Firma.Ninguna && otra.Aparato == Firma.SinCompensar && !otra.PuedeDeshacer, "al pasar a los parlantes se abre su ajuste");
            otra.ElegirFirma(Firma.Fabrica[2]);
            Comprobar(File.ReadAllText(ajuste) == auriculares && File.ReadAllText(suyo).Contains("Bose Bass+"), "lo que se toca con los parlantes no cambia los auriculares");
            otra.CambiarDeSalida("{65fe76a7-e470-4912-a2c4-dde0d8ac5309}"); Comprobar(otra.Firma == Firma.Fabrica[1] && otra.Aparato == Firma.M30x, "y al volver a los auriculares, todo sigue en su sitio");

            Importado imp = Importador.Leer("Preamp: -6.8 dB\r\nFilter 1: ON LSC Fc 105 Hz Gain 13.4 dB Q 0.70\r\nFilter 2: OFF PK Fc 2062 Hz Gain -4.0 dB Q 1.20\r\nFilter 3: ON HP Fc 30 Hz\r\nFilter 4: ON AP Fc 30 Hz Q 1\r\nInclude: C:\\otro.txt\r\nFilter 5: ON None\r\n");
            Comprobar(imp.Bandas.Count == 3 && imp.Saltadas == 2 && imp.Bandas[0].Db == 13.4 && !imp.Bandas[1].Activa && imp.Bandas[2].Forma == Forma.CorteGrave, "importa AutoEq y dice lo que no entiende");
            double v;
            Comprobar(Textos.Leer("1,2k", out v) && v == 1200 && Textos.Leer("−3.5 dB", out v) && v == -3.5 && Textos.Leer("80 Hz", out v) && v == 80 && !Textos.Leer("hola", out v)
                && Textos.Leer(Textos.Hz(1250), out v) && v == 1250, "lee las cifras como se escriben");

            var an = new Analizador(44100); var tono = new float[44100 * 2];
            for (int i = 0; i < 44100; i++) tono[i * 2] = tono[i * 2 + 1] = (float)(0.5 * Math.Sin(2 * Math.PI * 11025 * i / 44100 + Math.PI / 4));
            an.Anadir(tono, 44100, 2); for (int i = 0; i < 30; i++) an.Calcular(0.03, true);
            int alto = Array.IndexOf(an.Db, an.Db.Max());
            Comprobar(Math.Abs(an.PicoDb + 6.02) < 0.3, "el pico real ve lo que hay entre muestras: " + an.PicoDb.ToString("0.00") + " dB");
            Comprobar(Math.Abs(an.Hz[alto] - 11025) < 500, "el espectro pone un tono en su sitio");
            an = new Analizador(44100); double[] rosa = RuidoRosa.Muestras(new Random(5)); var suma = new double[Analizador.Puntos]; var trozo = new float[2205];
            for (int i = 0, k = 0; i + trozo.Length < rosa.Length; i += trozo.Length, k++) { for (int n = 0; n < trozo.Length; n++) trozo[n] = (float)rosa[i + n]; an.Anadir(trozo, trozo.Length, 1); an.Calcular(1, true); for (int n = 0; n < suma.Length; n++) suma[n] += Math.Pow(10, an.Db[n] / 10); }
            Func<double, double> octava = f => 10 * Math.Log10(Enumerable.Range(0, suma.Length).Where(n => an.Hz[n] > f / 1.42 && an.Hz[n] < f * 1.42).Average(n => suma[n])) + 3.01 * Math.Log(f / 1000, 2);
            double desvio = new[] { 125.0, 250, 500, 2000, 4000, 8000 }.Max(f => Math.Abs(octava(f) - octava(1000)));
            Comprobar(desvio < 1, "el ruido rosa cae 3 dB por octava (desvío " + desvio.ToString("0.0") + " dB)");
            Comprobar(rosa.Max(x => Math.Abs(x)) < 0.2, "y no pega picos");

            Console.WriteLine("\n" + hechas + " comprobaciones, " + fallos + " fallos");
            return fallos == 0 ? 0 : 1;
        }
    }
}
