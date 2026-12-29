// =======================================
// ventana — PRUEBAS DE LA MEDICIÓN en una habitación simulada: aquí se sabe cómo es el parlante y se ve si la medición lo encuentra
// =======================================
// No suena nada ni se abre el micrófono. El parlante distorsiona, la sala tiene resonancias y rebotes distintos en cada punto, y hay ruido.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Ecualizador
{
    sealed class SalaSimulada : ILaboratorio
    {
        public double Ruido = 1e-4, Ganancia = 1, Curvatura = 0.03, HzMinimo = 60, HuecoFijo, HuecoMovil, DiferenciaDerecho, Deriva; // Deriva: el micro va en otra tarjeta, con otro reloj
        public int Punto, Sonidos, EntradaDelMicro = 1; public Action<int> AntesDeSonar = delegate { };
        public double Muestreo { get { return hz; } }
        public double MayorNivel;
        private readonly double hz; private readonly TallerDeFirmas taller; private readonly Random azar = new Random(7);
        private Banda[] puestas = new Banda[0];
        public Banda[] Puestas { get { return puestas; } }
        public SalaSimulada(double hz, TallerDeFirmas taller) { this.hz = hz; this.taller = taller; }
        public Action<Banda[]> AlPoner = delegate { };
        public void Poner(Banda[] b) { puestas = b; AlPoner(b); }

        static double Campana(double f, double centro, double octavas, double db) { double d = Math.Log(f / centro, 2) / octavas; return db * Math.Exp(-d * d); }
        // Lo que habría que encontrar: parlante y resonancias comunes a toda la sala, sin la caída natural.
        public double Verdad(double f) { return Campana(f, 110, 0.35, 8) + Campana(f, 1500, 0.7, -3) + Campana(f, 5000, 0.8, 4) - HuecoFijo * Math.Exp(-Math.Pow(Math.Log(f / 250, 2) / 0.3, 2)) - 12 * Math.Max(0, Math.Log(HzMinimo / f, 2)); }

        public double[][] Sonar(double[] senal, int canal, double cola)
        {
            Sonidos++; AntesDeSonar(Sonidos);
            MayorNivel = Math.Max(MayorNivel, senal.Max(x => Math.Abs(x)));
            int retardo = (int)(0.06 * hz), largo = senal.Length + (int)(cola * hz), n = 1; while (n < largo + hz) n <<= 1;
            double[] re = new double[n], im = new double[n];
            double tope = senal.Max(x => Math.Abs(x)) + 1e-12;
            for (int i = 0; i < senal.Length; i++) { double x = senal[i]; re[i + retardo] = x + Curvatura * x * x / tope; }
            Analizador.Transformar(re, im);
            double[] filtro = puestas.Length == 0 ? new double[Firma.Muestras] : taller.Curva(puestas, Firma.Hz);
            var r = new Random(100 + Punto * 10 + canal);
            var ecos = Enumerable.Range(0, 14).Select(k => new { t = 0.002 + 0.05 * r.NextDouble() * (k + 1) / 7, g = 0.45 * Math.Pow(0.82, k) * (r.Next(2) * 2 - 1) }).ToArray();
            for (int i = 0; i <= n / 2; i++)
            {
                double f = Math.Max(5, i * hz / n), db = Verdad(f) - Parlante.CaidaPorOctava * Math.Log(f / 1000, 2) + LectorDeFirmas.Interpolar(Firma.Hz, Sm58.Curva, f) + LectorDeFirmas.Interpolar(Firma.Hz, filtro, f)
                    + (canal == 1 ? DiferenciaDerecho * Math.Exp(-Math.Pow(Math.Log(f / 400, 2), 2)) : 0) - (Punto % 2 == 0 ? HuecoMovil * Math.Exp(-Math.Pow(Math.Log(f / 160, 2) / 0.25, 2)) : 0);
                double a = 1, b = 0, g = Math.Pow(10, db / 20) * Ganancia;
                foreach (var e in ecos) { double w = 2 * Math.PI * f * e.t, menos = e.g / Math.Sqrt(1 + f / 3000); a += menos * Math.Cos(w); b -= menos * Math.Sin(w); }
                a *= g; b *= g;
                double x = re[i] * a - im[i] * b, y = re[i] * b + im[i] * a;
                re[i] = x; im[i] = y; if (i > 0 && i < n / 2) { re[n - i] = x; im[n - i] = -y; }
            }
            for (int i = 0; i < n; i++) im[i] = -im[i];
            Analizador.Transformar(re, im);
            var micro = new double[largo]; var vacia = new double[largo];
            for (int i = 0; i < largo; i++) { micro[i] = Math.Max(-1, Math.Min(1, re[i] / n + Ruido * (azar.NextDouble() - azar.NextDouble()) * 2.4)); vacia[i] = Ruido * (azar.NextDouble() - 0.5); }
            if (Deriva != 0) micro = micro.Select((x, i) => { double p = i * (1 + Deriva); int k = (int)p; return k + 1 < largo ? micro[k] + (micro[k + 1] - micro[k]) * (p - k) : 0; }).ToArray();
            return EntradaDelMicro == 1 ? new[] { vacia, micro } : new[] { micro, vacia };
        }
    }

    // Un parlante del que se sabe cuánto ensucia: con un tono de amplitud A saca Cubica·A²/4 de tercer armónico, y se queda sin fuerza en `Tope`.
    sealed class ParlanteForzado : ILaboratorio, IMandoDeVolumen
    {
        public double Cubica, Tope = 1e9, Aguanta = 1e9, Ganancia = 0.5, Ruido = 1e-5, Mayor = -99, Suena = -120; public int Sonidos, CambiaEn = -1; public Action AntesDeSonar = delegate { };
        private readonly Random azar = new Random(3);
        public double Muestreo { get { return 48000; } }
        public double Db { get; set; }
        public double Porcentaje { get { return 100 * Math.Pow(10, Db / 40); } set { Db = 40 * Math.Log10(Math.Max(0.1, value) / 100); } }
        public bool MismaSalida { get { return Sonidos != CambiaEn; } }
        public double Sonando() { return Suena; }
        public void Poner(Banda[] b) { }
        public ParlanteForzado() { Db = -27; }
        public double[][] Sonar(double[] senal, int canal, double cola)
        {
            Sonidos++; Mayor = Math.Max(Mayor, Db); AntesDeSonar();
            var o = new double[senal.Length + (int)(cola * 48000)]; double v = Math.Pow(10, Db / 20), fuerte = senal.Max(x => Math.Abs(x)) * v;
            if (fuerte > Aguanta) v *= Math.Pow(Aguanta / fuerte, 0.7); // un amplificador que se frena para protegerse
            foreach (var eco in new[] { new[] { 0.01, 1 }, new[] { 0.017, 0.4 }, new[] { 0.031, -0.25 } })
                for (int i = 0, d = (int)(eco[0] * 48000); i < senal.Length; i++) 
                {
                    // Por encima de 7,3 kHz el tercer armónico no cabe en 48 kHz: el conversor de verdad lo corta, y aquí rebotaría hacia abajo como un ruido inventado.
                    double x = senal[i] * v; bool cabe = Barrido.HzDesde * Math.Pow(Barrido.HzHasta / Barrido.HzDesde, i / (double)senal.Length) < 7300;
                    o[i + d] += eco[1] * Ganancia * (cabe ? Math.Max(-Tope, Math.Min(Tope, x + Cubica * x * x * x)) : x);
                }
            for (int i = 0; i < o.Length; i++) o[i] = Math.Max(-1, Math.Min(1, o[i] + Ruido * (azar.NextDouble() - azar.NextDouble()) * 2.4));
            return new[] { o };
        }
    }

    static class PruebasDeMedicion
    {
        static int fallos;
        static void Comprobar(bool bien, string regla) { lock (typeof(PruebasDeMedicion)) { if (!bien) fallos++; Console.WriteLine((bien ? "  ok   " : "FALLO  ") + regla); } }
        static string N(double v) { return v.ToString("0.0"); }

        static Calibracion Hacer(SalaSimulada sala, TallerDeFirmas taller, Firma meta, bool afinar = true)
        {
            var c = new Calibracion(sala, taller, meta, Sm58.Curva);
            sala.Punto = 0; c.Preparar();
            for (int p = 0; p < Calibracion.Puntos; p++) { sala.Punto = p; c.MedirPunto(); }
            if (afinar) c.Afinar();
            return c;
        }
        static string Pega(Action a) { try { a(); return null; } catch (NoSePuedeMedir e) { return e.Message; } }
        static double Mayor(Func<double, bool> donde, Func<int, double> que) { return Enumerable.Range(0, Firma.Muestras).Where(i => donde(Firma.Hz[i])).Max(que); }
        static double Media(Func<double, bool> donde, Func<int, double> que) { return Enumerable.Range(0, Firma.Muestras).Where(i => donde(Firma.Hz[i])).Average(que); }

        // Con «--tarjeta»: el barrido a −90 dB por la tarjeta de verdad, leyendo lo que sale de Windows. No se oye ni abre el micrófono.
        // Lo que se mide es el filtro instalado, así que tiene que coincidir con el ajuste que hay puesto.
        static int Tarjeta(TallerDeFirmas taller, string ajuste, string salida)
        {
            Console.WriteLine("         salida: " + Wasapi.SalidaActual().Nombre);
            if (salida != null && Wasapi.SalidaActual().Id != salida) { Console.WriteLine("SIN HACER  Windows está usando otra salida"); return 2; }
            foreach (Aparato a in Laboratorio.Microfonos()) Console.WriteLine("         micro: " + a.Nombre);
            Ajuste puesto = MotorNativo.Leer(File.ReadAllBytes(ajuste));
            var lab = Laboratorio.SinMicro(); MotorNativo.Muestreo = lab.Muestreo;
            double m, s; var debe = new double[Firma.Muestras]; MotorNativo.Curva(puesto, -1, Firma.Hz, debe, out m, out s); debe = Firma.Centrar(debe);
            var b = new Barrido(lab.Muestreo, 3);
            double fondo = lab.Sonar(new double[(int)lab.Muestreo], 0, 0).Max(c => c.Max(x => Math.Abs(x)));
            Console.WriteLine("         sonando ahora: " + (20 * Math.Log10(fondo + 1e-12)).ToString("0") + " dB");
            if (fondo > 1e-6) { Console.WriteLine("SIN HACER  hay otra cosa sonando y taparía el barrido"); return 2; }
            for (int canal = 0; canal < 2; canal++)
            {
                double[][] oido = lab.Sonar(b.Senal.Select(x => x * 3e-5).ToArray(), canal, Barrido.Cola);
                Lectura l = b.Analizar(oido[canal]);
                if (l == null) { Comprobar(false, "no reconoce el barrido en el canal " + canal); continue; }
                double[] es = Firma.Centrar(l.Db); double peor = Mayor(f => f >= 50 && f <= 15000, i => Math.Abs(es[i] - debe[i]));
                Comprobar(peor < 0.2, "tarjeta a " + lab.Muestreo + " Hz, canal " + canal + ": sale lo que dice el ajuste, peor " + peor.ToString("0.00") + " dB");
                Comprobar(oido[1 - canal].Max(x => Math.Abs(x)) < 1e-6 , "y el otro canal calla");
            }
            return fallos == 0 ? 0 : 1; // el 2 es «no se pudo comprobar»
        }

        static int Main(string[] arg)
        {
            MotorNativo.Cargar();
            var taller = MotorNativo.Taller(File.ReadAllText(arg[0]));
            if (arg.Length > 1) return Tarjeta(taller, arg[1], arg.Length > 2 ? arg[2] : null);
            Func<double, bool> util = f => f >= 70 && f <= 13000;

            var b = new Barrido(48000, 2); var seco = new double[(int)(48000 * 4.2)]; Array.Copy(b.Senal, 0, seco, 3000, b.Senal.Length);
            double[] plano = Firma.Centrar(b.Analizar(seco).Db);
            Comprobar(Mayor(f => f >= 45 && f <= 16000, i => Math.Abs(plano[i])) < 0.1, "un cable sin nada sale plano desde 45 Hz: " + Mayor(f => f >= 45 && f <= 16000, i => Math.Abs(plano[i])).ToString("0.00") + " dB");
            Comprobar(b.Analizar(new double[seco.Length]) == null, "sin sonido no inventa una lectura");

            Firma bose = Firma.Fabrica[0];
            // Cada caso tiene su propia sala, así que van a la vez.
            Parallel.Invoke(() =>
            {
            // ---- el caso normal, hacia Bose ----
            var sala = new SalaSimulada(48000, taller);
            Calibracion c = Hacer(sala, taller, bose);
            double[] verdad = Firma.Centrar(Parlante.Alisar(Firma.Hz.Select(sala.Verdad).ToArray())), color = c.Firma.Color(taller);
            double error = Media(util, i => Math.Abs(color[i] - Math.Max(-4, verdad[i])));
            Comprobar(error < 1.2, "encuentra cómo es el parlante a pesar de la sala, la distorsión y el ruido (error medio " + N(error) + " dB)");
            double antes = Media(util, i => Math.Abs(c.Antes[i] - c.Meta[i])), despues = Media(util, i => Math.Abs(c.Despues[i] - c.Meta[i]));
            Comprobar(despues < antes * 0.5, "acerca el parlante a Bose: de " + N(antes) + " a " + N(despues) + " dB de diferencia");
            Comprobar(c.Afinados >= 1 && c.Afinados <= 4 && c.Descuadre < 0.5, "al volver a medir suena lo que tenía que sonar (" + c.Descuadre.ToString("0.00") + " dB) y para solo en la vuelta " + c.Afinados);
            Comprobar(c.Firma.Util.Desde < 62 && c.Firma.Util.Hasta > 13000, "ve hasta dónde llega: de " + N(c.Firma.Util.Desde) + " a " + N(c.Firma.Util.Hasta) + " Hz");
            Comprobar(sala.MayorNivel <= 0.2513, "nunca pasa de −12 dB: " + N(20 * Math.Log10(sala.MayorNivel)));
            double calculado = despues; c.OtraVuelta();
            for (int p = 0; p < Calibracion.Puntos; p++) { sala.Punto = p; c.MedirPunto(); }
            despues = Media(util, i => Math.Abs(c.Despues[i] - c.Meta[i]));
            Comprobar(Math.Abs(despues - calculado) < 0.4, "otra vuelta por los puntos lo confirma midiendo: " + N(despues) + " dB");

            // ---- lo que no se debe hacer ----
            }, () =>
            {
            var chico = new SalaSimulada(48000, taller) { HzMinimo = 150 };
            Calibracion c = Hacer(chico, taller, Firma.Fabrica[2], false);
            double[] puesta = taller.Curva(chico.Puestas, Firma.Hz);
            Comprobar(c.Firma.Util.Desde > 70 && c.Firma.Util.Desde < 130, "un parlante pequeño: útil desde " + N(c.Firma.Util.Desde) + " Hz");
            Comprobar(Mayor(f => f < c.Firma.Util.Desde, i => puesta[i]) <= 1, "aunque se pida Bose Bass+, no sube los graves que no puede dar: " + N(Mayor(f => f < c.Firma.Util.Desde, i => puesta[i])) + " dB");
            }, () =>
            {
            Calibracion c = Hacer(new SalaSimulada(48000, taller) { HuecoFijo = 14 }, taller, Firma.Neutra, false);
            Comprobar(c.Firma.Color(taller).Min() >= -Parlante.SubidaMaxima - 1.5, "un hueco de 14 dB no se rellena entero: pide " + N(-c.Firma.Color(taller).Min()) + " dB");
            }, () =>
            {
            Calibracion c = Hacer(new SalaSimulada(48000, taller) { HuecoMovil = 18 }, taller, Firma.Neutra, false);
            double movil = c.Firma.Color(taller)[Enumerable.Range(0, Firma.Muestras).OrderBy(i => Math.Abs(Firma.Hz[i] - 160)).First()];
            Comprobar(movil > -2.5, "un hueco que cambia al mover el micro casi no se toca: " + N(movil) + " dB");

            // Parlantes por el monitor y micro por la Scarlett: 200 partes por millón es peor que lo que dan dos tarjetas corrientes.
            }, () =>
            {
            double[] uno = Hacer(new SalaSimulada(48000, taller), taller, bose, false).Firma.Color(taller);
            var sala = new SalaSimulada(48000, taller) { Deriva = 2e-4 };
            Calibracion c = Hacer(sala, taller, bose); double[] dos = c.Firma.Color(taller);
            double peor = Media(util, i => Math.Abs(uno[i] - dos[i]));
            Comprobar(peor < 0.4 && c.Descuadre < 0.5, "con el micro en otra tarjeta sale lo mismo (" + peor.ToString("0.00") + " dB de diferencia media)");

            // La ganancia del micro solo sirve para oír mejor: ni cambia lo medido ni acaba bajando el volumen de los parlantes.
            }, () =>
            {
            var baja = new SalaSimulada(48000, taller) { Ruido = 1e-5, Ganancia = 0.5 }; var alta = new SalaSimulada(48000, taller) { Ruido = 1e-5, Ganancia = 5 };
            double[] uno = Hacer(baja, taller, bose, false).Firma.Color(taller), dos = Hacer(alta, taller, bose, false).Firma.Color(taller);
            double sube1 = taller.Curva(baja.Puestas, Firma.Hz).Max(), sube2 = taller.Curva(alta.Puestas, Firma.Hz).Max();
            Comprobar(Media(util, i => Math.Abs(uno[i] - dos[i])) < 0.3 && Math.Abs(sube1 - sube2) < 0.3, "con 20 dB más de ganancia en el micro sale la misma compensación y el mismo volumen (difieren " + Media(util, i => Math.Abs(uno[i] - dos[i])).ToString("0.00") + "): sube " + N(sube1) + " y " + N(sube2) + " dB");

            // ---- volumen máximo limpio ----
            }, () =>
            {
            double A = Math.Pow(10, VolumenLimpio.NivelDelBarrido / 20);
            Func<ParlanteForzado, double, VolumenLimpio> buscar = (p, barra) => { var v = new VolumenLimpio(p, p, new Rango(100, 15000), barra); v.Buscar(); return v; };
            var br = new Barrido(48000, 2.5); var conocido = new ParlanteForzado { Db = 0, Cubica = 0.8 };
            Distorsion d = br.Distorsionar(conocido.Sonar(br.Senal.Select(x => x * A).ToArray(), 0, Barrido.ColaCorta)[0], 100, VolumenLimpio.Limite);
            double real = 100 * (0.8 * A * A / 4) / (1 + 0.75 * 0.8 * A * A), peorError = Mayor(f => f >= 200 && f <= 4500, i => Math.Abs(d.Porcentaje[i] - real) / real);
            Comprobar(peorError < 0.35 && Math.Abs(Media(f => f >= 200 && f <= 4500, i => d.Porcentaje[i]) - real) < real * 0.12, "mide la distorsión que tiene de verdad: " + real.ToString("0.0") + " %, y ve " + Media(f => f >= 200 && f <= 4500, i => d.Porcentaje[i]).ToString("0.0") + " % (peor punto, a un " + (100 * peorError).ToString("0") + " %)");

            // Medido con unos parlantes pequeños por la salida de la placa, 28/12/2026: de oído sonaba limpio hasta el 45 % (-12 dB).
            double[] pasos = { -42, -36, -30, -24, -21, -18, -15, -12, -9, -6 };
            Func<double[], int> queda = n => VolumenLimpio.DondeSeQueda(pasos.Take(n.Length).ToArray(), n);
            Comprobar(queda(new[] { 37.3, 43.5, 49.3, 55.2, 58.2, 61.1, 64.0, 66.9, 68.9, 69.7 }) == 7 && queda(new[] { 52.3, 58.2, 64.0, 70.0, 72.5, 75.2, 78.2, 81.2, 83.1, 84.1 }) == 7, "con sus dos medidas buenas dice 45 %, como su oído");
            Comprobar(queda(new[] { 53.1, 58.4, 63.3 }) < 0 && queda(new[] { 52.3, 58.2, 64.0, 70.0, 72.5, 75.2 }) < 0, "el paso raro que dio 8 % ya no engaña");
            var frenado = new ParlanteForzado { Aguanta = Math.Pow(10, -18 / 20.0) }; VolumenLimpio q = buscar(frenado, 0);
            Comprobar(q.Fin == FinDeSubida.NoSubeMas && Math.Abs(q.LimpioDb + 12) < 0.1 && frenado.Db == -27, "un parlante que se frena sin distorsionar también se nota: limpio a " + N(q.LimpioDb) + " dB, debía subir " + N(q.DebiaSubir) + " y subió " + N(q.CuantoRoto));
            var flojo = new ParlanteForzado { Cubica = 3 }; VolumenLimpio r = buscar(flojo, 0); // de verdad, 2,2 % a -9 dB y 4,2 % a -6 dB
            Comprobar(r.Fin == FinDeSubida.Distorsion && Math.Abs(r.LimpioDb + 9) < 0.1 && flojo.Mayor <= -6 + 0.1, "para en el primer escalón sucio: limpio a " + N(r.LimpioDb) + " dB, " + N(r.CuantoRoto) + " % en " + N(r.HzRoto) + " Hz, y no pasó de " + N(flojo.Mayor));
            Comprobar(flojo.Db == -27, "y devuelve el volumen que tenía");
            var golpe = new ParlanteForzado { Cubica = 0.01 }; golpe.AntesDeSonar = () => golpe.Ruido = golpe.Sonidos == 6 ? 0.02 : 1e-5; r = buscar(golpe, 0);
            Comprobar(r.Fin == FinDeSubida.Maximo && r.LimpioDb == 0, "un golpe de ruido a mitad no se toma por distorsión");
            var portazo = new ParlanteForzado { Cubica = 0.01 }; portazo.AntesDeSonar = () => portazo.Cubica = portazo.Sonidos == 7 ? 60 : 0.01; r = buscar(portazo, 0);
            Comprobar(r.Fin == FinDeSubida.Maximo && portazo.Sonidos == VolumenLimpio.Escalones.Length + 1, "si un escalón sale sucio una sola vez, lo repite y sigue");
            var bueno = new ParlanteForzado { Cubica = 0.01 }; r = buscar(bueno, 12);
            Comprobar(r.Fin == FinDeSubida.Maximo && r.LimpioDb == 0 && Math.Abs(r.LimpioConBarra - 100 * Math.Pow(10, -12 / 40.0)) < 0.1 && bueno.Db == -27, "uno que aguanta llega al máximo, y con la barra a +12 dice " + N(r.LimpioConBarra) + " %");
            r = buscar(new ParlanteForzado { Tope = 0.12 }, 0);
            Comprobar(r.Fin == FinDeSubida.Distorsion && r.LimpioDb >= -15 && r.LimpioDb <= -12, "si se queda sin fuerza también se nota: limpio a " + N(r.LimpioDb) + " dB");
            r = buscar(new ParlanteForzado { Ganancia = 5 }, 0);
            Comprobar(r.Fin == FinDeSubida.SaturaElMicro, "si satura el micro no culpa al parlante");
            var sordo = new ParlanteForzado { Ganancia = 1e-5, Ruido = 1e-3 };
            Comprobar((Pega(() => buscar(sordo, 0)) ?? "").StartsWith("El micrófono casi no oye") && sordo.Db == -27, "si el micro no oye lo dice, y devuelve el volumen");
            var ocupado = new ParlanteForzado { Suena = -20 };
            Comprobar((Pega(() => buscar(ocupado, 0)) ?? "").StartsWith("Hay otra cosa sonando") && ocupado.Sonidos == 0 && ocupado.Db == -27, "con música puesta no toca el volumen");
            var mudado = new ParlanteForzado { CambiaEn = 3 };
            Comprobar((Pega(() => buscar(mudado, 0)) ?? "").StartsWith("Windows ha cambiado de salida") && mudado.Sonidos == 3 && mudado.Db == -27, "si Windows cambia de salida, para");
            var parado = new ParlanteForzado(); parado.AntesDeSonar = () => { if (parado.Sonidos == 5) throw new OperationCanceledException(); };
            Comprobar(buscar(parado, 0).Fin == FinDeSubida.Parado && parado.Db == -27, "«Parar» a mitad devuelve el volumen");

            // ---- la aguja de la ganancia ----
            }, () =>
            {
            Func<double, double, GananciaDelMicro> tras = (medio, pico) => { var g = new GananciaDelMicro(); for (int i = 0; i < 30; i++) g.Anadir(new[] { medio, -101 }, new[] { pico, -92 }); return g; };
            Comprobar(tras(-58, -45).Estado == EstadoDeGanancia.Bien && Math.Abs(tras(-58, -45).Aguja) < 0.1 && tras(-58, -45).Entrada == 1, "ganancia en su punto: aguja a 0, y dice que es la entrada 1");
            Comprobar(tras(-99, -88).Estado == EstadoDeGanancia.Nada && tras(-80, -66).Estado == EstadoDeGanancia.Floja && tras(-40, -27).Estado == EstadoDeGanancia.Alta && tras(-50, -1).Estado == EstadoDeGanancia.Satura, "distingue nada, floja, alta y saturada");
            var gira = tras(-80, -66); int lecturas = 0; while (Math.Abs(gira.Aguja) > 1.5 && lecturas < 100) { gira.Anadir(new[] { -58.0, -101 }, new[] { -45.0, -92 }); lecturas++; }
            Comprobar(lecturas <= 12, "al girar la perilla la aguja llega en " + lecturas / 10.0 + " s");

            // ---- avisos ----
            }, () =>
            {
            Comprobar((Pega(() => Hacer(new SalaSimulada(48000, taller) { Ganancia = 0 }, taller, bose)) ?? "").StartsWith("El micrófono no manda nada"), "sin micro lo dice y no sigue");
            string flojo = Pega(() => Hacer(new SalaSimulada(48000, taller) { Ganancia = 0.01, Ruido = 1.2e-3 }, taller, bose)) ?? "nada";
            Comprobar(flojo.StartsWith("La entrada 2 oye el parlante, pero muy flojo"), "si llega flojo dice por qué entrada y cuánto falta: " + flojo);
            var corte = new SalaSimulada(48000, taller); var alCortar = new Calibracion(corte, taller, bose, Sm58.Curva); alCortar.Preparar(); alCortar.MedirPunto(); corte.Ganancia = 0; string cortado = Pega(alCortar.MedirPunto) ?? "nada"; corte.Ganancia = 1;
            Comprobar(cortado.StartsWith("El micrófono se ha cortado: por la entrada 2") && alCortar.Hechos == 1 && Pega(alCortar.Preparar) == null && Pega(alCortar.MedirPunto) == null && alCortar.Hechos == 2, "si el micro se corta a mitad lo dice, y al volver sigue por donde iba: " + cortado);
            var justo = new SalaSimulada(48000, taller) { Ganancia = 0.03, Ruido = 3e-4 }; string pega = Pega(() => new Calibracion(justo, taller, bose, Sm58.Curva).Preparar());
            Comprobar(pega == null, "una señal floja pero bastante sí se reconoce: " + (pega ?? "a " + N(20 * Math.Log10(justo.MayorNivel)) + " dB"));
            string satura = Pega(() => Hacer(new SalaSimulada(48000, taller) { Ganancia = 400 }, taller, bose)) ?? "nada";
            Comprobar(satura.StartsWith("La entrada satura"), "si satura lo dice y no sigue: " + satura);
            }, () =>
            {
            var sala = new SalaSimulada(48000, taller) { EntradaDelMicro = 0, DiferenciaDerecho = 6 };
            Calibracion c = Hacer(sala, taller, bose, false);
            Comprobar(c.EntreCanales > 1, "encuentra el micro en la otra entrada y ve que izquierdo y derecho no suenan igual: " + N(c.EntreCanales) + " dB");
            int golpe = sala.Sonidos + 3; double tranquilo = sala.Ruido;
            sala.AntesDeSonar = n => sala.Ruido = n >= golpe ? 0.004 : tranquilo; // desde la segunda vuelta de afinado hay jaleo
            string firme = Pega(c.Afinar);
            Comprobar(firme == null || firme.Contains("no se oye bien"), "con ruido al afinar no se estropea: " + (firme ?? "para en la vuelta " + c.Afinados));
            }, () =>
            {
            Calibracion c = Hacer(new SalaSimulada(44100, taller), taller, Firma.Ninguna, false);
            Comprobar(c.Firma != null, "funciona también a 44,1 kHz, y con «Sin firma» afina hacia el neutro");

            // ---- guardar ----
            Firma vuelta = Firma.DesdeLineas(new[] { new Firma("Mi cuarto", c.Firma.Color(taller), false, c.Firma.Util).EnLinea(), "Rota=" + string.Join(";", new string[121].Select(x => "0")) + "|x;1" }, t => null).Single();
            Comprobar(vuelta.Nombre == "Mi cuarto" && Math.Abs(vuelta.Util.Desde - c.Firma.Util.Desde) < 0.1 && Ajuste.Iguales(vuelta.Bandas(new Firma("x", new double[121]), taller), new Firma("y", c.Firma.Color(taller)).Bandas(new Firma("x", new double[121]), taller)), "se guarda con su rango útil y vuelve igual; sin rango legible no se abre");
            });
            Console.WriteLine(fallos + " fallos");
            return fallos == 0 ? 0 : 1;
        }
    }
}
