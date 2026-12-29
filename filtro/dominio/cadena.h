// =======================================
// filtro / dominio — LA CADENA: aplica el ajuste al sonido, muestra a muestra (puro)
// =======================================
//
// INVARIANTES:
//  1. `procesar` corre en el hilo de audio de Windows: no reserva memoria, no espera y no toca
//     ficheros. Romperlo produce cortes de sonido en todo el PC.
//  2. Apagado = salida idéntica bit a bit a la entrada.
//  3. Un cambio no se oye de golpe: el filtro nuevo escucha 20 ms en silencio (para coger el ritmo)
//     y se funde en otros 30 ms con el anterior; sin eso, mover un control chasquea. Mientras dura
//     no se admite otro (`admiteCambio`); quien llama lo ofrece después.
//  4. Una muestra corrupta (NaN/infinito) no se queda dentro del filtro para siempre: al final
//     de cada bloque se limpia el estado.

#pragma once
#include "curva.h"
#include <cstring>

const unsigned CANALES_MAXIMOS = 8;
const double SEGUNDOS_DE_FUSION = 0.03, SEGUNDOS_DE_CALENTAMIENTO = 0.02;
const int SECCIONES_MAXIMAS = (BANDAS_MAXIMAS + 2 * BANDAS_DE_APOYO) * 8; // un corte de 48 dB/oct usa hasta ocho

struct Etapa
{
	bool activa = false;
	double volumen = 1;
	int cuantas = 0;
	Coeficientes secciones[SECCIONES_MAXIMAS];
};

inline void prepararEtapa(const Ajuste& ajuste, double muestreo, Taller& taller, Etapa& etapa)
{
	double db = ajuste.atenuacionDb;
	etapa.cuantas = 0;
	auto poner = [&](const std::vector<Coeficientes>& lista) {
		for (const Coeficientes& c : lista) if (etapa.cuantas < SECCIONES_MAXIMAS) etapa.secciones[etapa.cuantas++] = c;
	};
	if (ajuste.activo)
	{
		Curva curva = calcularCurva(ajuste, muestreo, taller);
		db += curva.margenDb + ajuste.volumenDb;
		if (ajuste.solo >= 0) poner(taller.secciones(ajuste.bandas[ajuste.solo], muestreo, true));
		else poner(curva.secciones);
	}
	etapa.activa = db != 0 || etapa.cuantas > 0;
	etapa.volumen = std::pow(10.0, db / 20);
}

class Cadena
{
public:
	void empezar(double muestreo, unsigned canales, const Etapa& etapa)
	{
		this->canales = canales;
		filtrados = canales < CANALES_MAXIMOS ? canales : CANALES_MAXIMOS;
		duracionFusion = unsigned(muestreo * SEGUNDOS_DE_FUSION) + 1;
		calentamiento = unsigned(muestreo * SEGUNDOS_DE_CALENTAMIENTO);
		pendientes = 0;
		actual = etapa;
		std::memset(memoriaActual, 0, sizeof(memoriaActual));
	}

	bool admiteCambio() const { return pendientes == 0; }

	void cambiar(const Etapa& etapa)
	{
		anterior = actual;
		std::memcpy(memoriaAnterior, memoriaActual, sizeof(memoriaActual));
		// Con otra estructura, la memoria vieja no significa nada: mejor empezar de cero y calentar.
		if (!anterior.activa || anterior.cuantas != etapa.cuantas) std::memset(memoriaActual, 0, sizeof(memoriaActual));
		actual = etapa;
		pendientes = duracionFusion + calentamiento;
	}

	// `salida` y `entrada` pueden ser el mismo búfer.
	void procesar(float* salida, const float* entrada, unsigned tramas)
	{
		if (pendientes == 0 && !actual.activa)
		{
			if (salida != entrada) std::memcpy(salida, entrada, size_t(tramas) * canales * sizeof(float));
			return;
		}
		for (unsigned t = 0; t < tramas; t++)
		{
			double peso = pendientes >= duracionFusion ? 1 : double(pendientes) / duracionFusion;
			for (unsigned c = 0; c < canales; c++)
			{
				float original = entrada[t * canales + c];
				if (c >= filtrados) { salida[t * canales + c] = original; continue; }
				double nuevo = pasar(actual, memoriaActual[c], original);
				if (pendientes) nuevo += (pasar(anterior, memoriaAnterior[c], original) - nuevo) * peso;
				salida[t * canales + c] = float(nuevo);
			}
			if (pendientes) pendientes--;
		}
		sanear(memoriaActual, actual.cuantas);
		if (pendientes) sanear(memoriaAnterior, anterior.cuantas);
	}

private:
	struct Memoria { double x1, x2, y1, y2; };
	typedef Memoria Memorias[CANALES_MAXIMOS][SECCIONES_MAXIMAS];

	static double pasar(const Etapa& etapa, Memoria* memoria, double muestra)
	{
		if (!etapa.activa) return muestra;
		double x = muestra * etapa.volumen;
		for (int i = 0; i < etapa.cuantas; i++)
		{
			const Coeficientes& c = etapa.secciones[i];
			Memoria& m = memoria[i];
			double y = c.b0 * x + c.b1 * m.x1 + c.b2 * m.x2 - c.a1 * m.y1 - c.a2 * m.y2;
			m.x2 = m.x1; m.x1 = x; m.y2 = m.y1; m.y1 = y;
			x = y;
		}
		return x;
	}

	void sanear(Memorias& memorias, int cuantas)
	{
		for (unsigned c = 0; c < filtrados; c++)
			for (int i = 0; i < cuantas; i++)
			{
				Memoria& m = memorias[c][i];
				for (double* v : {&m.x1, &m.x2, &m.y1, &m.y2})
					if (!std::isfinite(*v) || std::fabs(*v) < 1e-30) *v = 0;
			}
	}

	unsigned canales = 0, filtrados = 0, duracionFusion = 1, calentamiento = 0, pendientes = 0;
	Etapa actual, anterior;
	Memorias memoriaActual = {}, memoriaAnterior = {};
};
